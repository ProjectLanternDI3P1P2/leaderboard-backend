using System.Text.Json.Serialization;

namespace Leaderboard.Application.Features.HeroRanking;

public sealed record ProfileHero(
    string HeroId,
    string Name,
    string ClassName,
    int Level,
    long TotalXp,
    long? Rank,
    long Runs,
    long Victories,
    long BossesDefeated
)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HeroVisual? Visual { get; init; }
}

public sealed record PlayerProfile(
    string DisplayName,
    string? PublicHandle,
    int NewGamePlusLevel,
    int CompletedSessionCount,
    IReadOnlyList<ProfileHero> Heroes,
    IReadOnlyList<HeroRun> Runs,
    long TotalCount,
    int Page,
    int PageSize,
    bool IsDemo,
    string? ProfileRef = null
)
{
    public bool BossesCovered { get; init; } = IsDemo;
}

/// <param name="Party">
/// Only the runs started alone (<c>solo</c>) or with two heroes or more (<c>group</c>); null: both.
/// </param>
public sealed record ProfileRequest(
    string PlayerId,
    string? HeroId,
    string? Outcome,
    int Page,
    string? Party = null
)
{
    public const int PageSize = 20;
}

public sealed record ProfileResult(PlayerProfile? Profile, bool Unavailable = false);
