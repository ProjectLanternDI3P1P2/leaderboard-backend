namespace Leaderboard.Domain.Entities;

/// <summary>One per proposed recipient, including departures that produce no credit.</summary>
public sealed class CombatXpDecision
{
    public Guid CombatId { get; set; }
    public Guid HeroId { get; set; }
    public Guid PlayerId { get; set; }
    public DateTimeOffset CheckedAt { get; set; }
    public DateTimeOffset? LeftAt { get; set; }
    public bool Eligible { get; set; }
}
