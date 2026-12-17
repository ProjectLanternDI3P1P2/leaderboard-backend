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
);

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
);

public sealed record ProfileRequest(string PlayerId, string? HeroId, string? Outcome, int Page)
{
    public const int PageSize = 20;
}

public sealed record ProfileResult(PlayerProfile? Profile, bool Unavailable = false);
