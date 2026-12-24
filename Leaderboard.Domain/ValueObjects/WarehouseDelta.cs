namespace Leaderboard.Domain.ValueObjects;

/// <summary>Increments to add to the warehouse for one batch of new actions.</summary>
public sealed record WarehouseDelta(
    IReadOnlyList<PlayerStatisticsDelta> Players,
    IReadOnlyList<PlayerActionStatisticsDelta> Actions
)
{
    public IReadOnlyList<ContextFact> Contexts { get; init; } = [];
    public IReadOnlyList<PlayerAction> Facts { get; init; } = [];
    public IReadOnlyList<HeroCounterDelta> HeroCounters { get; init; } = [];
    public IReadOnlyList<RunParticipation> Participations { get; init; } = [];
}

public sealed record PlayerStatisticsDelta(
    string PlayerId,
    long TotalActions,
    DateTimeOffset LastActionAt
);

public sealed record PlayerActionStatisticsDelta(
    string PlayerId,
    string ActionType,
    long ActionCount,
    decimal ValueTotal
);

public sealed record HeroCounterDelta(string Key, string HeroId, long Count);

public sealed record ContextFact(
    Guid MessageId,
    Guid TransactionId,
    DateTimeOffset OccurredAt,
    DateTimeOffset ReceivedAt,
    string EventType,
    string Body
);
