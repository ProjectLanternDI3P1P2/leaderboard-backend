using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.Repositories;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Leaderboard.Infrastructure.Persistence.Warehouse;

public sealed class PostgresWarehouseStore(
    LeaderboardDbContext dbContext,
    PlayerHeroProfilesClient? heroProfiles = null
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

            return new PostgresWarehouseBatch(dbContext, transaction, rebuild.GenerationId);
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

        await ConsolidateMatchesAsync(rebuild.GenerationId, cancellationToken);

        if (profiles is not null)
            await ApplyProfilesAsync(rebuild.GenerationId, profiles, cancellationToken);

        WarehouseState state = await dbContext.WarehouseState.SingleAsync(
            s => s.Id == WarehouseState.SingletonId,
            cancellationToken
        );
        state.PreviousGenerationId = state.ActiveGenerationId;
        state.ActiveGenerationId = rebuild.GenerationId;
        state.ActivatedAt = rebuild.CompletedAt;
        state.ConsolidatedUntil = rebuild.ConsolidatedUntil;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // A win lists only survivors. Count each terminal message once for every participant,
    // including eliminated heroes from the start and terminal actors with a missing start.
    private Task<int> ConsolidateMatchesAsync(Guid generationId, CancellationToken token) =>
        dbContext.Database.ExecuteSqlAsync(
            $"""
            WITH results AS (
                SELECT message_id, dungeon_id, game_session_id, hero_id, won
                FROM warehouse_run_participants
                WHERE generation_id = {generationId} AND won IS NOT NULL
            ), matches AS (
                SELECT DISTINCT message_id, dungeon_id, game_session_id FROM results
            ), participants AS (
                SELECT m.message_id, r.hero_id, false AS won
                FROM matches m
                JOIN warehouse_run_participants r USING (dungeon_id, game_session_id)
                WHERE r.generation_id = {generationId} AND r.won IS NULL
                UNION ALL
                SELECT message_id, hero_id, won FROM results
            ), per_match AS (
                SELECT message_id, hero_id, bool_or(won) AS won
                FROM participants GROUP BY message_id, hero_id
            )
            INSERT INTO warehouse_hero_dungeon_statistics
                (generation_id, hero_id, games_completed, dungeons_completed)
            SELECT {generationId}, hero_id, count(*), count(*) FILTER (WHERE won)
            FROM per_match GROUP BY hero_id
            ON CONFLICT (generation_id, hero_id) DO UPDATE SET
                games_completed = excluded.games_completed,
                dungeons_completed = excluded.dungeons_completed;

            DELETE FROM warehouse_run_participants WHERE generation_id = {generationId};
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
        const string keptGenerations = $"""
            SELECT active_generation_id FROM warehouse_state WHERE active_generation_id IS NOT NULL
            UNION SELECT previous_generation_id FROM warehouse_state WHERE previous_generation_id IS NOT NULL
            UNION SELECT generation_id FROM {WarehouseRebuildConfiguration.TableName} WHERE status <> 'Completed'
            """;
        const string deduplicationGenerations = $"""
            SELECT active_generation_id FROM warehouse_state WHERE active_generation_id IS NOT NULL
            UNION SELECT generation_id FROM {WarehouseRebuildConfiguration.TableName} WHERE status <> 'Completed'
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
        var counterDeletes = HeroCounterStorage
            .ByKey.Values.Select(column => column.Table)
            .Distinct(StringComparer.Ordinal)
            .Select(table => $"DELETE FROM {table} WHERE generation_id NOT IN ({keptGenerations})");
        foreach (string command in counterDeletes)
            await dbContext.Database.ExecuteSqlRawAsync(command, cancellationToken);
        // Keep the active set too, to recognize redeliveries and late writes after publication.
        await dbContext.Database.ExecuteSqlRawAsync(
            $"DELETE FROM {WarehouseProcessedMessageConfiguration.TableName} WHERE generation_id NOT IN ({deduplicationGenerations})",
            cancellationToken
        );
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
