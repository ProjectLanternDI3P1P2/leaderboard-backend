namespace Leaderboard.Domain.Entities;

/// <summary>The first valid Reward result processed for a combat, before Player exclusions.</summary>
public sealed class CombatXpReceipt
{
    public Guid CombatId { get; set; }
    public Guid SourceMessageId { get; set; }
    public Guid DungeonMessageId { get; set; }
    public Guid RunId { get; set; }
    public Guid SessionId { get; set; }
    public int DungeonLevel { get; set; }
    public int Floor { get; set; }
    public int? PartySize { get; set; }
    public int FormulaVersion { get; set; }
    public int SchemaVersion { get; set; }
    public long Amount { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}
