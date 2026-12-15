using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Leaderboard.Infrastructure.Warehouse;

public sealed class WarehouseRebuildScheduler(
    LeaderboardDbContext dbContext,
    IRawEventStore rawEvents
)
{
    public async Task ScheduleIfNeededAsync(
        DateTimeOffset now,
        TimeSpan interval,
        CancellationToken cancellationToken
    )
    {
        RebuildProgress progress = await ReadProgressAsync(cancellationToken);
        if (
            !progress.RequiresHeroStatisticsBackfill
            && !await rawEvents.HasValidEventsAsync(progress.Cutoff, now, cancellationToken)
        )
            return;

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );
        // Coordinate the minute tick across replicas using a transaction-scoped lock.
        bool schedulerLock = await dbContext
            .Database.SqlQuery<bool>(
                $"""SELECT pg_try_advisory_xact_lock(1279348308, 1) AS "Value" """
            )
            .SingleAsync(cancellationToken);
        if (!schedulerLock || progress != await ReadProgressAsync(cancellationToken))
            return;

        DateTimeOffset recentRequest = now - interval;
        if (
            await dbContext.WarehouseRebuilds.AnyAsync(
                rebuild =>
                    rebuild.Status == WarehouseRebuildStatus.Pending
                    || rebuild.Status == WarehouseRebuildStatus.Running
                    || rebuild.RequestedAt > recentRequest,
                cancellationToken
            )
        )
            return;

        dbContext.WarehouseRebuilds.Add(WarehouseRebuild.Request(now));
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: WarehouseRebuildConfiguration.SingleActiveIndexName,
                    }
            )
        {
            // A manual request queued a rebuild first.
        }
    }

    private Task<RebuildProgress> ReadProgressAsync(CancellationToken cancellationToken) =>
        dbContext
            .WarehouseState.Where(state => state.Id == WarehouseState.SingletonId)
            .Select(state => new RebuildProgress(
                state.ConsolidatedUntil ?? DateTimeOffset.UnixEpoch,
                state.ActiveGenerationId != null
                    && !dbContext.WarehouseRebuilds.Any(rebuild =>
                        rebuild.GenerationId == state.ActiveGenerationId
                        && rebuild.HeroStatisticsVersion >= HeroCounterDefinition.CurrentVersion
                    )
            ))
            .SingleAsync(cancellationToken);

    private sealed record RebuildProgress(
        DateTimeOffset Cutoff,
        bool RequiresHeroStatisticsBackfill
    );
}
