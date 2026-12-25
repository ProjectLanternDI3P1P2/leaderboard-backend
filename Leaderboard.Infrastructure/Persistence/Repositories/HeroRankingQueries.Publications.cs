using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Infrastructure.Persistence.Repositories;

public sealed partial class HeroRankingQueries
{
    private sealed record PublishedEntry(
        string HeroId,
        string? HeroName,
        string? Owner,
        string? PlayerName,
        string? Handle,
        string ClassCode,
        int Level,
        long Xp,
        long Score,
        long Wins,
        long Runs,
        DateTimeOffset? LastActivity,
        string PeriodId,
        DateTimeOffset? StartAt,
        DateTimeOffset? EndAt,
        bool Complete,
        DateTimeOffset? Activated,
        DateTimeOffset Cutoff,
        string Rules,
        bool Previous
    )
    {
        public RankedHero ToRankedHero() =>
            new(
                new HeroRanking
                {
                    HeroId = HeroId,
                    HeroName = HeroName ?? HeroId,
                    PlayerId = Owner,
                    PlayerName = PlayerName,
                    HeroClass = ClassCode,
                    Level = Level,
                    AllTimeXp = Xp,
                    Runs = (int)Math.Min(int.MaxValue, Runs),
                    WinRate = Runs == 0 ? 0 : (double)Wins / Runs,
                    LastActivityAt = LastActivity,
                },
                Xp,
                Score,
                Wins,
                Handle
            );
    }

    private async Task<RankingData?> ReadPublicationAsync(string period, CancellationToken token)
    {
        if (useDemoRanking || !dbContext.Database.IsNpgsql())
            return null;

        // Resolve identities against the active projection only; never archive names
        // or public handles alongside historical positions.
        var rows = await dbContext
            .Database.SqlQuery<PublishedEntry>(
                $"""
                SELECT e.hero_id AS "HeroId", h.hero_name AS "HeroName",h.player_id AS "Owner",
                    h.player_name AS "PlayerName", h.public_handle AS "Handle",e.class_code AS "ClassCode",
                    e.level AS "Level",e.xp AS "Xp",e.score AS "Score",e.wins AS "Wins",e.runs AS "Runs",
                    e.last_activity AS "LastActivity",p.period_id AS "PeriodId",
                    nullif(p.start_at,'epoch'::timestamptz) AS "StartAt",nullif(p.end_at,'infinity'::timestamptz) AS "EndAt",
                    p.complete AS "Complete",s.activated_at AS "Activated",s.consolidated_until AS "Cutoff",p.rule_version AS "Rules",
                    v.revision<>p.revision AS "Previous"
                FROM warehouse_ranking_latest p JOIN warehouse_state s ON p.start_at<=s.consolidated_until AND s.consolidated_until<p.end_at
                JOIN warehouse_ranking_periods v ON v.period_id=p.period_id AND v.revision BETWEEN p.revision-1 AND p.revision AND v.rule_version=p.rule_version
                JOIN warehouse_ranking_entries e ON e.snapshot_id=v.snapshot_id
                JOIN warehouse_hero_rankings h ON h.generation_id=s.active_generation_id AND h.hero_id=e.hero_id
                WHERE p.kind={period}
                """
            )
            .ToListAsync(token);
        var current = rows.FirstOrDefault(e => !e.Previous);
        if (current == null)
            return null;
        var previous = rows.Where(e => e.Previous).Select(e => e.ToRankedHero()).ToList();
        return new RankingData(
            rows.Where(e => !e.Previous).Select(e => e.ToRankedHero()).ToList(),
            current.Activated,
            true,
            RankingCatalogue.Published(current.Rules),
            previous.Count > 0 ? previous : null,
            SeasonFor(current.Cutoff),
            new RankingPeriodInfo(period, current.StartAt, current.EndAt, current.Complete)
        );
    }

    private static RankingSeason? SeasonFor(DateTimeOffset? instant)
    {
        if (instant is not { } at)
            return null;
        int quarter = (at.UtcDateTime.Month - 1) / 3 + 1;
        var start = new DateTimeOffset(
            at.UtcDateTime.Year,
            quarter * 3 - 2,
            1,
            0,
            0,
            0,
            TimeSpan.Zero
        );
        return new($"season:{start:yyyy-MM-dd}", $"Season {start.Year} Q{quarter}", start, null);
    }

    // Creation is a Player fact. A first XP credit only establishes first observation.
    private Task<DateTimeOffset?> ReadCreationAsync(string heroId, CancellationToken token) =>
        dbContext.Database.IsNpgsql()
            ? dbContext
                .Database.SqlQuery<DateTimeOffset?>(
                    $"""
                    SELECT min(occurred_at) AS "Value" FROM warehouse_active_facts
                    WHERE hero_id={heroId} AND action_type='player.hero-created'
                    """
                )
                .SingleAsync(token)
            : Task.FromResult<DateTimeOffset?>(null);

    private async Task<bool> HasBossCoverageAsync(string[] heroIds, CancellationToken token) =>
        dbContext.Database.IsNpgsql()
        && await dbContext
            .Database.SqlQuery<bool>(
                $"""
                SELECT coalesce(bool_and(confirmed),false) AS "Value" FROM warehouse_score_coverage WHERE hero_id=ANY({heroIds})
                """
            )
            .SingleAsync(token);

    public Task<HeroAchievements> GetAchievementsAsync(string heroId, CancellationToken token) =>
        GetAchievementsAsync(heroId, null, token);

    public Task<HeroAchievements> GetAchievementsAsync(
        string heroId,
        string? heroClass,
        CancellationToken token
    ) => ReadAchievementsAsync(heroId, "hero", heroClass, token);

    public Task<HeroAchievements> GetPlayerAchievementsAsync(
        Guid playerId,
        CancellationToken token
    ) => ReadAchievementsAsync(playerId.ToString("D"), "player", null, token);

    private async Task<HeroAchievements> ReadAchievementsAsync(
        string ownerId,
        string scope,
        string? heroClass,
        CancellationToken token
    )
    {
        if (useDemoRanking || !dbContext.Database.IsNpgsql())
            return new([], null);
        await using var tx = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.RepeatableRead,
            token
        );
        var asOf = await ActiveGeneration()
            .Select(s => s.ConsolidatedUntil)
            .SingleOrDefaultAsync(token);
        var items = await dbContext
            .Database.SqlQuery<HeroAchievement>(
                $"""
                SELECT achievement_id AS "AchievementId",version AS "Version",label AS "Label",
                       stat_key AS "StatKey",target AS "Target",value AS "Value",complete AS "Complete",
                       granted_at AS "GrantedAt",retired AS "Retired",unlock_rate AS "UnlockRate",
                       scope AS "Scope",hero_class AS "HeroClass",label_en AS "LabelEn",
                       condition_fr AS "ConditionFr",condition_en AS "ConditionEn",class_progress AS "ClassProgress"
                FROM warehouse_achievement_journal({ownerId},{scope},{heroClass}::text)
                ORDER BY "GrantedAt" DESC NULLS LAST,"AchievementId"
                """
            )
            .ToListAsync(token);
        await tx.CommitAsync(token);
        return new(items, asOf);
    }
}
