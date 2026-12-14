namespace Leaderboard.Domain.ValueObjects;

/// <summary>Increments to add to the warehouse for one batch of new actions.</summary>
public sealed record WarehouseDelta(
    IReadOnlyList<PlayerStatisticsDelta> Players,
    IReadOnlyList<PlayerActionStatisticsDelta> Actions
)
{
    public IReadOnlyList<HeroLobbyDelta> HeroLobbies { get; init; } = [];
    public IReadOnlyList<HeroDungeonDelta> HeroDungeons { get; init; } = [];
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

public sealed record HeroLobbyDelta(string HeroId, long LobbiesJoined);

public sealed record HeroDungeonDelta(string HeroId, long DungeonsStarted);
