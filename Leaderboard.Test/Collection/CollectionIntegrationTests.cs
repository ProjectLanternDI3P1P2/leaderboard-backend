using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Google.Protobuf;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.Services;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Messaging;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Services;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using Moq.Protected;
using RabbitMQ.Client;

namespace Leaderboard.Test.Collection;

public sealed class CollectionIntegrationTests
{
    [Fact]
    public async Task Catalogue_RabbitMqToMongoToPostgres_PreservesBytesAndProjectsEveryParticipantOnce()
    {
        await using var warehouse = await WarehouseTestHarness.CreateAsync(
            TestContext.Current.CancellationToken
        );
        await using var stack = await CollectorStack.CreateAsync(warehouse.RawEventStore);
        using var host = stack.BuildHost(warehouse.RawEventStore);
        await host.StartAsync(TestContext.Current.CancellationToken);
        await stack.WaitForConsumerAsync();
        var messages = EventFixtures.Catalogue().ToArray();
        List<byte[]> bodies = [];
        foreach (var message in messages)
        {
            // These legal extra wire bytes must not disappear through reserialization.
            byte[] body = [.. message.ToByteArray(), 8, 1, 160, 6, 42];
            bodies.Add(body);
            await stack.PublishAsync(message, body);
        }
        await stack.PublishAsync(messages[0], bodies[0]);
        await stack.PublishAsync(messages[0], [255]);
        var invalid = EventFixtures.Load("hero-created.json");
        invalid.HeroCreated.Actor.PlayerId = "";
        await stack.PublishAsync(invalid, invalid.ToByteArray());
        var unknown = EventFixtures.Load("hero-created.json");
        unknown.EnvelopeVersion = 99;
        await stack.PublishAsync(unknown, unknown.ToByteArray());
        var receipts = await stack.WaitForReceiptsAsync(20);
        receipts.Should().HaveCount(20);
        receipts.Count(r => r.ParseStatus == "Valid").Should().Be(17);
        receipts.Count(r => r.ParseStatus == "Unreadable").Should().Be(1);
        receipts.Count(r => r.ParseStatus == "InvalidOrUnknown").Should().Be(2);
        foreach (var body in bodies)
            receipts.Should().Contain(r => r.Payload.SequenceEqual(body));
        receipts
            .Where(r => r.ParseStatus == "Valid")
            .Should()
            .OnlyContain(r =>
                r.TransactionId != null
                && r.MessageId != null
                && r.Producer != null
                && r.ReceivedAt > DateTimeOffset.UtcNow.AddMinutes(-1)
            );
        receipts.Select(r => r.Id).Should().OnlyHaveUniqueItems();

        var started = await warehouse.StartAsync(TestContext.Current.CancellationToken);
        await warehouse.RunAsync(3, TestContext.Current.CancellationToken);
        var report = await warehouse.GetRebuildAsync(started.Id);
        report.Status.Should().Be(WarehouseRebuildStatus.Completed);
        report.EventsProcessed.Should().Be(20);
        report.EventsApplied.Should().Be(16);
        report.DuplicatesIgnored.Should().Be(1);
        report.EventsIgnored.Should().Be(3);
        var rows = await warehouse.GetGenerationAsync(report.GenerationId);
        rows.Players.Should().HaveCount(2);
        rows.Players.Single(p => p.PlayerId == "00000000-0000-4000-8000-000000000001")
            .TotalActions.Should()
            .Be(15);
        rows.Players.Single(p => p.PlayerId == "00000000-0000-4000-8000-000000000004")
            .TotalActions.Should()
            .Be(7);
        rows.Actions.Single(a => a.ActionType == "rewards.gold-earned")
            .ValueTotal.Should()
            .Be(messages.Single(m => m.GoldEarned != null).GoldEarned.Amount);
        rows.Actions.Single(a => a.ActionType == "progression.xp-awarded")
            .ValueTotal.Should()
            .Be(messages.Single(m => m.XpAwarded != null).XpAwarded.Amount);
        rows.Actions.Select(a => a.ActionType).Distinct().Should().HaveCount(16);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DungeonVictories_PublishPersistedXpAndRankOnlyHeroesWithAPlayerProfile()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using var warehouse = await WarehouseTestHarness.CreateAsync(cancellationToken);
        await using var stack = await CollectorStack.CreateAsync(warehouse.RawEventStore);
        using var host = stack.BuildHost(
            warehouse.RawEventStore,
            new Dictionary<string, string?> { ["RabbitMq:PublishXpAwards"] = "true" },
            warehouse.CreateDbContext
        );
        await host.StartAsync(cancellationToken);
        await stack.WaitForConsumerAsync();

        GameEventEnvelope victory = EventFixtures.Load("run-ended-won.json");
        GameEventEnvelope replay = victory.Clone();
        replay.MessageId = Guid.NewGuid().ToString();
        GameEventEnvelope nextVictory = replay.Clone();
        nextVictory.MessageId = Guid.NewGuid().ToString();
        nextVictory.DungeonRunEnded.DungeonId = Guid.NewGuid().ToString();
        GameEventEnvelope defeat = EventFixtures.Load("run-ended-lost.json");
        defeat.DungeonRunEnded.DungeonId = Guid.NewGuid().ToString();
        foreach (GameEventEnvelope fact in new[] { victory, victory, replay, nextVictory, defeat })
            await stack.PublishAsync(fact, fact.ToByteArray());

        await stack.WaitForReceiptsAsync(5);
        var firstRebuild = await warehouse.StartAsync(cancellationToken);
        await warehouse.RunAsync(2, cancellationToken);
        (await warehouse.GetRebuildAsync(firstRebuild.Id))
            .Status.Should()
            .Be(WarehouseRebuildStatus.Completed);

        var receipts = await stack.WaitForReceiptsAsync(9);
        var awards = receipts.Where(receipt => receipt.Type == "progression.xp-awarded").ToList();
        awards.Should().HaveCount(4).And.OnlyContain(receipt => receipt.ParseStatus == "Valid");
        Guid heroId = Guid.Parse(victory.DungeonRunEnded.Participants[0].HeroId);
        using var player = new HttpClient(ProfileHandler(heroId))
        {
            BaseAddress = new Uri("http://player"),
        };
        var secondRebuild = await warehouse.StartAsync(cancellationToken);
        await warehouse.RunAsync(
            1,
            cancellationToken,
            heroProfiles: new PlayerHeroProfilesClient(player)
        );
        (await warehouse.GetRebuildAsync(secondRebuild.Id))
            .Status.Should()
            .Be(WarehouseRebuildStatus.Completed);

        await using LeaderboardDbContext database = warehouse.CreateDbContext();
        List<HeroXpAward> credits = await database
            .HeroXpAwards.AsNoTracking()
            .ToListAsync(cancellationToken);
        credits.Should().HaveCount(4);
        credits
            .Where(award => award.HeroId == heroId)
            .Select(award => award.TotalXpAfter)
            .Should()
            .BeEquivalentTo([100L, 200L]);
        awards
            .Select(receipt => receipt.MessageId)
            .Should()
            .BeEquivalentTo(credits.Select(credit => (Guid?)credit.Id));

        var ranking = new HeroRankingQueries(database);
        var results = await ranking.GetPublicAsync(
            "warrior",
            "all-time",
            "Aldric",
            "total-xp",
            1,
            50,
            cancellationToken
        );
        var ranked = results.Entries.Should().ContainSingle().Which;
        ranked.HeroId.Should().Be(heroId.ToString());
        ranked.HeroName.Should().Be("Aldric");
        ranked.HeroClass.Should().Be("warrior");
        ranked.TotalXp.Should().Be(200);
        (await ranking.GetPublicAsync(null, "all-time", null, "total-xp", 1, 50, cancellationToken))
            .Entries.Should()
            .ContainSingle();
        await host.StopAsync(cancellationToken);
    }

