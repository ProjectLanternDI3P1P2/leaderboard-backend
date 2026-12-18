using Leaderboard.Domain.Entities;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Infrastructure.Persistence.Warehouse;

internal sealed record HeroCounterStorage(
    string Table,
    string Column,
    Func<LeaderboardDbContext, string, IQueryable<HeroCounterRow>> Read
)
{
    internal static readonly IReadOnlyDictionary<string, HeroCounterStorage> ByKey = new Dictionary<
        string,
        HeroCounterStorage
    >(StringComparer.Ordinal)
    {
        [HeroCounterDefinition.LobbiesJoined] = new(
            HeroLobbyStatisticConfiguration.TableName,
            HeroLobbyStatisticConfiguration.CountColumn,
            (dbContext, heroId) =>
                dbContext
                    .HeroLobbyStatistics.Where(statistic => statistic.HeroId == heroId)
                    .Select(statistic => new HeroCounterRow
                    {
                        GenerationId = statistic.GenerationId,
                        Key = HeroCounterDefinition.LobbiesJoined,
                        Count = statistic.LobbiesJoined,
                    })
        ),
        [HeroCounterDefinition.DungeonsStarted] = DungeonCounter(
            HeroCounterDefinition.DungeonsStarted,
            nameof(HeroDungeonStatistic.DungeonsStarted)
        ),
        [HeroCounterDefinition.GamesCompleted] = DungeonCounter(
            HeroCounterDefinition.GamesCompleted,
            nameof(HeroDungeonStatistic.GamesCompleted)
        ),
        [HeroCounterDefinition.DungeonsCompleted] = DungeonCounter(
            HeroCounterDefinition.DungeonsCompleted,
            nameof(HeroDungeonStatistic.DungeonsCompleted)
        ),
        [HeroCounterDefinition.BossesKilled] = DungeonCounter(
            HeroCounterDefinition.BossesKilled,
            nameof(HeroDungeonStatistic.BossesKilled)
        ),
        [HeroCounterDefinition.SecondaryBossesKilled] = DungeonCounter(
            HeroCounterDefinition.SecondaryBossesKilled,
            nameof(HeroDungeonStatistic.SecondaryBossesKilled)
        ),
        [HeroCounterDefinition.RunsInParty] = DungeonCounter(
            HeroCounterDefinition.RunsInParty,
            nameof(HeroDungeonStatistic.RunsInParty)
        ),
        [HeroCounterDefinition.RunsSolo] = DungeonCounter(
            HeroCounterDefinition.RunsSolo,
            nameof(HeroDungeonStatistic.RunsSolo)
        ),
    };

    private static HeroCounterStorage DungeonCounter(string key, string property) =>
        new(HeroDungeonStatisticConfiguration.TableName, key, (dbContext, heroId) =>
            dbContext
                .HeroDungeonStatistics.Where(statistic => statistic.HeroId == heroId)
                .Select(statistic => new HeroCounterRow
                {
                    GenerationId = statistic.GenerationId,
                    Key = key,
                    Count = EF.Property<long>(statistic, property),
                })
        );

    internal static IQueryable<HeroCounterRow> ReadForHero(
        LeaderboardDbContext dbContext,
        string heroId
    ) =>
        HeroCounterDefinition
            .All.Select(counter => ByKey[counter.Key].Read(dbContext, heroId))
            .Aggregate((left, right) => left.Concat(right));
}

internal sealed class HeroCounterRow
{
    public Guid GenerationId { get; init; }
    public required string Key { get; init; }
    public long Count { get; init; }
}
