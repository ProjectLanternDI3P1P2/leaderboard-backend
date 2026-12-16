using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Configurations;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Leaderboard.Infrastructure.Warehouse;

public sealed class WarehouseRebuildScheduler(
    LeaderboardDbContext dbContext,
    IRawEventStore rawEvents,
    PlayerHeroProfilesClient? heroProfiles = null
)
{
    /// <returns>True when the worker should service a match end before its periodic checks.</returns>
    public async Task<bool> ScheduleMatchEndsAsync(DateTimeOffset now, CancellationToken token)
    {
        if (!await dbContext.Set<WarehouseMatchEnd>().AnyAsync(token))
            return false;

        await ScheduleAsync(now, null, token);
        return true;
    }

    public async Task ScheduleIfNeededAsync(
        DateTimeOffset now,
        TimeSpan interval,
        CancellationToken cancellationToken
    )
    {
        RebuildProgress progress = await ReadProgressAsync(cancellationToken);
        if (
            !progress.RequiresHeroStatisticsBackfill
            && !await HasNewEventsAsync(progress, now, interval, cancellationToken)
            && !await HasMissingHeroesAsync(cancellationToken)
        )
            return;

        await ScheduleAsync(now, new PeriodicCheck(progress, now - interval), cancellationToken);
    }

    private async Task<bool> HasNewEventsAsync(
        RebuildProgress progress,
        DateTimeOffset now,
        TimeSpan interval,
        CancellationToken token
    )
    {
        if (progress.ActiveGenerationId is null)
            return await rawEvents.HasValidEventsAsync(progress.Cutoff, now, token);

        // Receipts are stamped before the batch is flushed. Overlap the last interval
        // to catch late non-terminal events too, ignoring IDs already published.
        DateTimeOffset from =
            progress.Cutoff - DateTimeOffset.UnixEpoch > interval
                ? progress.Cutoff - interval
                : DateTimeOffset.UnixEpoch;
        var messages = rawEvents
            .GetByPeriodAsync(from, now, token)
            .Where(item => item.ParseStatus == "Valid" && item.MessageId.HasValue)
            .Select(item => item.MessageId!.Value);
        await foreach (var batch in messages.Chunk(256).WithCancellation(token))
        {
            var ids = batch.Distinct().ToArray();
            int applied = await dbContext.WarehouseProcessedMessages.CountAsync(
                message =>
                    message.GenerationId == progress.ActiveGenerationId
                    && ids.Contains(message.MessageId),
                token
            );
            if (applied < ids.Length)
                return true;
        }

        return false;
    }

    private async Task ScheduleAsync(
        DateTimeOffset now,
        PeriodicCheck? periodic,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );
        // Serialize both scheduling paths across replicas. A terminal signal racing
        // a minute check waits for that short transaction, not the next worker poll.
        await dbContext.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(1279348308, 1)",
            cancellationToken
        );
        DateTimeOffset? recentRequest = periodic?.RecentRequest;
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

        if (periodic is not null && periodic.Progress != await ReadProgressAsync(cancellationToken))
            return;

        DateTimeOffset cutoff = now;
        if (periodic is null)
        {
            DateTimeOffset? requiredCutoff = await DrainMatchEndsAsync(cancellationToken);
            if (requiredCutoff is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            cutoff = requiredCutoff.Value > now ? requiredCutoff.Value : now;
        }

        dbContext.WarehouseRebuilds.Add(WarehouseRebuild.Request(now, cutoff));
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

    private async Task<DateTimeOffset?> DrainMatchEndsAsync(CancellationToken token)
    {
        // Delete only the notifications seen by this statement, in the same transaction
        // as the new request. An older receipt can have been written after the previous
        // rebuild read past it, so check the IDs actually applied, not just the cutoff.
        // The exclusive cutoff must cover the last MongoDB millisecond and never
        // move backwards when the consumer and the worker have slightly different clocks.
        var cutoffs = await dbContext
            .Database.SqlQueryRaw<DateTimeOffset?>(
                """
                WITH notifications AS (
                    DELETE FROM warehouse_match_ends RETURNING message_id, received_at
                )
                SELECT GREATEST(
                    MAX(received_at) + INTERVAL '1 millisecond',
                    (SELECT consolidated_until FROM warehouse_state)
                ) AS "Value" FROM notifications AS n
                WHERE NOT EXISTS (
                    SELECT 1 FROM warehouse_state AS s
                    JOIN warehouse_processed_messages AS m ON m.generation_id = s.active_generation_id
                    WHERE m.message_id = n.message_id
                )
                HAVING COUNT(*) > 0
                """
            )
            .ToArrayAsync(token);
        return cutoffs.SingleOrDefault();
    }

    private async Task<bool> HasMissingHeroesAsync(CancellationToken token)
    {
        // Player deletion need not produce a new raw game event.
        if (heroProfiles?.IsConfigured != true)
            return false;

        var profiles = await WarehouseHeroProfiles.ReadAsync(dbContext, heroProfiles, token);
        return profiles.Missing.Length > 0;
    }

    private Task<RebuildProgress> ReadProgressAsync(CancellationToken cancellationToken) =>
        dbContext
            .WarehouseState.Where(state => state.Id == WarehouseState.SingletonId)
            .Select(state => new RebuildProgress(
                state.ConsolidatedUntil ?? DateTimeOffset.UnixEpoch,
                state.ActiveGenerationId,
                state.ActiveGenerationId != null
                    && !dbContext.WarehouseRebuilds.Any(rebuild =>
                        rebuild.GenerationId == state.ActiveGenerationId
                        && rebuild.HeroStatisticsVersion >= HeroCounterDefinition.CurrentVersion
                    )
            ))
            .SingleAsync(cancellationToken);

    private sealed record PeriodicCheck(RebuildProgress Progress, DateTimeOffset RecentRequest);

    private sealed record RebuildProgress(
        DateTimeOffset Cutoff,
        Guid? ActiveGenerationId,
        bool RequiresHeroStatisticsBackfill
    );
}
