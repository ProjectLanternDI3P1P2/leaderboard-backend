namespace Leaderboard.Infrastructure.Persistence.Warehouse;

/// <summary>Per-message rosters and results retained across increments for late participants.</summary>
public sealed class WarehouseRunParticipant
{
    public Guid GenerationId { get; init; }
    public Guid MessageId { get; init; }
    public Guid DungeonId { get; init; }
    public Guid GameSessionId { get; init; }
    public required string HeroId { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    public long? FinalFloor { get; init; }
    public bool Abandoned { get; init; }
    public bool? Won { get; init; }
}