    private static HttpMessageHandler ProfileHandler(Guid heroId)
    {
        var handler = new Mock<HttpMessageHandler>();
        handler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(request =>
                    request.Method == HttpMethod.Post
                    && request.RequestUri!.AbsolutePath == "/internal/hero-ranking-profiles"
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(() =>
                new HttpResponseMessage
                {
                    Content = JsonContent.Create(
                        new[] { new PlayerHeroProfile(heroId, "Aldric", "warrior") }
                    ),
                }
            );
        return handler.Object;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StopBeforeAck_RedeliversAndPreservesAnyAlreadyInsertedCopy(bool insertFirst)
    {
        await using var warehouse = await WarehouseTestHarness.CreateAsync(
            TestContext.Current.CancellationToken
        );
        await using var stack = await CollectorStack.CreateAsync(warehouse.RawEventStore);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = new Mock<IRawEventStore>();
        blocked
            .Setup(s =>
                s.AppendAsync(
                    It.IsAny<IReadOnlyCollection<RawEvent>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                async (IReadOnlyCollection<RawEvent> events, CancellationToken ct) =>
                {
                    if (insertFirst)
                        await warehouse.RawEventStore.AppendAsync(events, ct);
                    entered.TrySetResult();
                    await Task.Delay(Timeout.Infinite, ct);
                }
            );
        var message = EventFixtures.Load("hero-created.json");
        using (var host = stack.BuildHost(blocked.Object))
        {
            await host.StartAsync(TestContext.Current.CancellationToken);
            await stack.WaitForConsumerAsync();
            await stack.PublishAsync(message, message.ToByteArray());
            await entered.Task.WaitAsync(
                TimeSpan.FromSeconds(15),
                TestContext.Current.CancellationToken
            );
            await host.StopAsync(TestContext.Current.CancellationToken);
        }
        using var restarted = stack.BuildHost(warehouse.RawEventStore);
        await restarted.StartAsync(TestContext.Current.CancellationToken);
        var receipts = await stack.WaitForReceiptsAsync(insertFirst ? 2 : 1);
        receipts.Should().OnlyContain(r => r.Payload.SequenceEqual(message.ToByteArray()));
        receipts.Should().Contain(r => r.Redelivered);
        var started = await warehouse.StartAsync(TestContext.Current.CancellationToken);
        await warehouse.RunAsync(1, TestContext.Current.CancellationToken);
        var report = await warehouse.GetRebuildAsync(started.Id);
        report.EventsApplied.Should().Be(1);
        report.DuplicatesIgnored.Should().Be(insertFirst ? 1 : 0);
        await restarted.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StoreFailure_ExhaustsBatchRetriesThenRetainsOriginalBodyInQuarantine()
    {
        await using var warehouse = await WarehouseTestHarness.CreateAsync(
            TestContext.Current.CancellationToken
        );
        await using var stack = await CollectorStack.CreateAsync(warehouse.RawEventStore);
        var failed = new Mock<IRawEventStore>();
        failed
            .Setup(s =>
                s.AppendAsync(
                    It.IsAny<IReadOnlyCollection<RawEvent>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new IOException("Unavailable"));
        using var host = stack.BuildHost(failed.Object);
        await host.StartAsync(TestContext.Current.CancellationToken);
        await stack.WaitForConsumerAsync();
        var message = EventFixtures.Load("hero-created.json");
        await stack.PublishAsync(message, message.ToByteArray());
        BasicGetResult? quarantined = null;
        await CollectorStack.WaitAsync(async () =>
        {
            quarantined = await stack.Channel.BasicGetAsync(
                stack.Options.DeadLetterQueueName,
                true,
                TestContext.Current.CancellationToken
            );
            return quarantined is not null;
        });
        quarantined!.Body.ToArray().Should().Equal(message.ToByteArray());
        failed.Verify(
            s =>
                s.AppendAsync(
                    It.IsAny<IReadOnlyCollection<RawEvent>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Exactly(2)
        );
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StandaloneRouting_ConsumesOnlyFromTheConfiguredSource()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using var warehouse = await WarehouseTestHarness.CreateAsync(cancellationToken);
        await using var stack = await CollectorStack.CreateAsync(warehouse.RawEventStore);
        string brokerExchange = $"{stack.Options.QueueName}.aggregate";
        string directExchange = $"{stack.Options.QueueName}.direct";
        try
        {
            await stack.Channel.ExchangeDeclareAsync(
                brokerExchange,
                ExchangeType.Topic,
                durable: true,
                cancellationToken: cancellationToken
            );
            using var host = stack.BuildHost(
                warehouse.RawEventStore,
                new Dictionary<string, string?>
                {
                    ["RabbitMq:ExchangeName"] = brokerExchange,
                    ["RawEventConsumer:SourceExchanges:0"] = directExchange,
                }
            );
            host.Services.GetRequiredService<IOptions<RawEventConsumerOptions>>()
                .Value.SourceExchanges.Should()
                .Equal(directExchange);
            await host.StartAsync(cancellationToken);
            await stack.WaitForConsumerAsync();

            var message = EventFixtures.Load("hero-created.json");
            var ignored = message.Clone();
            ignored.MessageId = Guid.NewGuid().ToString();
            await stack.PublishAsync(
                ignored,
                ignored.ToByteArray(),
                brokerExchange,
                mandatory: false
            );
            await stack.PublishAsync(message, message.ToByteArray(), directExchange);

            var receipts = await stack.WaitForReceiptsAsync(1);
            receipts.Should().ContainSingle().Which.Exchange.Should().Be(directExchange);
            receipts[0].Payload.Should().Equal(message.ToByteArray());
            await host.StopAsync(cancellationToken);
        }
        finally
        {
            await stack.Channel.ExchangeDeleteAsync(
                brokerExchange,
                cancellationToken: CancellationToken.None
            );
            await stack.Channel.ExchangeDeleteAsync(
                directExchange,
                cancellationToken: CancellationToken.None
            );
        }
    }

    [Fact]
    public async Task ProvisionedTopology_ConsumesWithReadPermissionOnTheQueueOnly()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using var warehouse = await WarehouseTestHarness.CreateAsync(cancellationToken);
        await using var stack = await CollectorStack.CreateAsync(warehouse.RawEventStore);
        using HttpClient management = CollectorStack.CreateManagementClient();
        string exchange = $"{stack.Options.QueueName}.producer";
        string userName = $"{stack.Options.QueueName}_reader";
        string password = Guid.NewGuid().ToString("N");
        string userPath = $"api/users/{userName}";

        await stack.Channel.ExchangeDeclareAsync(
            exchange,
            ExchangeType.Topic,
            durable: true,
            cancellationToken: cancellationToken
        );
        try
        {
            await stack.Channel.QueueBindAsync(
                stack.Options.QueueName,
                exchange,
                "#",
                cancellationToken: cancellationToken
            );
            using HttpResponseMessage userResponse = await management.PutAsJsonAsync(
                userPath,
                new { password, tags = "" },
                cancellationToken
            );
            userResponse.EnsureSuccessStatusCode();
            using HttpResponseMessage permissionResponse = await management.PutAsJsonAsync(
                $"api/permissions/%2F/{userName}",
                new
                {
                    configure = "^$",
                    write = "^$",
                    read = $"^{stack.Options.QueueName}$",
                },
                cancellationToken
            );
            permissionResponse.EnsureSuccessStatusCode();

            using var host = stack.BuildHost(
                warehouse.RawEventStore,
                new Dictionary<string, string?>
                {
                    ["RabbitMq:UserName"] = userName,
                    ["RabbitMq:Password"] = password,
                    ["RawEventConsumer:TopologyProvisioned"] = "true",
                }
            );
            await host.StartAsync(cancellationToken);
            await stack.WaitForConsumerAsync();

            var message = EventFixtures.Load("participant-creator.json");
            byte[] body = message.ToByteArray();
            await stack.PublishAsync(message, body, exchange);

            var receipt = (await stack.WaitForReceiptsAsync(1)).Should().ContainSingle().Which;
            receipt.Exchange.Should().Be(exchange);
            receipt.ParseStatus.Should().Be("Valid");
            receipt.Payload.Should().Equal(body);
            await host.StopAsync(cancellationToken);
        }
        finally
        {
            using HttpResponseMessage deleteUser = await management.DeleteAsync(
                userPath,
                CancellationToken.None
            );
            await stack.Channel.ExchangeDeleteAsync(
                exchange,
                cancellationToken: CancellationToken.None
            );
        }
    }

    private sealed class CollectorStack(
        IRawEventStore store,
        IConnection connection,
        IChannel channel
    ) : IAsyncDisposable
    {
        public IChannel Channel => channel;
        public RawEventConsumerOptions Options { get; } =
            new()
            {
                Enabled = true,
                QueueName = "merge_test_" + Guid.NewGuid().ToString("N"),
                DeadLetterQueueName = "merge_dead_" + Guid.NewGuid().ToString("N"),
            };
        private static string User =>
            Environment.GetEnvironmentVariable("LEADERBOARD_TEST_RABBITMQ_USER") ?? "leaderboard";
        private static string Password =>
            Environment.GetEnvironmentVariable("LEADERBOARD_TEST_RABBITMQ_PASSWORD")
            ?? "leaderboard";

        public static HttpClient CreateManagementClient()
        {
            var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri(
                    Environment.GetEnvironmentVariable("LEADERBOARD_TEST_RABBITMQ_MANAGEMENT_URL")
                        ?? "http://localhost:15672/"
                ),
                Timeout = TimeSpan.FromSeconds(15),
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{User}:{Password}"))
            );
            return client;
        }

        public static async Task<CollectorStack> CreateAsync(IRawEventStore store)
        {
            var connection = await new ConnectionFactory
            {
                HostName = "localhost",
                UserName = User,
                Password = Password,
            }.CreateConnectionAsync();
            var channel = await connection.CreateChannelAsync(
                new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true
                )
            );
            var result = new CollectorStack(store, connection, channel);
            await channel.QueueDeclareAsync(
                result.Options.DeadLetterQueueName,
                true,
                false,
                false,
                new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }
            );
            await channel.QueueDeclareAsync(
                result.Options.QueueName,
                true,
                false,
                false,
                new Dictionary<string, object?>
                {
                    ["x-queue-type"] = "quorum",
                    ["x-overflow"] = "reject-publish",
                    ["x-dead-letter-strategy"] = "at-least-once",
                    ["x-dead-letter-exchange"] = "",
                    ["x-dead-letter-routing-key"] = result.Options.DeadLetterQueueName,
                }
            );
            return result;
        }

        public IHost BuildHost(
            IRawEventStore target,
            IReadOnlyDictionary<string, string?>? configuration = null,
            Func<LeaderboardDbContext>? database = null
        )
        {
            var builder = Host.CreateApplicationBuilder();
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["RabbitMq:Enabled"] = "true",
                    ["RabbitMq:UserName"] = User,
                    ["RabbitMq:Password"] = Password,
                    ["RawEventConsumer:Enabled"] = "true",
                    ["RawEventConsumer:QueueName"] = Options.QueueName,
                    ["RawEventConsumer:DeadLetterQueueName"] = Options.DeadLetterQueueName,
                    ["RawEventConsumer:BatchTimeout"] = "00:00:00.050",
                    ["RawEventConsumer:MaxAttempts"] = "2",
                    ["RawEventConsumer:InitialBackoff"] = "00:00:00.050",
                    ["RawEventConsumer:ReconnectDelay"] = "00:00:00.100",
                }
            );
            if (configuration is not null)
                builder.Configuration.AddInMemoryCollection(configuration);
            if (database is not null)
                builder.Services.AddScoped(_ => database());
            builder
                .Services.AddSingleton<IClock, SystemClock>()
                .AddSingleton(target)
                .AddMessaging(builder.Configuration);
            return builder.Build();
        }

        public Task WaitForConsumerAsync() =>
            WaitAsync(async () =>
                (await channel.QueueDeclarePassiveAsync(Options.QueueName)).ConsumerCount > 0
            );

        public async Task PublishAsync(
            GameEventEnvelope message,
            byte[] body,
            string? exchange = null,
            bool mandatory = true
        ) =>
            await channel.BasicPublishAsync(
                exchange ?? message.EventType.Split('.')[0] + ".events",
                $"{message.EventType}.v{message.EventVersion}",
                mandatory,
                new BasicProperties
                {
                    Persistent = true,
                    MessageId = message.MessageId,
                    ContentType = "application/x-protobuf",
                },
                body
            );

        public async Task<List<RawEvent>> WaitForReceiptsAsync(int count)
        {
            List<RawEvent> receipts = [];
            await WaitAsync(async () =>
            {
                receipts.Clear();
                await foreach (
                    var item in store.GetByPeriodAsync(
                        DateTimeOffset.MinValue,
                        DateTimeOffset.MaxValue,
                        TestContext.Current.CancellationToken
                    )
                )
                    receipts.Add(item);
                return receipts.Count >= count;
            });
            return receipts;
        }

        public static async Task WaitAsync(Func<Task<bool>> condition)
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            while (!await condition())
            {
                if (DateTimeOffset.UtcNow > deadline)
                    throw new TimeoutException("Collector integration check timed out.");
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (channel.IsOpen)
            {
                await channel.QueueDeleteAsync(Options.QueueName);
                await channel.QueueDeleteAsync(Options.DeadLetterQueueName);
            }
            await channel.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
