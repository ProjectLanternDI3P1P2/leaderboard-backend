namespace Leaderboard.Domain.ValueObjects;

public sealed record HeroCounterDefinition(string Key, string? EventType, int IntroducedInVersion)
{
    public const string LobbiesJoined = "lobbies_joined";
    public const string DungeonsStarted = "dungeons_started";

    public const string GamesCompleted = "games_completed";
    public const string DungeonsCompleted = "dungeons_completed";
    public const string BossesKilled = "bosses_killed";
    public const string SecondaryBossesKilled = "secondary_bosses_killed";

    public const int LobbyVersion = 1;
    public const int MatchVersion = 3;

    // Older generations lack defeated monster counts. Backfill once before copying them.
    public const int BossVersion = 5;

    // Replay pre-v6 participations once to recover dates, final floors and abandonments.
    public const int CurrentVersion = 6;

    /// <summary>Counters exposed by the hero profile. Boss kills are used in rankings.</summary>
    public static IReadOnlyList<HeroCounterDefinition> All { get; } =
        Array.AsReadOnly<HeroCounterDefinition>([
            new(LobbiesJoined, "player.game-session-participant-joined", LobbyVersion),
            new(DungeonsStarted, "dungeon.dungeon-run-started", 2),
            // These counters require both the roster and the result, possibly in separate batches.
            new(GamesCompleted, null, MatchVersion),
            new(DungeonsCompleted, null, MatchVersion),
        ]);
}
