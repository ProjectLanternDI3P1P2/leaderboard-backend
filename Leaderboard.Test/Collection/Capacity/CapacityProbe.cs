using System.Collections.Concurrent;
using System.Diagnostics;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Repositories;
using Microsoft.AspNetCore.Http;

namespace Leaderboard.Test.Collection;

// The HTTP response to k6 follows the mandatory AMQP publisher confirm. The
// collector itself is unmodified. Keep timings outside its immutable documents.
internal sealed class CapacityProbe(CollectorStack stack, IRawEventStore store, int count)
    : IRawEventStore,
        IDisposable
{
    private sealed record Publication(
        int Index,
        byte[] Body,
        long Tick,
        DateTimeOffset Sent,
        double LatenessMs
    );

    private sealed record Insertion(DateTimeOffset Received, long Tick);

    private readonly GameEventEnvelope[] catalogue = EventFixtures.Catalogue().ToArray();
    private readonly SemaphoreSlim publisher = new(1, 1);
    private readonly HashSet<int> indices = [];
    private readonly ConcurrentDictionary<Guid, Publication> sent = new();
    private readonly ConcurrentDictionary<Guid, Insertion> inserted = new();
    private int confirmed;

    public int Confirmed => Volatile.Read(ref confirmed);
    public int Inserted => inserted.Count;

    public static string Exchange(string prefix, string eventType) =>
        $"{prefix}.{eventType.Split('.')[0]}.events";

    public async Task<IResult> PublishAsync(int index, long scheduledMs, CancellationToken token)
    {
        if (index < 0 || index >= count)
            return Results.BadRequest();

        var message = catalogue[index % catalogue.Length].Clone();
        var id = Guid.NewGuid();
        message.MessageId = id.ToString();
        message.TransactionId = Guid.NewGuid().ToString();
        message.OccurredAt = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow);
        if (GameEventContract.Validate(message).Any())
            return Results.BadRequest();

        byte[] body = message.ToByteArray();
        string exchange = Exchange(stack.Options.QueueName, message.EventType);
        // RabbitMQ channels cannot be shared concurrently between k6 VUs.
        await publisher.WaitAsync(token);
        try
        {
            if (!indices.Add(index))
                return Results.Conflict();

            DateTimeOffset start = DateTimeOffset.UtcNow;
            double late = (
                start - DateTimeOffset.FromUnixTimeMilliseconds(scheduledMs)
            ).TotalMilliseconds;
            sent[id] = new(index, body, Stopwatch.GetTimestamp(), start, late);
            await stack.PublishAsync(message, body, exchange, token: token);
            Interlocked.Increment(ref confirmed);
            return Results.NoContent();
        }
        finally
        {
            publisher.Release();
        }
    }

    public async Task AppendAsync(
        IReadOnlyCollection<RawEvent> events,
        CancellationToken cancellationToken
    )
    {
        await store.AppendAsync(events, cancellationToken);
        // MongoRawEventStore waits for majority + journal. Record this one instant
        // for the whole batch, before the consumer starts sending individual ACKs.
        long tick = Stopwatch.GetTimestamp();
        foreach (RawEvent item in events)
            inserted[item.Id] = new(item.ReceivedAt, tick);
    }

    public async Task<CapacityEvidence> ReconcileAsync(CancellationToken token)
    {
        HashSet<Guid> seen = [];
        List<CapacitySample> samples = [];
        int stored = 0,
            unexpected = 0,
            duplicates = 0,
            mismatches = 0;
        await foreach (
            RawEvent item in store.GetByPeriodAsync(
                DateTimeOffset.MinValue,
                DateTimeOffset.MaxValue,
                token
            )
        )
        {
            stored++;
            if (item.MessageId is not Guid id || !sent.TryGetValue(id, out var publication))
            {
                unexpected++;
                continue;
            }
            if (!seen.Add(id))
            {
                duplicates++;
                continue;
            }
            if (
                item.ParseStatus != "Valid"
                || item.BrokerMessageId != id.ToString()
                || !item.Payload.AsSpan().SequenceEqual(publication.Body)
                || !inserted.TryGetValue(item.Id, out var insertion)
            )
            {
                mismatches++;
                continue;
            }
            samples.Add(
                new(
                    publication.Index,
                    (insertion.Received - publication.Sent).TotalMilliseconds,
                    Stopwatch.GetElapsedTime(publication.Tick, insertion.Tick).TotalMilliseconds,
                    publication.LatenessMs
                )
            );
        }
        return new(
            sent.Count,
            Confirmed,
            stored,
            Inserted,
            seen.Count,
            count - seen.Count,
            unexpected,
            duplicates,
            mismatches,
            CapacityMetrics.Calculate(samples)
        );
    }

    public void Dispose() => publisher.Dispose();

    public Task<bool> HasValidEventsAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken
    ) => store.HasValidEventsAsync(from, to, cancellationToken);

    public IAsyncEnumerable<RawEvent> GetByPeriodAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken
    ) => store.GetByPeriodAsync(from, to, cancellationToken);
}

internal sealed record CapacityEvidence(
    int Published,
    int Confirmed,
    int Stored,
    int ConfirmedInserts,
    int UniqueMessageIds,
    int Missing,
    int Unexpected,
    int Duplicates,
    int Mismatches,
    CapacityMetrics Delay
)
{
    public bool Matches(int expected) =>
        Published == expected
        && Confirmed == expected
        && Stored == expected
        && ConfirmedInserts == expected
        && UniqueMessageIds == expected
        && Missing == 0
        && Unexpected == 0
        && Duplicates == 0
        && Mismatches == 0;
}
