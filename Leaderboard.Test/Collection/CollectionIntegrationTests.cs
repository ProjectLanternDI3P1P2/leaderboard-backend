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
using Reward.Contracts.Events.V1;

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
    public async Task WinsDuringOneRun_PublishCombatXpAndLevelBeforeClosure_WithoutRecreditOnReplay()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using var warehouse = await WarehouseTestHarness.CreateAsync(token);
        await using var stack = await CollectorStack.CreateAsync(warehouse.RawEventStore);
        GameEventEnvelope terminal = EventFixtures.Load("run-ended-won.json");
        terminal.DungeonRunEnded.FinalFloorNumber = 4;
        var first = RewardFor(terminal, 550);
        var second = RewardFor(terminal, 600);
        second.Combat.OccurredAt.Seconds += 60;
        var replay = first.Clone();
        replay.MessageId = Guid.NewGuid().ToString();
        Guid heroId = Guid.Parse(first.Combat.Participants[0].HeroId);
        Guid left = Guid.Parse(first.Combat.Participants[1].HeroId);
        using var http = new HttpClient(ProfileHandler(heroId, first.Combat, left))
        {
            BaseAddress = new Uri("http://player"),
        };
        var player = new PlayerHeroProfilesClient(http);
        string queue = stack.Options.QueueName + ".xp";
        await stack.Channel.ExchangeDeclareAsync(
            "rewards.progression",
            ExchangeType.Topic,
            true,
            cancellationToken: token
        );
        await stack.Channel.QueueDeclareAsync(
            queue,
            true,
            false,
            true,
            new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = stack.Options.DeadLetterQueueName,
            },
            cancellationToken: token
        );
        await stack.Channel.QueueBindAsync(
            queue,
            "rewards.progression",
            "rewards.combat-xp.v1",
            cancellationToken: token
        );
        using var host = stack.BuildHost(
            warehouse.RawEventStore,
            new Dictionary<string, string?>
            {
                ["RabbitMq:PublishXpAwards"] = "true",
                ["RabbitMq:ConsumeCombatXp"] = "true",
                ["RabbitMq:CombatXpQueueName"] = queue,
            },
            warehouse.CreateDbContext,
            player
        );
        await host.StartAsync(token);
        await stack.WaitForConsumerAsync();

        CombatXp loss = RewardFor(terminal, 200);
        loss.Combat.Won = false;
        CombatXp invalid = RewardFor(terminal, 100);
        invalid.Combat.Participants.Add(invalid.Combat.Participants[0]);
        foreach (var fact in new[] { first, first, replay, loss, invalid, second })
            await stack.Channel.BasicPublishAsync(
                "rewards.progression",
                "rewards.combat-xp.v1",
                true,
                new BasicProperties { MessageId = fact.MessageId },
                fact.ToByteArray(),
                token
            );

        var receipts = await stack.WaitForReceiptsAsync(4);
        await CollectorStack.WaitAsync(async () =>
            (
                await stack.Channel.QueueDeclarePassiveAsync(stack.Options.DeadLetterQueueName)
            ).MessageCount == 2
        );
        var awards = receipts.Where(r => r.Type == "progression.xp-awarded").ToList();
        awards.Should().HaveCount(3).And.OnlyContain(r => r.ParseStatus == "Valid");
        var level = receipts.Should().ContainSingle(r => r.Type == "progression.level-up").Which;
        level.ParseStatus.Should().Be("Valid");
        var transition = GameEventEnvelope.Parser.ParseFrom(level.Payload).LevelUp;
        transition.PreviousLevel.Should().Be(1);
        transition.NewLevel.Should().Be(2);
        transition.Actor.HeroId.Should().Be(heroId.ToString());

        await using LeaderboardDbContext database = warehouse.CreateDbContext();
        List<HeroXpAward> credits = await database.HeroXpAwards.AsNoTracking().ToListAsync(token);
        credits.Should().HaveCount(3);
        credits
            .Where(a => a.CombatId == Guid.Parse(first.Combat.CombatId))
            .Should()
            .HaveCount(2)
            .And.OnlyContain(a => a.Amount == 550);
        credits.Single(a => a.HeroId == left).TotalXpAfter.Should().Be(550);
        var last = credits.Single(a => a.LevelUpId != null);
        last.LevelUpId.Should().Be(level.MessageId);
        last.Id.ToString().Should().Be(transition.XpAwardId);
        last.TotalXpAfter.Should().Be(1150);
        foreach (var receipt in awards)
        {
            var credit = credits.Single(c => c.Id == receipt.MessageId);
            var xp = GameEventEnvelope.Parser.ParseFrom(receipt.Payload).XpAwarded;
            xp.Source.Type.Should().Be(RewardSourceType.Combat);
            xp.Source.SourceId.Should().Be(credit.CombatId.ToString());
            xp.TotalXpAfter.Should().Be((ulong)credit.TotalXpAfter);
        }

        await warehouse.StartAsync(token);
        await warehouse.RunAsync(1, token, heroProfiles: player);
        var ranking = new HeroRankingQueries(database);
        var results = await ranking.GetPublicAsync(
            "warrior",
            "all-time",
            "Aldric",
            "total-xp",
            1,
            50,
            token
        );
        var ranked = results.Entries.Should().ContainSingle().Which;
        ranked.HeroId.Should().Be(heroId.ToString());
        ranked.HeroName.Should().Be("Aldric");
        ranked.HeroClass.Should().Be("warrior");
        ranked.TotalXp.Should().Be(1150);
        ranked.Level.Should().Be(2);
        var detail = await ranking.GetDetailAsync(ranked.HeroId, token);
        detail!.XpIntoLevel.Should().Be(150);
        detail.XpForNextLevel.Should().Be(2200);

        await stack.PublishAsync(terminal, terminal.ToByteArray());
        await stack.WaitForReceiptsAsync(5);
        var rebuild = await warehouse.StartAsync(token);
        await warehouse.RunAsync(3, token, heroProfiles: player);
        (await warehouse.GetRebuildAsync(rebuild.Id))
            .Status.Should()
            .Be(WarehouseRebuildStatus.Completed);
        (await ranking.GetPublicAsync(null, "all-time", null, "total-xp", 1, 50, token))
            .Entries.Should()
            .ContainSingle()
            .Which.TotalXp.Should()
            .Be(1150);
        (await database.HeroXpAwards.CountAsync(token)).Should().Be(3);
        await host.StopAsync(token);
    }

    [Fact]
    public async Task ParallelCombatCredits_LockSharedHeroesAndPublishOneMultiLevelTransition()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using var warehouse = await WarehouseTestHarness.CreateAsync(token);
        var run = EventFixtures.Load("run-ended-won.json");
        var first = RewardFor(run, 6900);
        var second = RewardFor(run, 100);
        (second.Combat.Participants[0], second.Combat.Participants[1]) = (
            second.Combat.Participants[1],
            second.Combat.Participants[0]
        );
        async Task ApplyAsync(CombatXp reward)
        {
            await using var context = warehouse.CreateDbContext();
            await new CombatXpLedger(context).CreditAsync(
                reward,
                new Dictionary<Guid, DateTimeOffset>(),
                token
            );
        }

        await Task.WhenAll(ApplyAsync(first), ApplyAsync(second), ApplyAsync(first.Clone()));
        await using var database = warehouse.CreateDbContext();
        var credits = await database.HeroXpAwards.AsNoTracking().ToListAsync(token);
        credits.Should().HaveCount(4);
        credits
            .Where(a => a.LevelUpId != null)
            .Should()
            .HaveCount(2)
            .And.OnlyContain(a => a.PreviousLevel == 1 && a.NewLevel == 4 && a.Amount == 6900);
        foreach (var hero in credits.GroupBy(a => a.HeroId))
            hero.Max(a => a.TotalXpAfter).Should().Be(7000);
    }

    private static CombatXp RewardFor(GameEventEnvelope terminal, long amount) =>
        new()
        {
            MessageId = Guid.NewGuid().ToString(),
            Amount = amount,
            FormulaVersion = 1,
            Combat = new RewardedCombat
            {
                MessageId = Guid.NewGuid().ToString(),
                CombatId = Guid.NewGuid().ToString(),
                RunId = terminal.DungeonRunEnded.DungeonId,
                GameSessionId = terminal.DungeonRunEnded.GameSessionId,
                DungeonLevel = 5,
                Floor = 4,
                OccurredAt = terminal.OccurredAt.Clone(),
                Won = true,
                Participants =
                {
                    terminal.DungeonRunEnded.Participants.Select(p => new RewardedParticipant
                    {
                        HeroId = p.HeroId,
                        PlayerId = p.PlayerId,
                    }),
                },
            },
        };

    private static HttpMessageHandler ProfileHandler(Guid heroId, RewardedCombat first, Guid left)
    {
        var handler = new Mock<HttpMessageHandler>();
        handler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(request =>
                    request.Method == HttpMethod.Get
                    && request.RequestUri!.AbsolutePath
                        == $"/internal/game-sessions/{first.GameSessionId}/runs/{first.RunId}/departures"
                ),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(() =>
                new HttpResponseMessage
                {
                    Content = JsonContent.Create(
                        new Dictionary<Guid, DateTimeOffset>
                        {
                            [left] = first.OccurredAt.ToDateTimeOffset().AddSeconds(30),
                        }
                    ),
                }
            );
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
            .Returns(
                async (HttpRequestMessage request, CancellationToken token) =>
                {
                    Guid[]? requested = await request.Content!.ReadFromJsonAsync<Guid[]>(token);
                    PlayerHeroProfile[] profiles = requested!.Contains(heroId)
                        ? [new PlayerHeroProfile(heroId, "Aldric", "warrior")]
                        : [];
                    return new HttpResponseMessage { Content = JsonContent.Create(profiles) };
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
            Func<LeaderboardDbContext>? database = null,
            PlayerHeroProfilesClient? player = null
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
            if (player is not null)
                builder.Services.AddSingleton(player);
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
