namespace Leaderboard.Domain.Entities;

/// <summary>A persisted XP credit and its pending integration event.</summary>
public sealed class HeroXpAward
{
    public Guid Id { get; set; }
    public Guid HeroId { get; set; }
    public Guid PlayerId { get; set; }

    // Null only for legacy, pre-combat rows. Never reconstruct combats from run results.
    public Guid? CombatId { get; set; }
    public int? PreviousLevel { get; set; }
    public int? NewLevel { get; set; }
    public Guid? LevelUpId { get; set; }
    public Guid RunId { get; set; }
    public Guid SessionId { get; set; }
    public Guid SourceMessageId { get; set; }
    public long Amount { get; set; }
    public long TotalXpAfter { get; set; }
    public DateTimeOffset OccurredAt { get; set; }

    // Historical credits lack the original write time and curve version.
    public DateTimeOffset? CreditedAt { get; set; }
    public int? CurveVersion { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}
