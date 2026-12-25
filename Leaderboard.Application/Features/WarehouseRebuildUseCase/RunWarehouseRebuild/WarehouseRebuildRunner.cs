using System.Runtime.CompilerServices;
using Leaderboard.Application.Ports;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.Services;
using Leaderboard.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Leaderboard.Application.Features.WarehouseRebuildUseCase.RunWarehouseRebuild;

/// <summary>
/// Recalculates a warehouse generation from the raw event store. Events are read in
/// receipt order up to the rebuild's fixed bound, deduplicated on their message ID and
/// written batch by batch, each batch committed with its checkpoint. A resumed rebuild
/// restarts after its last checkpoint and ends with the same warehouse as an
/// uninterrupted one.
/// </summary>
public sealed class WarehouseRebuildRunner(
    IWarehouseStore store,
    IRawEventStore rawEventStore,
    IPlayerActionDecoder decoder,
    IHeroRankingEventDecoder heroDecoder,
    IClock clock,
    IOptions<WarehouseRebuildOptions> options,
    ILogger<WarehouseRebuildRunner> logger
)
{
    /// <returns><c>false</c> when no rebuild was pending.</returns>
    public async Task<bool> RunNextAsync(CancellationToken cancellationToken)
    {
        WarehouseRebuild? rebuild = await store.StartNextPendingAsync(
            clock.UtcNow,
            cancellationToken
        );
        if (rebuild is null)
        {
            return false;
        }

        using IDisposable? scope = logger.BeginScope(
            new Dictionary<string, object> { ["RebuildId"] = rebuild.Id }
        );
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Warehouse rebuild {RebuildId} started (attempt {AttemptCount}), events received before {ConsolidatedUntil}",
                rebuild.Id,
                rebuild.AttemptCount,
                rebuild.ConsolidatedUntil
            );
        }

        try
        {
            await RebuildAsync(rebuild, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await store.ReloadAsync(rebuild, CancellationToken.None);
            rebuild.Interrupt(clock.UtcNow);
            await store.SaveAsync(rebuild, CancellationToken.None);
            logger.LogWarning(
                "Warehouse rebuild {RebuildId} interrupted after {EventsProcessed} events; it can be resumed",
                rebuild.Id,
                rebuild.EventsProcessed
            );
            throw;
        }
        catch (Exception exception)
        {
            await store.ReloadAsync(rebuild, CancellationToken.None);
            rebuild.Fail(exception.Message, clock.UtcNow);
            await store.SaveAsync(rebuild, CancellationToken.None);
            logger.LogError(
                exception,
                "Warehouse rebuild {RebuildId} failed after {EventsProcessed} events; it can be resumed",
                rebuild.Id,
                rebuild.EventsProcessed
            );
        }

        return true;
    }

    private async Task RebuildAsync(WarehouseRebuild rebuild, CancellationToken cancellationToken)
    {
        int batchSize = options.Value.BatchSize;

        // Restart at the receipt date of the checkpoint, skipping the events already read
        // at that exact date: several events can share it.
        DateTimeOffset from = rebuild.LatestEventReceivedAt ?? DateTimeOffset.UnixEpoch;
        var cursor = new Cursor(from, [.. rebuild.CursorEventIds]);
        HashSet<Guid> alreadyRead = [.. rebuild.CursorEventIds];

        List<RawEvent> batch = new(batchSize);
        await foreach (RawEvent rawEvent in ReadReceiptsAsync(rebuild, from, cancellationToken))
        {
            if (rawEvent.ReceivedAt == from && alreadyRead.Contains(rawEvent.Id))
            {
                continue;
            }

            batch.Add(rawEvent);
            if (batch.Count == batchSize)
            {
                await ApplyBatchAsync(rebuild, batch, cursor, cancellationToken);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await ApplyBatchAsync(rebuild, batch, cursor, cancellationToken);
        }

        rebuild.Complete(clock.UtcNow);
        await store.ActivateAsync(rebuild, cancellationToken);
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Warehouse rebuild {RebuildId} completed: {EventsProcessed} events processed, {EventsApplied} applied, latest received at {LatestEventReceivedAt}, duplicates {DuplicatesIgnored}, ignored {EventsIgnored}, completed at {CompletedAt}, publication lag {LagSeconds}s",
                rebuild.Id,
                rebuild.EventsProcessed,
                rebuild.EventsApplied,
                rebuild.LatestEventReceivedAt,
                rebuild.DuplicatesIgnored,
                rebuild.EventsIgnored,
                rebuild.CompletedAt,
                Math.Max(0, (rebuild.CompletedAt!.Value - rebuild.ConsolidatedUntil).TotalSeconds)
            );
        }

        try
        {
            await store.DiscardUnusedGenerationsAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The new generation is already active; leftovers are removed by the next rebuild.
            logger.LogWarning(exception, "Could not discard unused warehouse generations");
        }
    }

    // Process disjoint ranges in receipt order so the same checkpoint works for both
    // normal batches and notifications written after an older window was published.
    private async IAsyncEnumerable<RawEvent> ReadReceiptsAsync(
        WarehouseRebuild rebuild,
        DateTimeOffset checkpoint,
        [EnumeratorCancellation] CancellationToken token
    )
    {
        foreach (long milliseconds in rebuild.LateReceiptMilliseconds)
        {
            var stamp = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
            if (stamp < checkpoint)
                continue;
            await foreach (
                var item in rawEventStore.GetByPeriodAsync(stamp, stamp.AddMilliseconds(1), token)
            )
                yield return item;
        }

        var from = rebuild.IncrementalFrom is { } start && start > checkpoint ? start : checkpoint;
        await foreach (
            var item in rawEventStore.GetByPeriodAsync(from, rebuild.ConsolidatedUntil, token)
        )
            yield return item;
    }

    private async Task ApplyBatchAsync(
        WarehouseRebuild rebuild,
        List<RawEvent> batch,
        Cursor cursor,
        CancellationToken cancellationToken
    )
    {
        List<IReadOnlyList<PlayerAction>> decodedEvents = [];
        Dictionary<Guid, IReadOnlyList<HeroRankingChange>> heroChanges = [];
        foreach (RawEvent rawEvent in batch)
        {
            cursor.Advance(rawEvent);
            var actions = decoder.Decode(rawEvent);
            if (actions.Count > 0)
            {
                decodedEvents.Add(actions);
                heroChanges.TryAdd(actions[0].MessageId, heroDecoder.Decode(rawEvent));
            }
        }
        // Deduplicate complete events so a group event keeps every player's contribution.
        var distinctEvents = decodedEvents.DistinctBy(actions => actions[0].MessageId).ToList();

        await using IWarehouseBatch transaction = await store.BeginBatchAsync(
            rebuild,
            cancellationToken
        );
        await transaction.ApplyAccountDeletionsAsync(batch, cancellationToken);
        IReadOnlySet<Guid> newMessageIds = await transaction.RegisterMessagesAsync(
            [.. distinctEvents.Select(actions => actions[0].MessageId)],
            cancellationToken
        );
        var newEvents = distinctEvents
            .Where(actions => newMessageIds.Contains(actions[0].MessageId))
            .ToList();

        await transaction.ApplyAsync(
            PlayerActionAggregator.Aggregate(
                newEvents.SelectMany(actions => actions),
                rebuild.EffectiveHeroStatisticsVersion
            ),
            cancellationToken
        );
        List<HeroRankingDelta> heroes = newEvents
            .SelectMany(actions => heroChanges[actions[0].MessageId])
            .GroupBy(change => change.HeroId, StringComparer.Ordinal)
            .Select(group => new HeroRankingDelta(
                group.Key,
                group.First().PlayerId,
                group
                    .Select(change => change.HeroClassId)
                    .LastOrDefault(value => value is not null),
                group.Max(change => change.TotalXpAfter),
                group.Max(change => change.Level),
                group.Min(change => change.OccurredAt),
                group.Max(change => change.OccurredAt)
            ))
            .ToList();
        await transaction.ApplyHeroRankingsAsync(heroes, cancellationToken);
        rebuild.RecordBatch(
            new WarehouseBatchProgress(
                EventsProcessed: batch.Count,
                EventsApplied: newEvents.Count,
                DuplicatesIgnored: decodedEvents.Count - newEvents.Count,
                EventsIgnored: batch.Count - decodedEvents.Count,
                cursor.ReceivedAt,
                [.. cursor.EventIds]
            ),
            clock.UtcNow
        );
        await transaction.CommitAsync(cancellationToken);
    }

    private sealed class Cursor(DateTimeOffset receivedAt, HashSet<Guid> eventIds)
    {
        public DateTimeOffset ReceivedAt { get; private set; } = receivedAt;
        public HashSet<Guid> EventIds { get; private set; } = eventIds;

        public void Advance(RawEvent rawEvent)
        {
            if (rawEvent.ReceivedAt != ReceivedAt)
            {
                ReceivedAt = rawEvent.ReceivedAt;
                EventIds = [];
            }

            EventIds.Add(rawEvent.Id);
        }
    }
}
