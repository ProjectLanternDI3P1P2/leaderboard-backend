using System.Net.Http.Headers;
using System.Text;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.Services;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Messaging;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;

namespace Leaderboard.Test.Collection;

internal sealed class CollectorStack(IRawEventStore store, IConnection connection, IChannel channel)
    : IAsyncDisposable
{
    public IChannel Channel => channel;
    public string BrokerVersion =>
        connection.ServerProperties?["version"] is byte[] version
            ? Encoding.UTF8.GetString(version)
            : "unknown";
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
        Environment.GetEnvironmentVariable("LEADERBOARD_TEST_RABBITMQ_PASSWORD") ?? "leaderboard";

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

    public Dictionary<string, string?> ConsumerSettings() =>
        new()
        {
            ["RabbitMq:Enabled"] = "true",
            ["RabbitMq:UserName"] = User,
            ["RabbitMq:Password"] = Password,
            ["RawEventConsumer:Enabled"] = "true",
            ["RawEventConsumer:QueueName"] = Options.QueueName,
            ["RawEventConsumer:DeadLetterQueueName"] = Options.DeadLetterQueueName,
        };

    public IHost BuildHost(
        IRawEventStore target,
        IReadOnlyDictionary<string, string?>? configuration = null,
        Func<LeaderboardDbContext>? database = null,
        PlayerHeroProfilesClient? player = null
    )
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(ConsumerSettings());
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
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
        bool mandatory = true,
        CancellationToken? token = null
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
            body,
            token ?? TestContext.Current.CancellationToken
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
