namespace Leaderboard.Domain.ValueObjects;

public sealed record HeroCounterDefinition(string Key, string? EventType, int IntroducedInVersion)
{
    public const string LobbiesJoined = "lobbies_joined";
    public const string DungeonsStarted = "dungeons_started";

    public const string GamesCompleted = "games_completed";
    public const string DungeonsCompleted = "dungeons_completed";

    public const int LobbyVersion = 1;
    public const int MatchVersion = 3;

    // A v3 publication discarded the starting rosters. Rebuild once before reusing them.
    public const int CurrentVersion = 4;

    public static IReadOnlyList<HeroCounterDefinition> All { get; } =
        Array.AsReadOnly<HeroCounterDefinition>([
            new(LobbiesJoined, "player.game-session-participant-joined", LobbyVersion),
            new(DungeonsStarted, "dungeon.dungeon-run-started", 2),
            // These counters require both the roster and the result, possibly in separate batches.
            new(GamesCompleted, null, MatchVersion),
            new(DungeonsCompleted, null, MatchVersion),
        ]);
}
