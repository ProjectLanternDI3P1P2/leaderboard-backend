using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.Persistence.Configurations;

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
        [HeroCounterDefinition.DungeonsStarted] = new(
            HeroDungeonStatisticConfiguration.TableName,
            HeroDungeonStatisticConfiguration.CountColumn,
            (dbContext, heroId) =>
                dbContext
                    .HeroDungeonStatistics.Where(statistic => statistic.HeroId == heroId)
                    .Select(statistic => new HeroCounterRow
                    {
                        GenerationId = statistic.GenerationId,
                        Key = HeroCounterDefinition.DungeonsStarted,
                        Count = statistic.DungeonsStarted,
                    })
        ),
    };

    internal static IQueryable<HeroCounterRow> ReadForHero(
        LeaderboardDbContext dbContext,
        string heroId
    ) =>
        ByKey
            .Values.Select(counter => counter.Read(dbContext, heroId))
            .Aggregate((left, right) => left.Concat(right));
}

internal sealed class HeroCounterRow
{
    public Guid GenerationId { get; init; }
    public required string Key { get; init; }
    public long Count { get; init; }
}
