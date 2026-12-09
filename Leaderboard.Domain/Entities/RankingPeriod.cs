namespace Leaderboard.Domain.Entities;

public sealed class RankingPeriod
{
    public const string Week = "week";
    public const string Season = "season";
    public const string AllTime = "all-time";

    public string Id { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
}
