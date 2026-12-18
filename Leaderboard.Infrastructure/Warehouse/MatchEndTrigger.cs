using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence;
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
            .Where(item =>
                item
                    is {
                        ParseStatus: "Valid",
                        Type: "dungeon.dungeon-run-ended" or "player.account-deleted",
                        Version: 1,
                        MessageId: not null
                    }
            )
            .ToArray();
        if (ends.Length == 0)
            return;

        Guid[] ids = ends.Select(item => item.MessageId!.Value).ToArray();
        DateTimeOffset[] receipts = ends.Select(item => item.ReceivedAt).ToArray();
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(token);
        string[] deletedPlayers = ends.Where(item => item.Type == "player.account-deleted")
            .Select(item =>
                GameEventEnvelope.Parser.ParseFrom(item.Payload).PlayerAccountDeleted.PlayerId
            )
            .Distinct()
            .ToArray();
        if (deletedPlayers.Length > 0)
        {
            await dbContext
                .HeroRankingSnapshots.Where(hero =>
                    hero.PlayerId != null && deletedPlayers.Contains(hero.PlayerId)
                )
                .ExecuteUpdateAsync(
                    update =>
                        update
                            .SetProperty(hero => hero.HeroName, "Anonymous hero")
                            .SetProperty(hero => hero.PlayerName, (string?)null)
                            .SetProperty(hero => hero.PublicHandle, (string?)null),
                    token
                );
            await dbContext
                .HeroRankings.Where(hero =>
                    hero.PlayerId != null && deletedPlayers.Contains(hero.PlayerId)
                )
                .ExecuteUpdateAsync(
                    update =>
                        update
                            .SetProperty(hero => hero.HeroName, "Anonymous hero")
                            .SetProperty(hero => hero.PlayerName, (string?)null),
                    token
                );
        }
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
