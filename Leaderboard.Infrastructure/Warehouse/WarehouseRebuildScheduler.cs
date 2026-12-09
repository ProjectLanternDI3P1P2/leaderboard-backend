using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.Repositories;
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
        DateTimeOffset cutoff = await ReadCutoffAsync(cancellationToken);
        if (!await rawEvents.HasValidEventsAsync(cutoff, now, cancellationToken))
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
        if (!schedulerLock || cutoff != await ReadCutoffAsync(cancellationToken))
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

    private async Task<DateTimeOffset> ReadCutoffAsync(CancellationToken cancellationToken) =>
        await dbContext
            .WarehouseState.Where(state => state.Id == WarehouseState.SingletonId)
            .Select(state => state.ConsolidatedUntil)
            .SingleAsync(cancellationToken)
        ?? DateTimeOffset.UnixEpoch;
}
