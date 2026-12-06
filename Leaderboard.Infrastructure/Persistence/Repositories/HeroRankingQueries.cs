using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Infrastructure.Persistence.Repositories;

/// <summary>Reads the active consolidated generation, or Development seed before the first rebuild.</summary>
public sealed class HeroRankingQueries(LeaderboardDbContext dbContext) : IHeroRankingQueries
{
    private static readonly RankingStatusDetail LiveDetail = new();

    private sealed record RankingData(
        List<HeroRanking> Heroes,
        DateTimeOffset? ConsolidatedAt,
        bool IsEventProjection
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
        RankingData data = await ReadRankingAsync(cancellationToken);

        // The authenticated player's identity is represented by the Player route alias.
        List<HeroRankingEntry> matching = Filter(Rank(data.Heroes, period), heroClass, search)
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
            Paginate(Sort(matching, sort), page, pageSize),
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
        RankingData data = await ReadRankingAsync(cancellationToken);
        List<HeroRankingEntry> entries = Sort(
                Filter(Rank(data.Heroes, period), heroClass, search),
                sort
            )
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
        HeroRanking? hero = await FindAsync(heroId, cancellationToken);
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

        return new HeroRankingDetail(
            hero.HeroId,
            hero.HeroName,
            hero.HeroClass,
            hero.Level,
            hero.Level / 30,
            hero.CreatedAt,
            hero.Level >= 60 ? 25_000 : hero.AllTimeXp % 25_000,
            25_000,
            runs,
            bossesDefeated,
            hero.Runs == 0 ? 0
                : bossesDefeated > 0 ? 12
                : 3,
            hero.PlayerId
        );
    }

    public async Task<HeroRankingFacts?> GetFactsAsync(
        string heroId,
        CancellationToken cancellationToken
    )
    {
        HeroRanking? hero = await FindAsync(heroId, cancellationToken);
        if (hero is null)
            return null;

        if (await ActiveGenerationIdAsync(cancellationToken) is not null)
            return new HeroRankingFacts(heroId, hero.AllTimeXp, $"consolidated:{heroId}", []);

        DateTimeOffset latest = hero.LastActivityAt ?? hero.CreatedAt;
        List<HeroFact> facts = Enumerable
            .Range(0, 6)
            .Select(index =>
            {
                string status = index == 0 && hero.IsPending ? "pending" : "applied";
                return new HeroFact(
                    $"{hero.HeroId}-fact-{6 - index}",
                    hero.Runs == 0 ? "xp.imported" : "run.completed",
                    latest.AddMinutes(-47 * index),
                    status,
                    150 + index * 50,
                    status == "pending" ? "Waiting for the next consolidation." : null
                );
            })
            .ToList();
        return new HeroRankingFacts(
            hero.HeroId,
            hero.AllTimeXp,
            $"demo:{hero.HeroId}:{facts[0].FactId}",
            facts
        );
    }

    public async Task<HeroStatistics> GetStatisticsAsync(
        string heroId,
        CancellationToken cancellationToken
    )
    {
        HeroRanking? hero = await FindAsync(heroId, cancellationToken);
        if (hero is null)
        {
            return new HeroStatistics(heroId, null, false, false, []);
        }

        if (await ActiveGenerationIdAsync(cancellationToken) is not null)
            return new HeroStatistics(heroId, hero.SeededAt, false, false, []);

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

    private async Task<HeroRanking?> FindAsync(string heroId, CancellationToken cancellationToken)
    {
        WarehouseState? state = await dbContext
            .WarehouseState.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == WarehouseState.SingletonId, cancellationToken);
        if (state?.ActiveGenerationId is { } generationId)
        {
            HeroRankingSnapshot? snapshot = await dbContext
                .HeroRankingSnapshots.AsNoTracking()
                .SingleOrDefaultAsync(
                    hero => hero.GenerationId == generationId && hero.HeroId == heroId,
                    cancellationToken
                );
            return snapshot is null ? null : FromSnapshot(snapshot, state.ActivatedAt);
        }
        return await dbContext
            .HeroRankings.AsNoTracking()
            .SingleOrDefaultAsync(hero => hero.HeroId == heroId, cancellationToken);
    }

