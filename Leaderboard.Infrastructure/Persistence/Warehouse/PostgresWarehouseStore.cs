using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Leaderboard.Infrastructure.Persistence.Warehouse;

public sealed class PostgresWarehouseStore(
    LeaderboardDbContext dbContext,
    PlayerHeroProfilesClient? heroProfiles = null,
    RankingCatalogue? catalogue = null
) : IWarehouseStore
{
    public async Task<WarehouseRebuild?> StartNextPendingAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        WarehouseRebuild? rebuild = await dbContext
            .WarehouseRebuilds.Where(r => r.Status == WarehouseRebuildStatus.Pending)
            .OrderBy(r => r.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (rebuild is null)
        {
            return null;
        }

        rebuild.Start(now);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return rebuild;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another replica started it first.
            dbContext.Entry(rebuild).State = EntityState.Detached;
            return null;
        }
    }

    public async Task<IWarehouseBatch> BeginBatchAsync(
        WarehouseRebuild rebuild,
        CancellationToken cancellationToken
    )
    {
        // A missing profile can also mean "unknown". Only an explicit active profile
        // can lift an exclusion, before replaying a fresh generation from the start.
        string[] restored =
            rebuild.EventsProcessed == 0 && heroProfiles?.IsConfigured == true
                ? await ReadRestoredIdsAsync(heroProfiles, cancellationToken)
                : [];

        IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );
        try
        {
            if (restored.Length > 0)
                await dbContext
                    .ExcludedHeroes.Where(hero => restored.Contains(hero.HeroId))
                    .ExecuteDeleteAsync(cancellationToken);

            await SeedIncrementAsync(rebuild, cancellationToken);
            return new PostgresWarehouseBatch(
                dbContext,
                transaction,
                rebuild.GenerationId,
                rebuild.BaseGenerationId.HasValue
            );
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public async Task ActivateAsync(WarehouseRebuild rebuild, CancellationToken cancellationToken)
    {
        // Finish every HTTP lookup before starting the publication transaction.
        WarehouseHeroProfiles? profiles =
            heroProfiles?.IsConfigured == true
                ? await WarehouseHeroProfiles.ReadAsync(dbContext, heroProfiles, cancellationToken)
                : null;

        await using IDbContextTransaction transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        WarehouseState state = await dbContext.WarehouseState.SingleAsync(
            s => s.Id == WarehouseState.SingletonId,
            cancellationToken
        );
        Guid generation = rebuild.GenerationId;
        var previous = state.ActiveGenerationId;
        if (rebuild.BaseGenerationId is { } source)
        {
            if (source != state.ActiveGenerationId || state.HistoryGenerationId is not { } history)
                throw new InvalidOperationException("The incremental base is no longer active.");

            // A profile-only publication may have had no event batches.
            await SeedIncrementAsync(rebuild, cancellationToken);
            await ConsolidateMatchesAsync(generation, history, cancellationToken);
            await PublishHistoryAsync(generation, history, cancellationToken);
        }
        else
        {
            await ConsolidateMatchesAsync(generation, generation, cancellationToken);
            state.HistoryGenerationId = generation;
        }

        if (profiles is not null)
            await ApplyProfilesAsync(generation, profiles, cancellationToken);

        bool reconcile =
            rebuild.EffectiveHeroStatisticsVersion >= HeroCounterDefinition.EvidenceVersion;
        bool covered = false;
        if (reconcile)
        {
            // The new pointer is visible only to this transaction until all projections commit.
            state.ActiveGenerationId = generation;
            await dbContext.SaveChangesAsync(cancellationToken);
            covered = await ReconcileFightersAsync(generation, cancellationToken);
        }

        // A pre-upgrade checkpoint resumed after its first batch still lacks
        // monster counts. Keep its original XP ranking until the full v5 backfill.
        state.RankingRules = null;
        if (rebuild.EffectiveHeroStatisticsVersion >= HeroCounterDefinition.BossVersion)
        {
            var rules = catalogue ?? RankingCatalogue.Default;
            await UpdateScoresAsync(generation, rules, cancellationToken);
            await SaveScoreRulesAsync(generation, rules, covered, cancellationToken);
            state.RankingRules = rules.Rules;
        }
        state.PreviousGenerationId = previous;
        state.ActiveGenerationId = rebuild.GenerationId;
        state.ActivatedAt = rebuild.CompletedAt;
        state.ConsolidatedUntil = rebuild.ConsolidatedUntil;

        await dbContext.SaveChangesAsync(cancellationToken);
        if (reconcile)
        {
            await dbContext.Database.ExecuteSqlAsync(
                $"""
                SELECT warehouse_ranking_capture({generation},{rebuild.ConsolidatedUntil},{rebuild.CompletedAt},{state.RankingRules},{covered});
                SELECT warehouse_refresh_evidence();
                SELECT warehouse_ranking_evaluate({generation},{rebuild.ConsolidatedUntil},{rebuild.CompletedAt});
                """,
                cancellationToken
            );
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<bool> ReconcileFightersAsync(Guid generation, CancellationToken token)
    {
        await dbContext.Database.ExecuteSqlAsync(
            $"""
            UPDATE combat_acceptances SET published=true WHERE NOT published;
            UPDATE warehouse_hero_dungeon_statistics SET bosses_killed=0,secondary_bosses_killed=0
            WHERE generation_id={generation} AND (bosses_killed<>0 OR secondary_bosses_killed<>0);
            INSERT INTO warehouse_hero_dungeon_statistics(generation_id,hero_id,bosses_killed,secondary_bosses_killed)
            SELECT {generation},hero_id,sum(bosses_killed),sum(secondary_bosses_killed)
            FROM warehouse_ranking_kills GROUP BY hero_id
            ON CONFLICT(generation_id,hero_id) DO UPDATE SET bosses_killed=excluded.bosses_killed,
                secondary_bosses_killed=excluded.secondary_bosses_killed;
            """,
            token
        );
        return await dbContext
            .Database.SqlQueryRaw<bool>(
                """
                SELECT coalesce(bool_and(confirmed),false) AND NOT EXISTS (
                    SELECT FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
                    WHERE f.action_type='combat.combat-completed' AND NOT EXISTS(
                        SELECT FROM combat_acceptances a WHERE a.acceptance_id::text=f.evidence->>'dungeonAcceptanceId'
                            AND a.hero_id::text=f.hero_id AND published))
                AS "Value" FROM warehouse_ranking_fighters
                """
            )
            .SingleAsync(token);
    }

    private Task<int> SaveScoreRulesAsync(
        Guid generation,
        RankingCatalogue rules,
        bool covered,
        CancellationToken token
    )
    {
        var inputs = rules.Statistics.Where(item => item.Counted).ToArray();
        return dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO warehouse_score_rules (generation_id, key, weight, covered, rule_version)
            SELECT {generation}, r.*, {rules.Rules} FROM unnest(
                {inputs.Select(item => item.Key).ToArray()},
                {inputs.Select(item => item.Multiplier).ToArray()},
                {inputs.Select(item =>
                item.Covered
                || (
                    covered
                    && item.Key
                        is HeroCounterDefinition.BossesKilled
                            or HeroCounterDefinition.SecondaryBossesKilled
                )
            ).ToArray()}) AS r
            """,
            token
        );
    }

    // A rules-only generation also goes through here, even when no events were received.
    // Always use the raw counters, so changing a multiplier never compounds a previous score.
    private Task<int> UpdateScoresAsync(
        Guid generation,
        RankingCatalogue rules,
        CancellationToken token
    ) =>
        dbContext.Database.ExecuteSqlAsync(
            $"""
            WITH scores AS (
                SELECT h.hero_id,
                    h.total_xp * {rules.Weight(RankingCatalogue.TotalXp)}
                    + h.level::bigint * {rules.Weight(RankingCatalogue.Level)}
                    + COALESCE(d.dungeons_completed, 0) * {rules.Weight(
                HeroCounterDefinition.DungeonsCompleted
            )}
                    + COALESCE(d.bosses_killed, 0) * {rules.Weight(
                HeroCounterDefinition.BossesKilled
            )}
                    + COALESCE(d.secondary_bosses_killed, 0) * {rules.Weight(
                HeroCounterDefinition.SecondaryBossesKilled
            )}
                    + COALESCE(d.games_completed, 0) * {rules.Weight(
                HeroCounterDefinition.GamesCompleted
            )}
                    + COALESCE(d.dungeons_started, 0) * {rules.Weight(
                HeroCounterDefinition.DungeonsStarted
            )}
                    + COALESCE(l.lobbies_joined, 0) * {rules.Weight(
                HeroCounterDefinition.LobbiesJoined
            )}
                    AS score
                FROM warehouse_hero_rankings h
                LEFT JOIN warehouse_hero_dungeon_statistics d USING (generation_id, hero_id)
                LEFT JOIN warehouse_hero_lobby_statistics l USING (generation_id, hero_id)
                WHERE h.generation_id = {generation}
            )
            UPDATE warehouse_hero_rankings h SET score = s.score
            FROM scores s WHERE h.generation_id = {generation} AND h.hero_id = s.hero_id
            """,
            token
        );

    // Carry forward only aggregate rows. The copy and the first checkpoint share
    // a transaction so a retry never adds the same baseline twice.
    private async Task SeedIncrementAsync(WarehouseRebuild rebuild, CancellationToken token)
    {
        if (rebuild.EventsProcessed != 0 || rebuild.BaseGenerationId is not { } source)
            return;

        Guid target = rebuild.GenerationId;
        await dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO warehouse_player_statistics (generation_id, player_id, total_actions, last_action_at)
            SELECT {target}, player_id, total_actions, last_action_at
            FROM warehouse_player_statistics WHERE generation_id = {source};

            INSERT INTO warehouse_player_action_statistics (generation_id, player_id, action_type, action_count, value_total)
            SELECT {target}, player_id, action_type, action_count, value_total
            FROM warehouse_player_action_statistics WHERE generation_id = {source};

            INSERT INTO warehouse_hero_rankings
                (generation_id, hero_id, player_id, player_name, public_handle, hero_name, hero_class_id, total_xp, level, first_seen_at, last_activity_at)
            SELECT {target}, hero_id, player_id, player_name, public_handle, hero_name, hero_class_id, total_xp, level, first_seen_at, last_activity_at
            FROM warehouse_hero_rankings WHERE generation_id = {source};

            INSERT INTO warehouse_hero_lobby_statistics (generation_id, hero_id, lobbies_joined)
            SELECT {target}, hero_id, lobbies_joined
            FROM warehouse_hero_lobby_statistics WHERE generation_id = {source};

            INSERT INTO warehouse_hero_dungeon_statistics
                (generation_id, hero_id, dungeons_started, games_completed, dungeons_completed,
                 bosses_killed, secondary_bosses_killed, runs_in_party, runs_solo)
            SELECT {target}, hero_id, dungeons_started, games_completed, dungeons_completed,
                   bosses_killed, secondary_bosses_killed, runs_in_party, runs_solo
            FROM warehouse_hero_dungeon_statistics WHERE generation_id = {source};
            """,
            token
        );
    }

    // Only the new message IDs and roster facts move into the shared history.
    // Until the snapshot switches, an interrupted generation owns its own private rows.
    private Task<int> PublishHistoryAsync(Guid generation, Guid history, CancellationToken token) =>
        dbContext.Database.ExecuteSqlAsync(
            $"""
            UPDATE warehouse_processed_messages SET generation_id = {history} WHERE generation_id = {generation};
            UPDATE warehouse_action_facts SET generation_id = {history} WHERE generation_id = {generation};
            UPDATE warehouse_run_participants SET generation_id = {history} WHERE generation_id = {generation};
            """,
            token
        );

    // Reconcile just the runs touched in this generation. An old end paired with
    // a late roster adds only heroes absent from every previously published pairing.
    private Task<int> ConsolidateMatchesAsync(
        Guid generation,
        Guid history,
        CancellationToken token
    ) =>
        dbContext.Database.ExecuteSqlAsync(
            $"""
            WITH incoming AS (
                SELECT message_id, dungeon_id, game_session_id, hero_id, won, false AS published
                FROM warehouse_run_participants WHERE generation_id = {generation}
            ), touched AS (
                SELECT DISTINCT dungeon_id, game_session_id FROM incoming
            ), facts AS (
                SELECT * FROM incoming
                UNION ALL
                SELECT r.message_id, r.dungeon_id, r.game_session_id, r.hero_id, r.won, true
                FROM touched JOIN warehouse_run_participants r USING (dungeon_id, game_session_id)
                WHERE r.generation_id = {history} AND r.generation_id <> {generation}
            ), matches AS (
                SELECT DISTINCT message_id, dungeon_id, game_session_id, published
                FROM facts WHERE won IS NOT NULL
            ), participants AS (
                SELECT m.message_id, r.hero_id, false AS won, m.published AND r.published AS counted
                FROM matches m JOIN facts r USING (dungeon_id, game_session_id)
                WHERE r.won IS NULL
                UNION ALL
                SELECT message_id, hero_id, won, published FROM facts WHERE won IS NOT NULL
            ), contributions AS (
                SELECT message_id, hero_id, bool_or(won) AS won
                FROM participants GROUP BY message_id, hero_id HAVING NOT bool_or(counted)
            )
            INSERT INTO warehouse_hero_dungeon_statistics AS stats
                (generation_id, hero_id, games_completed, dungeons_completed)
            SELECT {generation}, hero_id, count(*), count(*) FILTER (WHERE won)
            FROM contributions GROUP BY hero_id
            ON CONFLICT (generation_id, hero_id) DO UPDATE SET
                games_completed = stats.games_completed + excluded.games_completed,
                dungeons_completed = stats.dungeons_completed + excluded.dungeons_completed
            """,
            token
        );

    private async Task<string[]> ReadRestoredIdsAsync(
        PlayerHeroProfilesClient player,
        CancellationToken token
    )
    {
        var excluded = await dbContext
            .ExcludedHeroes.Select(hero => hero.HeroId)
            .ToListAsync(token);
        var restored = await player.ReadAsync(excluded.Select(Guid.Parse), token);
        return restored.Keys.Select(id => id.ToString("D")).ToArray();
    }

    private async Task ApplyProfilesAsync(
        Guid generationId,
        WarehouseHeroProfiles profiles,
        CancellationToken token
    )
    {
        string[] missing = profiles.Missing;
        if (missing.Length > 0)
        {
            // Delete across generations at the same instant as the switch. Counters
            // and player action totals have no owner-to-hero link and stay intact.
            await dbContext
                .HeroRankingSnapshots.Where(hero => missing.Contains(hero.HeroId))
                .ExecuteDeleteAsync(token);
            await dbContext
                .HeroRankings.Where(hero => missing.Contains(hero.HeroId))
                .ExecuteUpdateAsync(
                    update =>
                        update
                            .SetProperty(hero => hero.PlayerId, (string?)null)
                            .SetProperty(hero => hero.PlayerName, (string?)null),
                    token
                );
            await dbContext.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO warehouse_excluded_heroes (hero_id)
                SELECT unnest({missing})
                ON CONFLICT DO NOTHING
                """,
                token
            );
        }

        var ranking = await dbContext
            .HeroRankingSnapshots.Where(hero => hero.GenerationId == generationId)
            .ToListAsync(token);
        foreach (HeroRankingSnapshot hero in ranking)
        {
            PlayerHeroProfile profile = profiles.Active[Guid.Parse(hero.HeroId)];
            hero.PlayerName = profile.PlayerName;
            hero.PublicHandle = profile.PublicHandle;
            hero.HeroName = profile.Name;
            hero.HeroClassId = profile.ClassCode;
        }
    }

    public async Task ReloadAsync(WarehouseRebuild rebuild, CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        dbContext.WarehouseRebuilds.Attach(rebuild);
        await dbContext.Entry(rebuild).ReloadAsync(cancellationToken);
    }

    public async Task SaveAsync(WarehouseRebuild rebuild, CancellationToken cancellationToken)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DiscardUnusedGenerationsAsync(CancellationToken cancellationToken)
    {
        // Keep the active and previous generations (reads), and those of every rebuild
        // that can still run or be resumed.
        const string resumable = $"""
            SELECT generation_id FROM {WarehouseRebuildConfiguration.TableName}
            WHERE status <> 'Completed' AND (
                base_generation_id IS NULL OR base_generation_id = (SELECT active_generation_id FROM warehouse_state)
            )
            """;
        const string keptGenerations = $"""
            SELECT active_generation_id FROM warehouse_state WHERE active_generation_id IS NOT NULL
            UNION SELECT previous_generation_id FROM warehouse_state WHERE previous_generation_id IS NOT NULL
            UNION {resumable}
            """;
        const string deduplicationGenerations = $"""
            SELECT history_generation_id FROM warehouse_state WHERE history_generation_id IS NOT NULL
            UNION {resumable}
            """;

        await dbContext.Database.ExecuteSqlRawAsync(
            $"DELETE FROM {PlayerStatisticsConfiguration.TableName} WHERE generation_id NOT IN ({keptGenerations})",
            cancellationToken
        );
        await dbContext.Database.ExecuteSqlRawAsync(
            $"DELETE FROM {PlayerActionStatisticsConfiguration.TableName} WHERE generation_id NOT IN ({keptGenerations})",
            cancellationToken
        );
        await dbContext.Database.ExecuteSqlRawAsync(
            $"DELETE FROM {HeroRankingSnapshotConfiguration.TableName} WHERE generation_id NOT IN ({keptGenerations})",
            cancellationToken
        );
        await dbContext.Database.ExecuteSqlRawAsync(
            $"DELETE FROM warehouse_score_rules WHERE generation_id NOT IN ({keptGenerations})",
            cancellationToken
        );
        var counterDeletes = HeroCounterStorage
            .ByKey.Values.Select(column => column.Table)
            .Distinct(StringComparer.Ordinal)
            .Select(table => $"DELETE FROM {table} WHERE generation_id NOT IN ({keptGenerations})");
        foreach (string command in counterDeletes)
            await dbContext.Database.ExecuteSqlRawAsync(command, cancellationToken);
        // An increment appended to the existing history. Scanning millions of
        // IDs for garbage on every match would defeat the bounded read.
        if (
            await dbContext.WarehouseState.AnyAsync(
                state => state.HistoryGenerationId == state.ActiveGenerationId,
                cancellationToken
            )
        )
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                $"DELETE FROM {WarehouseProcessedMessageConfiguration.TableName} WHERE generation_id NOT IN ({deduplicationGenerations})",
                cancellationToken
            );
            await dbContext.Database.ExecuteSqlRawAsync(
                $"DELETE FROM warehouse_action_facts WHERE generation_id NOT IN ({deduplicationGenerations})",
                cancellationToken
            );
            await dbContext.Database.ExecuteSqlRawAsync(
                $"DELETE FROM warehouse_run_participants WHERE generation_id NOT IN ({deduplicationGenerations})",
                cancellationToken
            );
        }
    }

    public async Task<int> InterruptStaleAsync(
        DateTimeOffset staleBefore,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        List<WarehouseRebuild> stale = await dbContext
            .WarehouseRebuilds.Where(r =>
                r.Status == WarehouseRebuildStatus.Running && r.UpdatedAt < staleBefore
            )
            .ToListAsync(cancellationToken);

        foreach (WarehouseRebuild rebuild in stale)
        {
            rebuild.Interrupt(now);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return stale.Count;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Its worker refreshed the heartbeat meanwhile: it is not stale after all.
            dbContext.ChangeTracker.Clear();
            return 0;
        }
    }
}
