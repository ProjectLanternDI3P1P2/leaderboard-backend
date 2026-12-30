using System.Text.Json.Serialization;
using Leaderboard.Domain.ValueObjects;

namespace Leaderboard.Application.Features.HeroRanking;

public sealed record HeroRankingEntry(
    int Rank,
    int? RankDelta,
    string HeroId,
    string HeroName,
    string HeroClass,
    int Level,
    long TotalXp,
    int Runs,
    double WinRate,
    DateTimeOffset? LastActivityAt,
    string? PlayerId,
    string? PlayerName,
    bool IsPending,
    bool IsNew = false,
    long Score = 0,
    long? SortValue = null,
    string? ProfileRef = null
)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HeroVisual? Visual { get; init; }
}

public sealed record RankingStatusDetail(
    int? LagSeconds = null,
    int? PendingCount = null,
    DateTimeOffset? CorrectUpTo = null,
    double? RebuildProgress = null,
    DateTimeOffset? SnapshotAt = null,
    DateTimeOffset? FrozenAt = null,
    string? Reason = null
);

public sealed record RankingSeason(
    string Id,
    string Label,
    DateTimeOffset OpenedAt,
    string? PreviousSeasonId
);

public sealed record RankingPeriodInfo(
    string Kind,
    DateTimeOffset? StartAt,
    DateTimeOffset? EndAt,
    bool Complete
);

public sealed record HeroAchievement(
    string AchievementId,
    int Version,
    string Label,
    string StatKey,
    long Target,
    long? Value,
    bool Complete,
    DateTimeOffset? GrantedAt,
    bool Retired,
    double? UnlockRate,
    string Scope = "hero",
    string? HeroClass = null,
    string? LabelEn = null,
    string? ConditionEn = null,
    string[]? ClassProgress = null
);

public sealed record HeroAchievements(IReadOnlyList<HeroAchievement> Items, DateTimeOffset? AsOf);

public sealed record HeroRankingPage(
    DateTimeOffset? ConsolidatedAt,
    string Status,
    RankingStatusDetail StatusDetail,
    RankingSeason Season,
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<HeroRankingEntry> Entries,
    IReadOnlyList<HeroRankingEntry> Me
)
{
    public RankingPeriodInfo? PeriodInfo { get; init; }
    public IReadOnlyList<RankingStatistic> Catalogue { get; init; } =
        RankingCatalogue.Default.Statistics;
}

public sealed record ClassLeader(string HeroClass, HeroRankingEntry? Entry);

public sealed record PublicHeroRanking(
    DateTimeOffset? ConsolidatedAt,
    RankingSeason Season,
    int TotalCount,
    IReadOnlyList<HeroRankingEntry> Podium,
    IReadOnlyList<ClassLeader> LeadersByClass,
    IReadOnlyList<HeroRankingEntry> Top,
    int Page,
    int PageSize,
    IReadOnlyList<HeroRankingEntry> Entries
)
{
    public RankingPeriodInfo? PeriodInfo { get; init; }
    public IReadOnlyList<RankingStatistic> Catalogue { get; init; } =
        RankingCatalogue.Default.Statistics;
}

/// <param name="PartySize">Heroes the run started with: 1 for a solo run.</param>
/// <param name="Teammates">
/// The other heroes of the run, only those whose player has a public handle: nothing private leaves.
/// </param>
public sealed record HeroRun(
    string Outcome,
    string HeroId,
    long FinalFloor,
    long Xp,
    DateTimeOffset EndedAt,
    int? PartySize = null,
    IReadOnlyList<RunTeammate>? Teammates = null
)
{
    public IReadOnlyList<RunTeammate> Teammates { get; init; } = Teammates ?? [];
}

public sealed record RunTeammate(string HeroId, string HeroName, string PublicHandle);

