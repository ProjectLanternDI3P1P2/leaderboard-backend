namespace Leaderboard.Infrastructure.Persistence.Warehouse;

/// <summary>Only the ID survives, so replaying raw history cannot recreate an owner link.</summary>
public sealed class ExcludedHero
{
    public required string HeroId { get; init; }
}
