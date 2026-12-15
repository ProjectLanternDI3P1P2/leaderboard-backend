namespace Leaderboard.Infrastructure.ExternalServices;

public sealed class PlayerApiOptions
{
    public const string SectionName = "PlayerApi";

    public string? BaseAddress { get; init; }
}
