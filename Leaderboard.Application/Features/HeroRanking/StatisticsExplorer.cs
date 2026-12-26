using System.Text.Json.Serialization;

namespace Leaderboard.Application.Features.HeroRanking;

public sealed record StatisticsRequest(Guid PlayerId, Guid HeroId, int Category)
{
    public const int CategoryCount = 17;
    public const int RankingCategory = 1;
    public const int AccountCategory = 16;
}

public sealed record StatisticsExplorer(
    Guid HeroId,
    DateTimeOffset? AsOf,
    int Category,
    IReadOnlyList<ExplorerStatistic> Items
);

public sealed record ExplorerStatistic(
    int Number,
    string Key,
    string Label,
    int Category,
    string Family,
    string Scope,
    string Unit,
    string Status,
    IReadOnlyList<StatisticReading> Values,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        bool NotOccurred = false
);

/// <summary>Text preserves decimal amounts and counters larger than JavaScript's safe integers.</summary>
public sealed record StatisticReading(string? Label, string Value);
