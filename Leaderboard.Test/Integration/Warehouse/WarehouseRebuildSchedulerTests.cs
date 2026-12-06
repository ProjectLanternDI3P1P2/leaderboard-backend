using Leaderboard.Domain.Enums;
using Leaderboard.Domain.Repositories;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Leaderboard.Infrastructure.Warehouse;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace Leaderboard.Test.Integration.Warehouse;

public sealed class WarehouseRebuildSchedulerTests
{
    [Fact]
    public async Task Minute_check_queues_one_rebuild_only_when_there_are_new_events()
    {
        await using var database = await TestDatabase.CreateAsync(
            $"leaderboard_scheduler_{Guid.NewGuid():N}"
        );
        var options = new DbContextOptionsBuilder<LeaderboardDbContext>()
            .UseNpgsql(database.ConnectionString)
            .Options;
        await using var first = new LeaderboardDbContext(options);
        await using var second = new LeaderboardDbContext(options);

        var events = new Mock<IRawEventStore>();
        var scheduler = new WarehouseRebuildScheduler(first, events.Object);
        var otherReplica = new WarehouseRebuildScheduler(second, events.Object);
        DateTimeOffset now = DateTimeOffset.UnixEpoch.AddDays(1);
        TimeSpan interval = TimeSpan.FromMinutes(1);
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        await scheduler.ScheduleIfNeededAsync(now, interval, cancellationToken);
        Assert.False(await first.WarehouseRebuilds.AnyAsync(cancellationToken));

        events
            .Setup(store =>
                store.HasValidEventsAsync(DateTimeOffset.UnixEpoch, now, cancellationToken)
            )
            .ReturnsAsync(true);
        await Task.WhenAll(
            scheduler.ScheduleIfNeededAsync(now, interval, cancellationToken),
            otherReplica.ScheduleIfNeededAsync(now, interval, cancellationToken)
        );
        var pending = Assert.Single(
            await first.WarehouseRebuilds.AsNoTracking().ToListAsync(cancellationToken)
        );
        Assert.Equal(WarehouseRebuildStatus.Pending, pending.Status);

        var store = new PostgresWarehouseStore(first);
        var running = await store.StartNextPendingAsync(now, cancellationToken);
        Assert.NotNull(running);
        running.Complete(now);
        await store.ActivateAsync(running, cancellationToken);

        DateTimeOffset next = now + interval;
        await scheduler.ScheduleIfNeededAsync(next, interval, cancellationToken);
        Assert.Equal(1, await first.WarehouseRebuilds.CountAsync(cancellationToken));
        events
            .Setup(raw => raw.HasValidEventsAsync(now, next, cancellationToken))
            .ReturnsAsync(true);
        await scheduler.ScheduleIfNeededAsync(next, interval, cancellationToken);
        Assert.Equal(2, await first.WarehouseRebuilds.CountAsync(cancellationToken));
    }
}
