namespace Leaderboard.Infrastructure.Persistence.Warehouse;

/// <summary>Checkpointed facts for one unpublished generation. Removed on activation.</summary>
public sealed class WarehouseRunParticipant
{
    public Guid GenerationId { get; init; }
    public Guid MessageId { get; init; }
    public Guid DungeonId { get; init; }
    public Guid GameSessionId { get; init; }
    public required string HeroId { get; init; }
    public bool? Won { get; init; }
}