public sealed record HeroRankingDetail(
    string HeroId,
    string HeroName,
    string HeroClass,
    int Level,
    int? NgTier,
    DateTimeOffset? CreatedAt,
    long XpIntoLevel,
    long XpForNextLevel,
    IReadOnlyList<HeroRun> LastRuns,
    int BossesDefeated,
    long DeepestFloor,
    string? PlayerId,
    bool IsDemo = false
)
{
    public string? ProfileRef { get; init; }
    public bool BossesCovered { get; init; } = IsDemo;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HeroVisual? Visual { get; init; }
}

/// <summary>Progression read from the XP ledger, exact as soon as a combat is credited.</summary>
public sealed record HeroLiveProgress(
    Guid HeroId,
    int Level,
    long XpIntoLevel,
    long XpForNextLevel,
    Guid? LastCombatId,
    long? LastCombatXp
)
{
    /// <summary>Credited XP of the requested run only; omitted for ordinary progress reads.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? RunXp { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Guid>? RunCombatIds { get; init; }

    /// <summary>Settled combat credits, including confirmed exclusions that award no XP.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Guid>? RunSettledCombatIds { get; init; }
}

public sealed record HeroStatistic(string Key, long Value);

public sealed record HeroStatistics(
    string HeroId,
    DateTimeOffset? ConsolidatedAt,
    bool IsConsolidating,
    bool IsDemo,
    IReadOnlyList<HeroStatistic> Statistics
);

/// <summary>Exact minor units encoded as strings, including balances beyond JavaScript's safe integer range.</summary>
public sealed record WalletStatistics(
    string Currency,
    int Scale,
    DateTimeOffset CoverageStart,
    long LedgerSequence,
    string GoldEarned,
    string GoldSpent,
    string GoldBalance,
    string LargestGoldGain,
    string PeakGoldBalance,
    string WalletId
);

/// <summary>The filters and the page asked of the authenticated ranking.</summary>
public sealed record HeroRankingRequest(
    string? PlayerId,
    string? HeroClass,
    string Period,
    string? Search,
    string Sort,
    int Page,
    int PageSize
);

public interface IHeroRankingQueries
{
    Task<HeroRankingPage> GetPageAsync(
        HeroRankingRequest request,
        CancellationToken cancellationToken
    );

    Task<PublicHeroRanking> GetPublicAsync(
        string? heroClass,
        string period,
        string? search,
        string sort,
        int page,
        int pageSize,
        CancellationToken cancellationToken
    );
    Task<ProfileResult> GetProfileAsync(
        ProfileRequest request,
        CancellationToken cancellationToken
    );
    Task<HeroRankingDetail?> GetDetailAsync(string heroId, CancellationToken cancellationToken);

    /// <summary>One entry per distinct hero, in the order asked.</summary>
    Task<IReadOnlyList<HeroLiveProgress>> GetProgressAsync(
        IReadOnlyCollection<Guid> heroIds,
        CancellationToken cancellationToken,
        Guid? runId = null
    );
    Task<IReadOnlyList<WalletStatistics>> GetWalletStatisticsAsync(
        Guid playerId,
        CancellationToken token
    );

    Task<HeroAchievements> GetAchievementsAsync(
        string heroId,
        string? heroClass,
        CancellationToken token
    );

    Task<HeroAchievements> GetPlayerAchievementsAsync(Guid playerId, CancellationToken token);
    Task<StatisticsExplorer> GetExplorerAsync(StatisticsRequest request, CancellationToken token);
    Task<HeroStatistics> GetStatisticsAsync(string heroId, CancellationToken cancellationToken);

    /// <summary>
    /// Where the hero stands in the active generation, ranked like the public table (score, then
    /// experience). A hero with neither is not ranked.
    /// </summary>
    Task<HeroRankPosition> GetRankPositionAsync(string heroId, CancellationToken cancellationToken);
}

/// <param name="Rank">1 is the best; null when the hero is not ranked.</param>
/// <param name="RankedHeroes">The size of the ranking.</param>
public sealed record HeroRankPosition(long? Rank, long RankedHeroes);
