namespace Leaderboard.Domain.ValueObjects;

/// <summary>A received event, decoded into what the warehouse counts.</summary>
/// <param name="Value">
/// <c>decimal</c>, not <c>double</c>: sums must not depend on batch boundaries, so a
/// resumed rebuild ends with exactly the totals of a rebuild run in one go.
/// </param>
public sealed record PlayerAction(
    Guid MessageId,
    string PlayerId,
    string ActionType,
    decimal Value,
    DateTimeOffset OccurredAt
)
{
    public string? HeroId { get; init; }
    public RunParticipation? Participation { get; init; }
    public int BossesKilled { get; init; }
    public int SecondaryBossesKilled { get; init; }

    /// <summary>For a run start: how many heroes it starts with; 0 for any other action.</summary>
    public int PartySize { get; init; }
}

/// <summary>Won is null for the starting roster and records the outcome for a terminal actor.</summary>
public sealed record RunParticipation(
    Guid MessageId,
    Guid DungeonId,
    Guid GameSessionId,
    string HeroId,
    bool? Won,
    DateTimeOffset? EndedAt = null,
    long? FinalFloor = null,
    bool Abandoned = false
);
