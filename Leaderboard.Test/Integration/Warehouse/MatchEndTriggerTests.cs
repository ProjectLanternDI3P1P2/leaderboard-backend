using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Application.Features.WarehouseRebuildUseCase.RunWarehouseRebuild;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.Services;
using Leaderboard.Infrastructure.Messaging;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;

namespace Leaderboard.Test.Integration.Warehouse;

public sealed class MatchEndTriggerTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Boundary = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly TaskCompletionSource workerIdle = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private readonly Mock<IDeliveryAcknowledger> acknowledger = new();
    private WarehouseTestHarness harness = null!;
    private ServiceProvider services = null!;

    private RawEventBatchProcessor Processor =>
        services.GetRequiredService<RawEventBatchProcessor>();

    public async ValueTask InitializeAsync()
    {
        harness = await WarehouseTestHarness.CreateAsync(TestContext.Current.CancellationToken);
        services = BuildServices(harness.RawEventStore, _ => harness.CreateDbContext());
    }

    private ServiceProvider BuildServices(
        IRawEventStore rawEvents,
        Func<IServiceProvider, LeaderboardDbContext> context
    )
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Warehouse:Rebuild:PollingInterval"] = "01:00:00",
                    ["Warehouse:Rebuild:AutomaticInterval"] = "01:00:00",
                    ["Warehouse:Rebuild:BatchSize"] = "1",
                }
            )
            .Build();

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(Options.Create(new RawEventConsumerOptions { MaxAttempts = 1 }))
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == Boundary))
            .AddSingleton(rawEvents)
            .AddSingleton<RawEventBatchWriter>()
            .AddSingleton<RawEventBatchProcessor>()
            .AddScoped(context)
            .AddScoped<WarehouseRebuildRunner>()
            .AddWarehouse(configuration)
            .AddScoped<IWarehouseStore>(provider =>
            {
                // The worker has already checked the empty inbox in this iteration.
                workerIdle.TrySetResult();
                return new PostgresWarehouseStore(
                    provider.GetRequiredService<LeaderboardDbContext>()
                );
            })
            .BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await services.DisposeAsync();
        await harness.DisposeAsync();
    }

    [Fact]
    public async Task AccountDeletionAnonymizesExistingRankingWithoutChangingScore()
    {
        var token = TestContext.Current.CancellationToken;
        await using var db = harness.CreateDbContext();
        string playerId = Guid.NewGuid().ToString("D");
        string heroId = Guid.NewGuid().ToString("D");
        db.HeroRankingSnapshots.Add(
            new HeroRankingSnapshot
            {
                GenerationId = Guid.NewGuid(),
                HeroId = heroId,
                PlayerId = playerId,
                PlayerName = "Personal display name",
                PublicHandle = "personal-handle",
                HeroName = "Personal hero name",
                TotalXp = 4321,
                FirstSeenAt = Boundary,
                LastActivityAt = Boundary,
            }
        );
        await db.SaveChangesAsync(token);
        db.ChangeTracker.Clear();
        var messageId = Guid.NewGuid();
        var envelope = new GameEventEnvelope
        {
            EnvelopeVersion = 1,
            MessageId = messageId.ToString("D"),
            TransactionId = messageId.ToString("D"),
            ProducerSquad = ProducerSquad.Player,
            EventType = "player.account-deleted",
            EventVersion = 1,
            OccurredAt = Timestamp.FromDateTimeOffset(Boundary),
            PlayerAccountDeleted = new PlayerAccountDeleted { PlayerId = playerId },
        };
        var delivery = new RawEventDelivery(
            1,
            envelope.ToByteArray(),
            Boundary,
            "player.events",
            "player.account-deleted.v1",
            messageId.ToString("D"),
            false
        );
        await Processor.ProcessAsync(
            [delivery, delivery with { Tag = 2, Redelivered = true }],
            acknowledger.Object,
            token
        );

        var ranking = await db.HeroRankingSnapshots.SingleAsync(token);
        Assert.Equal(heroId, ranking.HeroId);
        Assert.Equal(playerId, ranking.PlayerId);
        Assert.Equal(4321, ranking.TotalXp);
        Assert.Equal("Anonymous hero", ranking.HeroName);
        Assert.Null(ranking.PlayerName);
        Assert.Null(ranking.PublicHandle);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Account_erasure_is_immediate_and_rebuilt_from_Mongo_alone(bool incremental)
    {
        var token = TestContext.Current.CancellationToken;
        var before = Boundary.AddMinutes(-1);
        RawEvent Award(string player) =>
            RawEventBuilder.XpAwarded(player, Guid.NewGuid().ToString(), 10_000, before);
        await harness.RawEventStore.AppendAsync(
            [Award(RawEventBuilder.Ari), Award(RawEventBuilder.Bo)],
            token
        );

        async Task PublishAsync(WarehouseTestHarness target, WarehouseRebuild rebuild)
        {
            await using var db = target.CreateDbContext();
            db.WarehouseRebuilds.Add(rebuild);
            await db.SaveChangesAsync(token);
            await target.RunAsync(1, token, harness.RawEventStore);
            var result = await target.GetRebuildAsync(rebuild.Id);
            Assert.Equal(WarehouseRebuildStatus.Completed, result.Status);
        }

        async Task AssertAwardsAsync(WarehouseTestHarness target, bool erased)
        {
            await using var db = target.CreateDbContext();
            var queries = new HeroRankingQueries(db);
            foreach (var owner in new[] { RawEventBuilder.Ari, RawEventBuilder.Bo })
            {
                var journal = await queries.GetPlayerAchievementsAsync(Guid.Parse(owner), token);
                var xp = Assert.Single(journal.Items, i => i.AchievementId == "ten_thousand_xp");
                Assert.Equal(!erased || owner == RawEventBuilder.Bo, xp.GrantedAt.HasValue);
                Assert.Equal(erased && owner == RawEventBuilder.Ari, xp.Value is null);
            }
        }

        await PublishAsync(harness, WarehouseRebuild.Request(Boundary));
        await AssertAwardsAsync(harness, erased: false);
        var message = EventFixtures.Load("player-account-deleted.json");
        message.OccurredAt = Timestamp.FromDateTimeOffset(Boundary);
        message.PlayerAccountDeleted.PlayerId = RawEventBuilder.Ari;
        var valid = new RawEventDelivery(1, message.ToByteArray(), Boundary);
        await Processor.ProcessAsync(
            [valid, valid with { Tag = 2, Redelivered = true }],
            acknowledger.Object,
            token
        );
        await AssertAwardsAsync(harness, erased: true);

        // A stale archive flag cannot turn an invalid producer into a Player erasure.
        message.MessageId = Guid.NewGuid().ToString();
        message.PlayerAccountDeleted.PlayerId = RawEventBuilder.Bo;
        message.ProducerSquad = ProducerSquad.Dungeon;
        await harness.RawEventStore.AppendAsync(
            [RawEventBuilder.FromEnvelope(message, Boundary)],
            token
        );

        // Recreate the projection on a fresh PostgreSQL database without its erasure markers.
        await using var restored = await WarehouseTestHarness.CreateAsync(token);
        var after = Boundary.AddMinutes(1);
        var rebuild = WarehouseRebuild.Request(after);
        if (incremental)
        {
            var prior = WarehouseRebuild.Request(Boundary);
            await PublishAsync(restored, prior);
            await AssertAwardsAsync(restored, erased: false);
            rebuild = WarehouseRebuild.Increment(after, after, prior.GenerationId, Boundary, []);
        }
        await PublishAsync(restored, rebuild);
        await AssertAwardsAsync(restored, erased: true);
        await using var replayed = restored.CreateDbContext();
        Assert.Equal(3, await replayed.WarehouseProcessedMessages.CountAsync(token));
        var content = await restored.GetGenerationAsync(rebuild.GenerationId);
        Assert.Equal(2, content.Players.Count);
        Assert.All(content.Players, player => Assert.Equal(1, player.TotalActions));
    }

    [Fact]
    public async Task Idle_worker_wakes_and_includes_both_participants_at_the_exclusive_cutoff()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken
        );
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        await using var database = harness.CreateDbContext();
        var worker = services.GetRequiredService<IHostedService>();
        await worker.StartAsync(token);
        try
        {
            await workerIdle.Task.WaitAsync(token);
            var delivery = MatchEnd(Boundary.AddTicks(1));
            await Processor.ProcessAsync(
                [delivery, delivery with { Tag = 2, Redelivered = true }],
                acknowledger.Object,
                token
            );

            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(30));
            while (
                !await database.WarehouseRebuilds.AnyAsync(
                    rebuild => rebuild.Status == WarehouseRebuildStatus.Completed,
                    token
                )
            )
                await timer.WaitForNextTickAsync(token);
        }
        finally
        {
            await worker.StopAsync(TestContext.Current.CancellationToken);
        }

        var rebuild = await database.WarehouseRebuilds.SingleAsync(token);
        Assert.Equal(Boundary.AddMilliseconds(1), rebuild.ConsolidatedUntil);
        Assert.Equal(1, rebuild.EventsApplied);
        Assert.Equal(1, rebuild.DuplicatesIgnored);
        var heroes = await database.HeroDungeonStatistics.ToListAsync(token);
        Assert.Equal(2, heroes.Count);
        Assert.All(heroes, hero => Assert.Equal(1, hero.GamesCompleted));
        var content = await harness.GetGenerationAsync(rebuild.GenerationId);
        Assert.Equal(2, content.Players.Count);
        Assert.All(content.Players, player => Assert.Equal(1, player.TotalActions));
        acknowledger.Verify(broker => broker.AckAsync(It.IsAny<ulong>(), token), Times.Exactly(2));
    }

    [Fact]
    public async Task Late_write_during_rebuild_survives_restart_and_only_one_replica_queues_the_follow_up()
    {
        var token = TestContext.Current.CancellationToken;
        await using var database = harness.CreateDbContext();
        await using var other = harness.CreateDbContext();
        var store = new PostgresWarehouseStore(database);
        database.WarehouseRebuilds.Add(WarehouseRebuild.Request(Boundary));
        await database.SaveChangesAsync(token);
        var running = await store.StartNextPendingAsync(Boundary, token);
        Assert.NotNull(running);

        // A delivery stamped before the cutoff is flushed after the reader passed it.
        var late = MatchEnd(Boundary.AddMilliseconds(-1));
        await Processor.ProcessAsync([late], acknowledger.Object, token);
        var scheduler = new WarehouseRebuildScheduler(other, harness.RawEventStore);
        await scheduler.ScheduleMatchEndsAsync(Boundary, token);
        Assert.Single(await other.Set<WarehouseMatchEnd>().AsNoTracking().ToListAsync(token));
        Assert.Equal(1, await other.WarehouseRebuilds.CountAsync(token));

        await services.DisposeAsync();
        services = BuildServices(harness.RawEventStore, _ => harness.CreateDbContext());
        running.Complete(Boundary);
        await store.ActivateAsync(running, token);
        var replica = new WarehouseRebuildScheduler(database, harness.RawEventStore);
        await using var periodicContext = harness.CreateDbContext();
        var periodic = new WarehouseRebuildScheduler(periodicContext, harness.RawEventStore);
        await Task.WhenAll(
            periodic.ScheduleIfNeededAsync(Boundary.AddMinutes(2), TimeSpan.FromMinutes(1), token),
            scheduler.ScheduleMatchEndsAsync(Boundary, token),
            replica.ScheduleMatchEndsAsync(Boundary, token)
        );
        await harness.RunAsync(1, token);

        var active = await database.WarehouseState.AsNoTracking().SingleAsync(token);
        Assert.NotEqual(running.GenerationId, active.ActiveGenerationId);
        var applied = await database.WarehouseProcessedMessages.SingleAsync(token);
        Assert.Equal(active.HistoryGenerationId, applied.GenerationId);
        Assert.Equal(Guid.Parse(late.BrokerMessageId!), applied.MessageId);

        await Processor.ProcessAsync(
            [late with { ReceivedAt = Boundary.AddMinutes(3), Redelivered = true }],
            acknowledger.Object,
            token
        );
        await scheduler.ScheduleMatchEndsAsync(Boundary.AddMinutes(4), token);
        await scheduler.ScheduleIfNeededAsync(
            Boundary.AddMinutes(5),
            TimeSpan.FromMinutes(1),
            token
        );
        Assert.False(await other.Set<WarehouseMatchEnd>().AnyAsync(token));
        Assert.Equal(2, await other.WarehouseRebuilds.CountAsync(token));
    }

    [Fact]
    public async Task Invalid_terminal_and_non_terminal_deliveries_are_archived_without_requesting_a_rebuild()
    {
        var token = TestContext.Current.CancellationToken;
        var other = EventFixtures.Load("hero-created.json");
        await Processor.ProcessAsync(
            [
                MatchEnd(Boundary) with
                {
                    RoutingKey = "invalid",
                },
                new RawEventDelivery(2, other.ToByteArray(), Boundary),
            ],
            acknowledger.Object,
            token
        );

        await using var database = harness.CreateDbContext();
        Assert.False(await database.Set<WarehouseMatchEnd>().AnyAsync(token));
        acknowledger.Verify(broker => broker.AckAsync(It.IsAny<ulong>(), token), Times.Exactly(2));
    }

    [Fact]
    public async Task Failure_to_store_the_notification_leaves_the_archived_delivery_unacknowledged()
    {
        var token = TestContext.Current.CancellationToken;
        await using var failed = BuildServices(harness.RawEventStore, _ =>
            throw new InvalidOperationException("PostgreSQL unavailable")
        );

        var processor = failed.GetRequiredService<RawEventBatchProcessor>();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            processor.ProcessAsync([MatchEnd(Boundary)], acknowledger.Object, token)
        );
        Assert.True(
            await harness.RawEventStore.HasValidEventsAsync(Boundary, Boundary.AddSeconds(1), token)
        );
        acknowledger.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Raw_storage_failure_rejects_the_delivery_without_requesting_a_rebuild()
    {
        var token = TestContext.Current.CancellationToken;
        var unavailable = new Mock<IRawEventStore>();
        unavailable
            .Setup(store => store.AppendAsync(It.IsAny<IReadOnlyCollection<RawEvent>>(), token))
            .ThrowsAsync(new IOException("MongoDB unavailable"));
        await using var failed = BuildServices(unavailable.Object, _ => harness.CreateDbContext());
        var processor = failed.GetRequiredService<RawEventBatchProcessor>();
        await processor.ProcessAsync([MatchEnd(Boundary)], acknowledger.Object, token);

        await using var database = harness.CreateDbContext();
        Assert.False(await database.Set<WarehouseMatchEnd>().AnyAsync(token));
        acknowledger.Verify(broker => broker.RejectAsync(1, token), Times.Once);
        acknowledger.VerifyNoOtherCalls();
    }

    private static RawEventDelivery MatchEnd(DateTimeOffset receivedAt)
    {
        var terminal = EventFixtures.Load("run-ended-won.json");
        return new RawEventDelivery(
            1,
            terminal.ToByteArray(),
            receivedAt,
            "dungeon.events",
            "dungeon.dungeon-run-ended.v1",
            terminal.MessageId
        );
    }
}
