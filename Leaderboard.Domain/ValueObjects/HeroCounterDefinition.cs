namespace Leaderboard.Domain.ValueObjects;

public sealed record HeroCounterDefinition(string Key, string EventType, int IntroducedInVersion)
{
    public const string LobbiesJoined = "lobbies_joined";
    public const string DungeonsStarted = "dungeons_started";

    public const int LobbyVersion = 1;
    public const int CurrentVersion = 2;

    public static IReadOnlyList<HeroCounterDefinition> All { get; } =
        Array.AsReadOnly<HeroCounterDefinition>([
            new(LobbiesJoined, "player.game-session-participant-joined", LobbyVersion),
            new(DungeonsStarted, "dungeon.dungeon-run-started", 2),
        ]);
}
