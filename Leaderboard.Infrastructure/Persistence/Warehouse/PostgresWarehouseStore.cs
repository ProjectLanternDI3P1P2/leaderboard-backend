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
        IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );
        return new PostgresWarehouseBatch(dbContext, transaction, rebuild.GenerationId);
    }

    public async Task ActivateAsync(WarehouseRebuild rebuild, CancellationToken cancellationToken)
    {
        if (heroProfiles?.IsConfigured == true)
            await RefreshHeroProfilesAsync(rebuild.GenerationId, heroProfiles, cancellationToken);

        await using IDbContextTransaction transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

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

    private async Task RefreshHeroProfilesAsync(
        Guid generationId,
        PlayerHeroProfilesClient client,
        CancellationToken cancellationToken
    )
    {
        List<HeroRankingSnapshot> ranking = await dbContext
            .HeroRankingSnapshots.Where(hero =>
                hero.GenerationId == generationId && hero.TotalXp > 0
            )
            .ToListAsync(cancellationToken);
        Dictionary<Guid, PlayerHeroProfile> profiles = await client.ReadAsync(
            ranking.Select(hero => Guid.Parse(hero.HeroId)),
            cancellationToken
        );

        foreach (HeroRankingSnapshot hero in ranking)
        {
            if (profiles.TryGetValue(Guid.Parse(hero.HeroId), out PlayerHeroProfile? profile))
            {
                hero.HeroName = profile.Name;
                hero.HeroClassId = profile.ClassCode;
            }
            else
            {
                // Player excludes deleted and unknown heroes from its profile response.
                dbContext.HeroRankingSnapshots.Remove(hero);
            }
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
        const string resumableGenerations = $"""
            SELECT generation_id FROM {WarehouseRebuildConfiguration.TableName} WHERE status <> 'Completed'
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
        // The deduplication set is only needed while a rebuild can still be resumed.
        await dbContext.Database.ExecuteSqlRawAsync(
            $"DELETE FROM {WarehouseProcessedMessageConfiguration.TableName} WHERE generation_id NOT IN ({resumableGenerations})",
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
