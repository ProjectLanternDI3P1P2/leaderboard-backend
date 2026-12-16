using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Infrastructure.Persistence.Repositories;

/// <summary>Reads the active consolidated generation, or Development seed before the first rebuild.</summary>
public sealed class HeroRankingQueries(LeaderboardDbContext dbContext) : IHeroRankingQueries
{
    private static readonly RankingStatusDetail LiveDetail = new();

    private sealed record RankingData(
        List<HeroRanking> Heroes,
        DateTimeOffset? ConsolidatedAt,
        bool IsEventProjection,
        string ScorePeriod,
        List<HeroRanking>? Comparison = null,
        RankingSeason? DemoSeason = null
    );

    public async Task<HeroRankingPage> GetPageAsync(
        string playerId,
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

        // The authenticated player's identity is represented by the Player route alias.
        List<HeroRankingEntry> matching = Search(RankWithTrend(data, heroClass, sort), search)
            .Select(entry => entry.PlayerId == playerId ? entry with { PlayerId = "me" } : entry)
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
        );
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
        );
    }

    public async Task<HeroRankingDetail?> GetDetailAsync(
        string heroId,
        CancellationToken cancellationToken
    )
    {
        (HeroRanking? hero, bool isLive) = await FindAsync(heroId, cancellationToken);
        if (hero is null)
            return null;

        int bossesDefeated = (int)Math.Floor(hero.Runs * hero.WinRate);
        var runs = new List<HeroRun>();
        if (hero.LastActivityAt is { } activity)
        {
            for (int index = 0; index < Math.Min(4, hero.Runs); index++)
            {
                int cycle = (hero.Runs + index) % 5;
                string outcome =
                    cycle < 3 ? "victory"
                    : cycle == 3 ? "defeat"
                    : "abandoned";
                int room =
                    outcome == "victory" ? 12
                    : outcome == "defeat" ? 7
                    : 3;
                runs.Add(
                    new HeroRun(
                        outcome,
                        room,
                        12,
                        outcome == "victory" ? "The Hollow King" : null,
                        outcome == "victory" ? 1200
                            : outcome == "defeat" ? 400
                            : 0,
                        activity.AddHours(-index * 4)
                    )
                );
            }
        }

        HeroProgress progress = isLive
            ? HeroProgress.FromTotal(hero.AllTimeXp)
            : new HeroProgress(
                hero.Level,
                hero.AllTimeXp % HeroRanking.XpPerLevel,
                HeroRanking.XpPerLevel
            );
        return new HeroRankingDetail(
            hero.HeroId,
            hero.HeroName,
            hero.HeroClass,
            hero.Level,
            hero.Level / 30,
            hero.CreatedAt,
            progress.IntoLevel,
            progress.ForNextLevel,
            runs,
            bossesDefeated,
            hero.Runs == 0 ? 0
                : bossesDefeated > 0 ? 12
                : 3,
            hero.PlayerId
        );
    }

    public async Task<HeroStatistics> GetStatisticsAsync(
        string heroId,
        CancellationToken cancellationToken
    )
    {
        var live = await (
            from state in dbContext.WarehouseState.AsNoTracking()
            where state.Id == WarehouseState.SingletonId && state.ActiveGenerationId != null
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
        HeroDungeonStatistic? Matches
    );

    // Read the pointer and rows in one statement. Publication can now remove an
    // old snapshot, and an empty active generation must still hide the seed.
    private IQueryable<ActiveHero> ActiveHeroes(IQueryable<HeroRankingSnapshot> snapshots) =>
        from state in dbContext.WarehouseState.AsNoTracking()
        where state.Id == WarehouseState.SingletonId && state.ActiveGenerationId != null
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
        select new ActiveHero(state.ActivatedAt, hero, matches);

    private async Task<(HeroRanking? Hero, bool IsLive)> FindAsync(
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
                true
            );

        return (
            await dbContext
                .HeroRankings.AsNoTracking()
                .Where(hero => hero.PlayerId != null)
                .SingleOrDefaultAsync(hero => hero.HeroId == heroId, cancellationToken),
            false
        );
    }

    private async Task<RankingData> ReadRankingAsync(
        string period,
        CancellationToken cancellationToken
    )
    {
        var live = await ActiveHeroes(
                dbContext.HeroRankingSnapshots.Where(hero => hero.TotalXp > 0)
            )
            .ToListAsync(cancellationToken);
        if (live.Count > 0)
        {
            return new RankingData(
                live.Where(row => row.Snapshot is not null)
                    .Select(row => FromSnapshot(row.Snapshot!, row.ActivatedAt, row.Matches))
                    .ToList(),
                live[0].ActivatedAt,
                true,
                period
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
        DateTimeOffset? consolidatedAt = ConsolidatedAt(heroes);
        List<RankingPeriod> periods = await dbContext
            .RankingPeriods.AsNoTracking()
            .Where(item => item.Id.StartsWith("demo-"))
            .ToListAsync(cancellationToken);
        if (periods.Count == 0)
            return new RankingData(heroes, consolidatedAt, false, period);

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
        string? currentId = current?.Id;
        string? previousId = previous?.Id;
        var scoreRows = await dbContext
            .HeroPeriodScores.AsNoTracking()
            .Where(score => score.PeriodId == currentId || score.PeriodId == previousId)
            .ToListAsync(cancellationToken);
        var scores = scoreRows.ToLookup(score => score.PeriodId);
        var heroesById = heroes.ToDictionary(hero => hero.HeroId, StringComparer.Ordinal);

        List<HeroRanking> ReadScores(RankingPeriod? selected) =>
            selected is null
                ? []
                : scores[selected.Id]
                    .Where(score => heroesById.ContainsKey(score.HeroId))
                    .Select(score => FromPeriodScore(heroesById[score.HeroId], score))
                    .ToList();

        var comparison = ReadScores(previous);
        return new RankingData(
            period == RankingPeriod.AllTime ? heroes : ReadScores(current),
            consolidatedAt,
            false,
            RankingPeriod.AllTime,
            previous is null ? null : comparison,
            seasonLabel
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

    private static DateTimeOffset? ConsolidatedAt(List<HeroRanking> heroes) =>
        heroes.Count == 0 ? null : heroes.Max(hero => hero.SeededAt);

    private static RankingSeason Season(RankingData data) =>
        data.DemoSeason
        ?? (
            data.IsEventProjection
                ? new("all-time", "All time", DateTimeOffset.UnixEpoch, null)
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
        var current = Rank(data.Heroes, heroClass, data.ScorePeriod, sort);
        if (data.Comparison is null)
            return current;

        var previous = Rank(data.Comparison, heroClass, RankingPeriod.AllTime, sort)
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

    private static IEnumerable<HeroRankingEntry> Rank(
        IEnumerable<HeroRanking> heroes,
        string? heroClass,
        string period,
        string sort
    )
    {
        var candidates = heroes
            .Where(hero => heroClass is null || hero.HeroClass == heroClass)
            .Select(hero =>
                (
                    Hero: hero,
                    Xp: period switch
                    {
                        "season" => hero.SeasonXp,
                        "week" => hero.WeekXp,
                        _ => hero.AllTimeXp,
                    }
                )
            )
            .Where(item => item.Xp is not null);
        var orderedByMetric = sort switch
        {
            "level" => candidates.OrderByDescending(item => item.Hero.Level),
            "win-rate" => candidates.OrderByDescending(item => item.Hero.WinRate),
            "last-activity" => candidates.OrderByDescending(item => item.Hero.LastActivityAt),
            _ => null,
        };
        var orderedByScore = orderedByMetric?.ThenByDescending(item => item.Xp)
            ?? candidates.OrderByDescending(item => item.Xp);

        return orderedByScore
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
                        item.Xp!.Value,
                        period == "all-time" || item.Hero.Runs == 0 || item.Hero.AllTimeXp == 0
                            ? item.Hero.Runs
                            : Math.Max(
                                1,
                                (int)
                                    Math.Round(
                                        item.Hero.Runs
                                            * (double)item.Xp!.Value
                                            / item.Hero.AllTimeXp
                                    )
                            ),
                        item.Hero.WinRate,
                        item.Hero.LastActivityAt,
                        item.Hero.PlayerId,
                        item.Hero.PlayerName,
                        item.Hero.IsPending
                    )
            );
    }
}
