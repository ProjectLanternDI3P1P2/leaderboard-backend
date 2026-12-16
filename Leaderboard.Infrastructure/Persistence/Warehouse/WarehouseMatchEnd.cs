namespace Leaderboard.Infrastructure.Persistence.Warehouse;

/// <summary>A durable match-end notification awaiting a warehouse rebuild.</summary>
public sealed class WarehouseMatchEnd
{
    public Guid MessageId { get; init; }
    public DateTimeOffset ReceivedAt { get; init; }
}
