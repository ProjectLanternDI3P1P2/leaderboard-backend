namespace Leaderboard.Domain.Entities;

/// <summary>A persisted XP credit and its pending integration event.</summary>
public sealed class HeroXpAward
{
    public Guid Id { get; set; }
    public Guid HeroId { get; set; }
    public Guid PlayerId { get; set; }
    public Guid RunId { get; set; }
    public Guid SessionId { get; set; }
    public Guid SourceMessageId { get; set; }
    public long Amount { get; set; }
    public long TotalXpAfter { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}
