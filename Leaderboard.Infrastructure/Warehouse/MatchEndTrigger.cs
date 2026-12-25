using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Leaderboard.Infrastructure.Warehouse;

/// <summary>
/// The PostgreSQL inbox survives restarts and coordinates replicas. The local signal
/// only shortens the worker's wait, so a burst needs at most one outstanding wake-up.
/// </summary>
public sealed class MatchEndTrigger(IServiceScopeFactory scopeFactory) : IDisposable
{
    private readonly SemaphoreSlim wake = new(0, 1);
    private readonly Lock gate = new();

    public async Task NotifyAsync(IEnumerable<RawEvent> events, CancellationToken token)
    {
        var ends = events
            .Select(item => (Receipt: item, Erasure: AccountErasure.Read(item)))
            .Where(signal =>
                signal.Erasure is not null
                || signal.Receipt
                    is {
                        ParseStatus: "Valid",
                        Type: "dungeon.dungeon-run-ended",
                        Version: 1,
                        MessageId: not null
                    }
            )
            .ToArray();
        if (ends.Length == 0)
            return;

        Guid[] ids = ends.Select(item => item.Receipt.MessageId!.Value).ToArray();
        DateTimeOffset[] receipts = ends.Select(item => item.Receipt.ReceivedAt).ToArray();
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(token);
        await AccountErasure.ApplyAsync(
            dbContext,
            ends.Select(item => item.Erasure).OfType<AccountErasure>(),
            token
        );
        await dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO warehouse_match_ends (message_id, received_at)
            SELECT * FROM unnest({ids}, {receipts})
            ON CONFLICT (message_id) DO NOTHING
            """,
            token
        );
        await transaction.CommitAsync(token);

        lock (gate)
        {
            if (wake.CurrentCount == 0)
                wake.Release();
        }
    }

    public Task WaitAsync(TimeSpan timeout, CancellationToken token) =>
        wake.WaitAsync(timeout, token);

    public void Dispose() => wake.Dispose();
}
