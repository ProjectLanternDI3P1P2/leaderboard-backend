using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Leaderboard.Infrastructure.Persistence.Repositories;

/// <summary>Reads the published ranking or the configured Development seed.</summary>
public sealed partial class HeroRankingQueries(
    LeaderboardDbContext dbContext,
    RankingCatalogue? catalogue = null,
    IHostEnvironment? environment = null,
    IConfiguration? configuration = null,
    PlayerHeroProfilesClient? profiles = null
) : IHeroRankingQueries
{
    private static readonly RankingStatusDetail LiveDetail = new();
    private readonly bool useDemoRanking =
        environment?.IsDevelopment() == true
        && configuration?.GetValue<bool>("DevelopmentSeed:UseDemoRanking") == true;

    private sealed record RankedHero(
        HeroRanking Hero,
        long Xp,
        long Score,
        long DungeonsCompleted,
        string? ProfileRef
    );

    private sealed record RankingData(
        List<RankedHero> Heroes,
        DateTimeOffset? ConsolidatedAt,
        bool IsEventProjection,
        RankingCatalogue Catalogue,
        List<RankedHero>? Comparison = null,
        RankingSeason? DemoSeason = null,
        RankingPeriodInfo? Period = null
    )
    {
        public IReadOnlyList<RankingStatistic> Statistics =>
            Period?.Complete == true
                ? Catalogue
                    .Statistics.Select(s =>
                        s.Key
                            is RankingCatalogue.Score
                                or HeroCounterDefinition.BossesKilled
                                or HeroCounterDefinition.SecondaryBossesKilled
                            ? s with
                            {
                                Covered = true,
                            }
                            : s
                    )
                    .ToArray()
                : Catalogue.Statistics;
    }

    public async Task<HeroRankingPage> GetPageAsync(
        HeroRankingRequest request,
        CancellationToken cancellationToken
    )
    {
        (
            string? playerId,
            string? heroClass,
            string period,
            string? search,
            string sort,
            int page,
            int pageSize
        ) = request;
        RankingData data = await ReadRankingAsync(period, cancellationToken);

        // The authenticated player's identity is represented by the Player route alias.
        List<HeroRankingEntry> matching = Search(RankWithTrend(data, heroClass, sort), search)
            .Select(entry =>
                entry with
                {
                    PlayerId = playerId is not null && entry.PlayerId == playerId ? "me" : null,
                }
            )
            .ToList();

        return new HeroRankingPage(
            data.ConsolidatedAt,
            "live",
            LiveDetail,
            Season(data),
            page,
            pageSize,
            matching.Count,
            Paginate(matching, page, pageSize),
            matching.Where(entry => entry.PlayerId == "me").ToList()
        )
        {
            Catalogue = data.Statistics,
            PeriodInfo = data.Period ?? new RankingPeriodInfo(period, null, null, false),
        };
    }

    public async Task<PublicHeroRanking> GetPublicAsync(
        string? heroClass,
        string period,
        string? search,
        string sort,
        int page,
        int pageSize,
        CancellationToken cancellationToken
    )
    {
        RankingData data = await ReadRankingAsync(period, cancellationToken);
        List<HeroRankingEntry> entries = Search(RankWithTrend(data, heroClass, sort), search)
            .Select(entry => entry with { PlayerId = null })
            .ToList();
        return new PublicHeroRanking(
            data.ConsolidatedAt,
            Season(data),
            entries.Count,
            entries.Take(3).ToList(),
            [
                new("warrior", entries.FirstOrDefault(entry => entry.HeroClass == "warrior")),
                new("shaman", entries.FirstOrDefault(entry => entry.HeroClass == "shaman")),
                new("mage", entries.FirstOrDefault(entry => entry.HeroClass == "mage")),
            ],
            entries.Take(10).ToList(),
            page,
            pageSize,
            Paginate(entries, page, pageSize)
        )
        {
            Catalogue = data.Statistics,
            PeriodInfo = data.Period ?? new RankingPeriodInfo(period, null, null, false),
        };
    }

    public async Task<HeroRankingDetail?> GetDetailAsync(
        string heroId,
        CancellationToken cancellationToken
    )
    {
        (HeroRanking? hero, long? liveBosses) = await FindAsync(heroId, cancellationToken);
        if (hero is null)
            return null;

        bool isLive = liveBosses.HasValue;
        int bossesDefeated = liveBosses is { } count
            ? (int)Math.Min(int.MaxValue, count)
            : (int)Math.Floor(hero.Runs * hero.WinRate);
        RunPage history = new([], 0, 0);
        if (isLive)
            history = await ReadRunsAsync([heroId], null, null, 1, 4, cancellationToken);
        else if (environment?.IsDevelopment() == true)
            history = PageDemoRuns([hero], null, 1, 4);

        HeroProgress progress = isLive
            ? HeroProgress.FromTotal(hero.AllTimeXp)
            : new HeroProgress(
                hero.Level,
                hero.AllTimeXp % HeroRanking.XpPerLevel,
                HeroRanking.XpPerLevel
            );
        PublicPlayer? owner =
            isLive && hero.PlayerId is { } playerId
                ? await ReadOwnerAsync(playerId, heroId, cancellationToken)
                : null;
        return new HeroRankingDetail(
            hero.HeroId,
            hero.HeroName,
            hero.HeroClass,
            hero.Level,
            owner?.NewGamePlusLevel,
            isLive ? await ReadCreationAsync(heroId, cancellationToken) : hero.CreatedAt,
            progress.IntoLevel,
            progress.ForNextLevel,
            history.Runs,
            bossesDefeated,
            history.DeepestFloor,
            hero.PlayerId,
            !isLive
        )
        {
            ProfileRef = owner?.PublicHandle,
            BossesCovered = !isLive || await HasBossCoverageAsync([heroId], cancellationToken),
        };
    }

    private async Task<PublicPlayer?> ReadOwnerAsync(
        string playerId,
        string heroId,
        CancellationToken cancellationToken
    )
    {
        if (profiles?.IsConfigured != true)
            return null;
        try
        {
            var owner = await profiles.ReadPublicPlayerAsync(playerId, cancellationToken);
            return owner?.Heroes.Any(h => h.HeroId.ToString("D") == heroId) == true ? owner : null;
        }
        catch (Exception ex)
            when (ex
                    is HttpRequestException
                        or System.Text.Json.JsonException
                        or InvalidDataException
                || ex is OperationCanceledException && !cancellationToken.IsCancellationRequested
            )
        {
            // An unavailable or inconsistent profile cannot supply account statistics.
            return null;
        }
    }

    public async Task<IReadOnlyList<HeroLiveProgress>> GetProgressAsync(
        IReadOnlyCollection<Guid> heroIds,
        CancellationToken cancellationToken,
        Guid? runId = null
    )
    {
        Guid[] ids = heroIds.Distinct().ToArray();
        // Read settlement before awards: a concurrently committed decision must
        // never certify completeness against an older XP total from this request.
        var settled = runId.HasValue
            ? await (
                from decision in dbContext.CombatXpDecisions.AsNoTracking()
                join receipt in dbContext.CombatXpReceipts.AsNoTracking()
                    on decision.CombatId equals receipt.CombatId
                where receipt.RunId == runId && ids.Contains(decision.HeroId)
                select new { decision.HeroId, decision.CombatId }
            ).ToListAsync(cancellationToken)
            : [];
        // Read the run first: the live bar below can include a newer credit, but it
        // must never lag behind the credits displayed as part of this expedition.
        var runAwards = runId.HasValue
            ? await dbContext
                .HeroXpAwards.AsNoTracking()
                .Where(a =>
                    runId != null
                    && a.RunId == runId
                    && a.CombatId != null
                    && ids.Contains(a.HeroId)
                )
                .Select(a => new
                {
                    a.HeroId,
                    a.CombatId,
                    a.Amount,
                })
                .ToListAsync(cancellationToken)
            : [];
        // LATERAL stops at the first index entry of each hero. A LINQ GroupBy would
        // number every award the hero ever received.
        var latest = await dbContext
            .HeroXpAwards.FromSql(
                $"""
                SELECT award.*
                FROM unnest({ids}) AS hero(id)
                CROSS JOIN LATERAL (
                    SELECT * FROM hero_xp_awards
                    WHERE hero_id = hero.id AND combat_id IS NOT NULL
                    ORDER BY total_xp_after DESC
                    LIMIT 1
                ) AS award
                """
            )
            .AsNoTracking()
            .ToDictionaryAsync(award => award.HeroId, cancellationToken);

        return ids.Select(id =>
            {
                HeroXpAward? award = latest.GetValueOrDefault(id);
                HeroProgress progress = HeroProgress.FromTotal(award?.TotalXpAfter ?? 0);
                return new HeroLiveProgress(
                    id,
                    progress.Level,
                    progress.IntoLevel,
                    progress.ForNextLevel,
                    award?.CombatId,
                    award?.Amount
                )
                {
                    RunXp = runId.HasValue
                        ? runAwards.Where(a => a.HeroId == id).Sum(a => a.Amount)
                        : null,
                    RunCombatIds = runId.HasValue
                        ? runAwards
                            .Where(a => a.HeroId == id)
                            .Select(a => a.CombatId!.Value)
                            .Distinct()
                            .ToArray()
                        : null,
                    RunSettledCombatIds = runId.HasValue
                        ? settled
                            .Where(d => d.HeroId == id)
                            .Select(d => d.CombatId)
                            .Concat(
                                runAwards.Where(a => a.HeroId == id).Select(a => a.CombatId!.Value)
                            )
                            .Distinct()
                            .ToArray()
                        : null,
                };
            })
            .ToList();
    }

    public async Task<HeroStatistics> GetStatisticsAsync(
        string heroId,
        CancellationToken cancellationToken
    )
    {
        var live = await (
            from state in ActiveGeneration()
            join counter in HeroCounterStorage.ReadForHero(dbContext, heroId)
                on state.ActiveGenerationId equals (Guid?)counter.GenerationId
                into counters
            from counter in counters.DefaultIfEmpty()
            select new
            {
                state.ActivatedAt,
                IsConsolidating = dbContext.WarehouseRebuilds.Any(rebuild =>
                    rebuild.Status == WarehouseRebuildStatus.Pending
                    || rebuild.Status == WarehouseRebuildStatus.Running
                ),
                Version = dbContext
                    .WarehouseRebuilds.Where(rebuild =>
                        rebuild.GenerationId == state.ActiveGenerationId
                    )
                    .Max(rebuild =>
                        rebuild.HeroStatisticsVersion
                        ?? (
                            rebuild.IncludesHeroLobbyStatistics
                                ? (int?)HeroCounterDefinition.LobbyVersion
                                : 0
                        )
                    )
                    ?? 0,
                Key = (string?)counter.Key,
                Count = (long?)counter.Count,
            }
        ).ToListAsync(cancellationToken);
        if (live.Count > 0)
        {
            var available = live[0];
            var counts = live.Where(counter => counter.Key is not null)
                .ToDictionary(
                    counter => counter.Key!,
                    counter => counter.Count.GetValueOrDefault(),
                    StringComparer.Ordinal
                );
            var statistics = HeroCounterDefinition
                .All.Where(counter => counter.IntroducedInVersion <= available.Version)
                .Select(counter => new HeroStatistic(
                    counter.Key,
                    counts.GetValueOrDefault(counter.Key)
                ))
                .ToList();

            return new HeroStatistics(
                heroId,
                available.ActivatedAt,
                available.IsConsolidating,
                false,
                statistics
            );
        }

        HeroRanking? hero = await dbContext
            .HeroRankings.AsNoTracking()
            .Where(hero => hero.PlayerId != null)
            .SingleOrDefaultAsync(item => item.HeroId == heroId, cancellationToken);
        if (hero is null)
        {
            return new HeroStatistics(heroId, null, false, false, []);
        }

        List<HeroStatisticValue> values = await dbContext
            .HeroStatisticValues.AsNoTracking()
            .Where(value => value.HeroId == heroId)
            .OrderBy(value => value.Key)
            .ToListAsync(cancellationToken);
        return new HeroStatistics(
            heroId,
            hero.SeededAt,
            false,
            values.Any(value => value.Origin == HeroStatisticValue.DevelopmentSeedOrigin),
            values.Select(value => new HeroStatistic(value.Key, value.Value)).ToList()
        );
    }

    private sealed record ActiveHero(
        DateTimeOffset? ActivatedAt,
        HeroRankingSnapshot? Snapshot,
        HeroDungeonStatistic? Matches,
        string? Rules
    );

    // A published generation remains authoritative even if it has no ranked heroes.
    // Only the explicit Development override hides it from all hero reads.
    private IQueryable<WarehouseState> ActiveGeneration() =>
        dbContext
            .WarehouseState.AsNoTracking()
            .Where(state =>
                !useDemoRanking
                && state.Id == WarehouseState.SingletonId
                && state.ActiveGenerationId != null
            );

    // Read the pointer and rows in one statement, even during publication.
    private IQueryable<ActiveHero> ActiveHeroes(IQueryable<HeroRankingSnapshot> snapshots) =>
        from state in ActiveGeneration()
        join snapshot in snapshots.AsNoTracking()
            on state.ActiveGenerationId equals (Guid?)snapshot.GenerationId
            into heroes
        from hero in heroes.DefaultIfEmpty()
        join statistic in dbContext.HeroDungeonStatistics.AsNoTracking()
            on new { hero.GenerationId, hero.HeroId } equals new
            {
                statistic.GenerationId,
                statistic.HeroId,
            }
            into statistics
        from matches in statistics.DefaultIfEmpty()
        select new ActiveHero(state.ActivatedAt, hero, matches, state.RankingRules);

    private async Task<(HeroRanking? Hero, long? BossesKilled)> FindAsync(
        string heroId,
        CancellationToken cancellationToken
    )
    {
        var row = await ActiveHeroes(
                dbContext.HeroRankingSnapshots.Where(hero => hero.HeroId == heroId)
            )
            .SingleOrDefaultAsync(cancellationToken);
        if (row is not null)
            return (
                row.Snapshot is null ? null : FromSnapshot(row.Snapshot, row.ActivatedAt),
                row.Matches?.BossesKilled ?? 0L
            );

        return (
            await dbContext
                .HeroRankings.AsNoTracking()
                .Where(hero => hero.PlayerId != null)
                .SingleOrDefaultAsync(hero => hero.HeroId == heroId, cancellationToken),
            null
        );
    }

    private async Task<RankingData> ReadRankingAsync(
        string period,
        CancellationToken cancellationToken
    )
    {
        if (await ReadPublicationAsync(period, cancellationToken) is { } published)
            return published;
        var live = await ActiveHeroes(
                // Live snapshots contain cumulative values only. Keep the active state
                // even for periods without rows so they cannot fall back to demo data.
                dbContext.HeroRankingSnapshots.Where(hero =>
                    period == RankingPeriod.AllTime && (hero.TotalXp > 0 || hero.Score > 0)
                )
            )
            .ToListAsync(cancellationToken);
        if (live.Count > 0)
        {
            return new RankingData(
                live.Where(row => row.Snapshot is not null)
                    .Select(row => new RankedHero(
                        FromSnapshot(row.Snapshot!, row.ActivatedAt, row.Matches),
                        row.Snapshot!.TotalXp,
                        row.Snapshot.Score ?? row.Snapshot.TotalXp,
                        row.Matches?.DungeonsCompleted ?? 0,
                        row.Snapshot.PublicHandle
                    ))
                    .ToList(),
                live[0].ActivatedAt,
                true,
                RankingCatalogue.Published(live[0].Rules)
            );
        }
        List<HeroRanking> seeded = await dbContext
            .HeroRankings.AsNoTracking()
            .Where(hero => hero.PlayerId != null)
            .ToListAsync(cancellationToken);
        return await ReadDemoRankingAsync(seeded, period, cancellationToken);
    }

    private async Task<RankingData> ReadDemoRankingAsync(
        List<HeroRanking> heroes,
        string period,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset? consolidatedAt = LatestConsolidation(heroes);
        List<RankingPeriod> periods = await dbContext
            .RankingPeriods.AsNoTracking()
            .Where(item => item.Id.StartsWith("demo-"))
            .ToListAsync(cancellationToken);
        var rules = catalogue ?? RankingCatalogue.Default;
        var seed =
            periods.Count == 0 || period == RankingPeriod.AllTime
                ? await ReadSeedScoresAsync(heroes, period, rules, cancellationToken)
                : [];
        if (periods.Count == 0)
            return new RankingData(seed, consolidatedAt, false, rules);

        var (current, previous, seasonLabel) = SelectDemoPeriods(periods, period);
        string? currentId = current?.Id;
        string? previousId = previous?.Id;
        var scoreRows = await dbContext
            .HeroPeriodScores.AsNoTracking()
            .Where(score => score.PeriodId == currentId || score.PeriodId == previousId)
            .ToListAsync(cancellationToken);
        var scores = scoreRows.ToLookup(score => score.PeriodId);
        var heroesById = heroes.ToDictionary(hero => hero.HeroId, StringComparer.Ordinal);

        List<RankedHero> ReadScores(RankingPeriod? selected) =>
            selected is null
                ? []
                : scores[selected.Id]
                    .Where(score => heroesById.ContainsKey(score.HeroId))
                    .Select(score =>
                        SeedScore(
                            FromPeriodScore(heroesById[score.HeroId], score),
                            score.Xp,
                            rules,
                            null
                        )
                    )
                    .ToList();

        var comparison = ReadScores(previous);
        return new RankingData(
            period == RankingPeriod.AllTime ? seed : ReadScores(current),
            consolidatedAt,
            false,
            rules,
            previous is null ? null : comparison,
            seasonLabel
        );
    }

    private static (
        RankingPeriod? Current,
        RankingPeriod? Previous,
        RankingSeason? SeasonLabel
    ) SelectDemoPeriods(List<RankingPeriod> periods, string period)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var season = periods.SingleOrDefault(item =>
            item.Kind == RankingPeriod.Season && item.StartsAt <= now && now < item.EndsAt
        );
        var previousSeason = season is null
            ? null
            : periods.SingleOrDefault(item =>
                item.Kind == RankingPeriod.Season && item.EndsAt == season.StartsAt
            );
        RankingSeason? seasonLabel = season is null
            ? null
            : new RankingSeason(season.Id, season.Label, season.StartsAt, previousSeason?.Id);

        var current =
            period == RankingPeriod.Season
                ? season
                : periods.SingleOrDefault(item =>
                    item.Kind == period && item.StartsAt <= now && now < item.EndsAt
                );
        var previous = period switch
        {
            RankingPeriod.AllTime => periods
                .Where(item => item.Kind == period)
                .MaxBy(item => item.EndsAt),
            RankingPeriod.Season => previousSeason,
            _ when current is not null => periods.SingleOrDefault(item =>
                item.Kind == period && item.EndsAt == current.StartsAt
            ),
            _ => null,
        };
        return (current, previous, seasonLabel);
    }

    // The pre-publication development seed has no warehouse rows. Never mix cumulative
    // counters into the limited weekly or seasonal demo period.
    private async Task<List<RankedHero>> ReadSeedScoresAsync(
        List<HeroRanking> heroes,
        string period,
        RankingCatalogue rules,
        CancellationToken token
    )
    {
        var values =
            period == RankingPeriod.AllTime
                ? await dbContext.HeroStatisticValues.AsNoTracking().ToListAsync(token)
                : [];
        var counters = values.ToLookup(value => value.HeroId);
        var rows = new List<RankedHero>();
        foreach (var hero in heroes)
        {
            long? xp = period switch
            {
                RankingPeriod.Season => hero.SeasonXp,
                RankingPeriod.Week => hero.WeekXp,
                _ => hero.AllTimeXp,
            };
            if (xp.HasValue)
                rows.Add(
                    SeedScore(
                        hero,
                        xp.Value,
                        rules,
                        counters[hero.HeroId].ToDictionary(value => value.Key, value => value.Value)
                    )
                );
        }
        return rows;
    }

    private RankedHero SeedScore(
        HeroRanking hero,
        long xp,
        RankingCatalogue rules,
        Dictionary<string, long>? values
    )
    {
        values ??= [];
        values[RankingCatalogue.TotalXp] = xp;
        values[RankingCatalogue.Level] = hero.Level;
        values.TryAdd(HeroCounterDefinition.GamesCompleted, hero.Runs);
        values.TryAdd(
            HeroCounterDefinition.DungeonsCompleted,
            (long)Math.Floor(hero.Runs * hero.WinRate)
        );
        long score = rules
            .Statistics.Where(statistic => statistic.Counted)
            .Sum(statistic =>
                checked(values.GetValueOrDefault(statistic.Key) * statistic.Multiplier)
            );
        return new RankedHero(
            hero,
            xp,
            score,
            values[HeroCounterDefinition.DungeonsCompleted],
            environment?.IsDevelopment() == true ? hero.PlayerId : null
        );
    }

    private static HeroRanking FromPeriodScore(HeroRanking hero, HeroPeriodScore score) =>
        new()
        {
            HeroId = hero.HeroId,
            HeroName = hero.HeroName,
            PlayerId = hero.PlayerId,
            PlayerName = hero.PlayerName,
            HeroClass = score.HeroClass,
            Level = score.Level,
            AllTimeXp = score.Xp,
            Runs = score.Runs,
            WinRate = score.WinRate,
            LastActivityAt = score.LastActivityAt,
        };

    private static HeroRanking FromSnapshot(
        HeroRankingSnapshot snapshot,
        DateTimeOffset? activatedAt,
        HeroDungeonStatistic? matches = null
    ) =>
        new()
        {
            HeroId = snapshot.HeroId,
            HeroName = snapshot.HeroName ?? snapshot.HeroId,
            HeroClass = snapshot.HeroClassId is "warrior" or "shaman" or "mage"
                ? snapshot.HeroClassId
                : "unknown",
            PlayerId = snapshot.PlayerId,
            PlayerName = snapshot.PlayerName,
            AllTimeXp = snapshot.TotalXp,
            Runs = (int)Math.Min(int.MaxValue, matches?.GamesCompleted ?? 0),
            WinRate = matches is { GamesCompleted: > 0 }
                ? (double)matches.DungeonsCompleted / matches.GamesCompleted
                : 0,
            Level = snapshot.Level,
            CreatedAt = snapshot.FirstSeenAt,
            LastActivityAt = snapshot.LastActivityAt,
            SeededAt = activatedAt ?? DateTimeOffset.UnixEpoch,
        };

    private static DateTimeOffset? LatestConsolidation(List<HeroRanking> heroes) =>
        heroes.Count == 0 ? null : heroes.Max(hero => hero.SeededAt);

    private static RankingSeason Season(RankingData data) =>
        data.DemoSeason
        ?? (
            data.IsEventProjection
                ? SeasonFor(data.ConsolidatedAt)
                    ?? new("season", "This season", DateTimeOffset.UnixEpoch, null)
                : new(
                    "season-3",
                    "Season 3",
                    (data.ConsolidatedAt ?? DateTimeOffset.UtcNow).AddDays(-30),
                    "season-2"
                )
        );

    private static IEnumerable<HeroRankingEntry> Search(
        IEnumerable<HeroRankingEntry> entries,
        string? search
    )
    {
        string? term = search?.Trim();
        return string.IsNullOrEmpty(term)
            ? entries
            : entries.Where(entry =>
                entry.HeroName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || entry.PlayerName?.Contains(term, StringComparison.OrdinalIgnoreCase) == true
            );
    }

    private static List<HeroRankingEntry> Paginate(
        IEnumerable<HeroRankingEntry> entries,
        int page,
        int pageSize
    )
    {
        long offset = ((long)page - 1) * pageSize;
        return entries.Skip((int)Math.Min(offset, int.MaxValue)).Take(pageSize).ToList();
    }

    private static IEnumerable<HeroRankingEntry> RankWithTrend(
        RankingData data,
        string? heroClass,
        string sort
    )
    {
        var current = RankHeroes(data.Heroes, heroClass, sort);
        if (data.Comparison is null)
            return current;

        var previous = RankHeroes(data.Comparison, heroClass, sort)
            .ToDictionary(entry => entry.HeroId, entry => entry.Rank, StringComparer.Ordinal);
        return current.Select(entry =>
            previous.TryGetValue(entry.HeroId, out int rank)
                ? entry with
                {
                    RankDelta = rank - entry.Rank,
                }
                : entry with
                {
                    IsNew = true,
                }
        );
    }

    private static IEnumerable<HeroRankingEntry> RankHeroes(
        IEnumerable<RankedHero> heroes,
        string? heroClass,
        string sort
    )
    {
        var candidates = heroes.Where(item =>
            heroClass is null || item.Hero.HeroClass == heroClass
        );
        var ordered = sort switch
        {
            RankingCatalogue.TotalXp => candidates.OrderByDescending(item => item.Xp),
            RankingCatalogue.Level => candidates.OrderByDescending(item => item.Hero.Level),
            RankingCatalogue.WinRate => candidates.OrderByDescending(item => item.Hero.WinRate),
            RankingCatalogue.LastActivity => candidates.OrderByDescending(item =>
                item.Hero.LastActivityAt
            ),
            HeroCounterDefinition.DungeonsCompleted => candidates.OrderByDescending(item =>
                item.DungeonsCompleted
            ),
            _ => null,
        };
        var byScore = ordered?.ThenByDescending(item => item.Score)
            ?? candidates.OrderByDescending(item => item.Score);

        return byScore
            .ThenBy(item => item.Hero.HeroId, StringComparer.Ordinal)
            .Select(
                (item, index) =>
                    new HeroRankingEntry(
                        index + 1,
                        null,
                        item.Hero.HeroId,
                        item.Hero.HeroName,
                        item.Hero.HeroClass,
                        item.Hero.Level,
                        item.Xp,
                        item.Hero.Runs,
                        item.Hero.WinRate,
                        item.Hero.LastActivityAt,
                        item.Hero.PlayerId,
                        item.Hero.PlayerName,
                        item.Hero.IsPending,
                        ProfileRef: item.ProfileRef,
                        Score: item.Score,
                        SortValue: sort == HeroCounterDefinition.DungeonsCompleted
                            ? item.DungeonsCompleted
                            : null
                    )
            );
    }
}
