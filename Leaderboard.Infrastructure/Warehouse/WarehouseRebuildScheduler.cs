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
    PlayerHeroProfilesClient? heroProfiles = null,
    RankingCatalogue? catalogue = null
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
            && !progress.RequiresEvidencePublication
            && (
                progress.ActiveGenerationId is null
                || progress.RankingRules == (catalogue ?? RankingCatalogue.Default).Rules
            )
            && !(
                progress.ActiveGenerationId != null
                && progress.Cutoff.UtcDateTime.Date < now.UtcDateTime.Date
            )
            && !await dbContext
                .Database.SqlQueryRaw<bool>(
                    "SELECT EXISTS(SELECT FROM combat_acceptances WHERE NOT published) AS \"Value\""
                )
                .SingleAsync(cancellationToken)
            && !await HasNewEventsAsync(progress, now, cancellationToken)
            && !await HasProfileChangesAsync(cancellationToken)
        )
            return;

        await ScheduleAsync(now, new PeriodicCheck(progress, now - interval), cancellationToken);
    }

    private async Task<bool> HasNewEventsAsync(
        RebuildProgress progress,
        DateTimeOffset now,
        CancellationToken token
    )
    {
        if (progress.HistoryGenerationId is null)
            return await rawEvents.HasValidEventsAsync(progress.Cutoff, now, token);

        // Receipts are stamped before the batch is flushed. Overlap the last minute
        // to catch late non-terminal events too, ignoring IDs already published.
        DateTimeOffset from = progress.WindowStart;
        var messages = rawEvents
            .GetByPeriodAsync(from, now, token)
            .Where(item => item.ParseStatus == "Valid" && item.MessageId.HasValue)
            .Select(item => item.MessageId!.Value);
        await foreach (var batch in messages.Chunk(256).WithCancellation(token))
        {
            var ids = batch.Distinct().ToArray();
            int applied = await dbContext.WarehouseProcessedMessages.CountAsync(
                message =>
                    message.GenerationId == progress.HistoryGenerationId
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

        RebuildProgress current = await ReadProgressAsync(cancellationToken);
        if (periodic is not null && periodic.Progress != current)
            return;

        DateTimeOffset[] receipts = periodic is null
            ? await DrainMatchEndsAsync(cancellationToken)
            : [];
        if (periodic is null && receipts.Length == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        // A superseded checkpoint cannot be resumed. Its usual window will be read
        // again from the same base, but its older terminal receipts need explicit ranges.
        var late = await dbContext
            .WarehouseRebuilds.Where(item =>
                item.BaseGenerationId != null
                && item.BaseGenerationId == current.ActiveGenerationId
                && (
                    item.Status == WarehouseRebuildStatus.Interrupted
                    || item.Status == WarehouseRebuildStatus.Failed
                )
            )
            .Select(item => item.LateReceiptMilliseconds)
            .ToListAsync(cancellationToken);
        var recovered = late.SelectMany(stamps => stamps)
            .Select(DateTimeOffset.FromUnixTimeMilliseconds);
        dbContext.WarehouseRebuilds.Add(current.Request(now, [.. receipts, .. recovered]));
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

    // Take only the notifications visible to this statement. The delete and the
    // scheduling checkpoint commit together. Applied IDs survive every increment.
    private Task<DateTimeOffset[]> DrainMatchEndsAsync(CancellationToken token) =>
        dbContext
            .Database.SqlQueryRaw<DateTimeOffset>(
                """
                WITH notifications AS (
                    DELETE FROM warehouse_match_ends RETURNING message_id, received_at
                )
                SELECT DISTINCT n.received_at AS "Value" FROM notifications AS n
                WHERE NOT EXISTS (
                    SELECT 1 FROM warehouse_processed_messages AS m
                    WHERE m.generation_id = (SELECT history_generation_id FROM warehouse_state)
                        AND m.message_id = n.message_id
                )
                """
            )
            .ToArrayAsync(token);

    private async Task<bool> HasProfileChangesAsync(CancellationToken token)
    {
        // Player can rename or remove a hero without a new game event.
        if (heroProfiles?.IsConfigured != true)
            return false;

        var profiles = await WarehouseHeroProfiles.ReadAsync(dbContext, heroProfiles, token);
        if (profiles.Missing.Length > 0)
            return true;

        // Backfill handles on existing publications and remove links when an account
        // becomes private, even if the player has not played another game.
        var published = await (
            from hero in dbContext.HeroRankingSnapshots
            join state in dbContext.WarehouseState
                on hero.GenerationId equals state.ActiveGenerationId
            select new
            {
                hero.HeroId,
                hero.HeroName,
                hero.PublicHandle,
                hero.PlayerName,
            }
        ).ToListAsync(token);
        return published.Any(row =>
            Guid.TryParse(row.HeroId, out var id)
            && profiles.Active.TryGetValue(id, out var profile)
            && (
                profile.Name != row.HeroName
                || profile.PublicHandle != row.PublicHandle
                || profile.PlayerName != row.PlayerName
            )
        );
    }

    private Task<RebuildProgress> ReadProgressAsync(CancellationToken cancellationToken) =>
        dbContext
            .WarehouseState.Where(state => state.Id == WarehouseState.SingletonId)
            .Select(state => new RebuildProgress(
                state.ConsolidatedUntil ?? DateTimeOffset.UnixEpoch,
                state.ActiveGenerationId,
                state.HistoryGenerationId,
                state.RankingRules,
                state.ActiveGenerationId != null
                    && !dbContext.WarehouseRebuilds.Any(rebuild =>
                        rebuild.GenerationId == state.ActiveGenerationId
                        && rebuild.HeroStatisticsVersion >= HeroCounterDefinition.FactVersion
                    ),
                state.ActiveGenerationId != null
                    && !dbContext.WarehouseRebuilds.Any(rebuild =>
                        rebuild.GenerationId == state.ActiveGenerationId
                        && rebuild.HeroStatisticsVersion >= HeroCounterDefinition.EvidenceVersion
                    )
            ))
            .SingleAsync(cancellationToken);

    private sealed record PeriodicCheck(RebuildProgress Progress, DateTimeOffset RecentRequest);

    private sealed record RebuildProgress(
        DateTimeOffset Cutoff,
        Guid? ActiveGenerationId,
        Guid? HistoryGenerationId,
        string? RankingRules,
        bool RequiresHeroStatisticsBackfill,
        bool RequiresEvidencePublication
    )
    {
        // Cover collection batches that straddle the previous publication. A longer
        // periodic interval must not cause proportionally larger historical reads.
        public DateTimeOffset WindowStart =>
            Cutoff > DateTimeOffset.UnixEpoch.AddMinutes(1)
                ? DateTimeOffset.FromUnixTimeMilliseconds(
                    Cutoff.AddMinutes(-1).ToUnixTimeMilliseconds()
                )
                : DateTimeOffset.UnixEpoch;

        public WarehouseRebuild Request(DateTimeOffset now, DateTimeOffset[] receipts)
        {
            // MongoDB stores milliseconds and the upper bound is exclusive.
            var until = receipts.Length == 0 ? now : receipts.Max().AddMilliseconds(1);
            if (until < now)
                until = now;
            if (until < Cutoff)
                until = Cutoff;
            return
                !RequiresHeroStatisticsBackfill
                && ActiveGenerationId is { } source
                && HistoryGenerationId.HasValue
                ? WarehouseRebuild.Increment(now, until, source, WindowStart, receipts)
                : WarehouseRebuild.Request(now, until);
        }
    }
}