    private async Task<Guid?> ActiveGenerationIdAsync(CancellationToken cancellationToken) =>
        (
            await dbContext
                .WarehouseState.AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.Id == WarehouseState.SingletonId,
                    cancellationToken
                )
        )?.ActiveGenerationId;

    private async Task<RankingData> ReadRankingAsync(CancellationToken cancellationToken)
    {
        WarehouseState? state = await dbContext
            .WarehouseState.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == WarehouseState.SingletonId, cancellationToken);
        if (state?.ActiveGenerationId is { } generationId)
        {
            List<HeroRankingSnapshot> snapshots = await dbContext
                .HeroRankingSnapshots.AsNoTracking()
                .Where(hero => hero.GenerationId == generationId && hero.TotalXp > 0)
                .ToListAsync(cancellationToken);
            return new RankingData(
                snapshots.Select(hero => FromSnapshot(hero, state.ActivatedAt)).ToList(),
                state.ActivatedAt,
                true
            );
        }
        List<HeroRanking> seeded = await dbContext
            .HeroRankings.AsNoTracking()
            .ToListAsync(cancellationToken);
        return new RankingData(seeded, ConsolidatedAt(seeded), false);
    }

    private static HeroRanking FromSnapshot(
        HeroRankingSnapshot snapshot,
        DateTimeOffset? activatedAt
    ) =>
        new()
        {
            HeroId = snapshot.HeroId,
            HeroName = snapshot.HeroId,
            HeroClass = "unknown",
            PlayerId = snapshot.PlayerId,
            AllTimeXp = snapshot.TotalXp,
            Level = snapshot.Level,
            CreatedAt = snapshot.FirstSeenAt,
            LastActivityAt = snapshot.LastActivityAt,
            SeededAt = activatedAt ?? DateTimeOffset.UnixEpoch,
        };

    private static DateTimeOffset? ConsolidatedAt(List<HeroRanking> heroes) =>
        heroes.Count == 0 ? null : heroes.Max(hero => hero.SeededAt);

    private static RankingSeason Season(RankingData data) =>
        data.IsEventProjection
            ? new("all-time", "All time", DateTimeOffset.UnixEpoch, null)
            : new(
                "season-3",
                "Season 3",
                (data.ConsolidatedAt ?? DateTimeOffset.UtcNow).AddDays(-30),
                "season-2"
            );

    private static IEnumerable<HeroRankingEntry> Filter(
        IEnumerable<HeroRankingEntry> entries,
        string? heroClass,
        string? search
    )
    {
        string? term = search?.Trim();
        return entries
            .Where(entry => heroClass is null || entry.HeroClass == heroClass)
            .Where(entry =>
                string.IsNullOrEmpty(term)
                || entry.HeroName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (entry.PlayerName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
            );
    }

    private static IEnumerable<HeroRankingEntry> Sort(
        IEnumerable<HeroRankingEntry> entries,
        string sort
    ) =>
        sort switch
        {
            "level" => entries.OrderByDescending(entry => entry.Level).ThenBy(entry => entry.Rank),
            "win-rate" => entries
                .OrderByDescending(entry => entry.WinRate)
                .ThenBy(entry => entry.Rank),
            "last-activity" => entries
                .OrderByDescending(entry => entry.LastActivityAt)
                .ThenBy(entry => entry.Rank),
            _ => entries,
        };

    private static List<HeroRankingEntry> Paginate(
        IEnumerable<HeroRankingEntry> entries,
        int page,
        int pageSize
    )
    {
        long offset = ((long)page - 1) * pageSize;
        return entries.Skip((int)Math.Min(offset, int.MaxValue)).Take(pageSize).ToList();
    }

    private static List<HeroRankingEntry> Rank(List<HeroRanking> heroes, string period) =>
        heroes
            .Select(hero => new
            {
                Hero = hero,
                Xp = period switch
                {
                    "season" => hero.SeasonXp,
                    "week" => hero.WeekXp,
                    _ => hero.AllTimeXp,
                },
            })
            .Where(item => item.Xp is not null)
            .OrderByDescending(item => item.Xp)
            .ThenBy(item => item.Hero.HeroId, StringComparer.Ordinal)
            .Select(
                (item, index) =>
                    new HeroRankingEntry(
                        index + 1,
                        item.Hero.RankDelta,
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
            )
            .ToList();
}
