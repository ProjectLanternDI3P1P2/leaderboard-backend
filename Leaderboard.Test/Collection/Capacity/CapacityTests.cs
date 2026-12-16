using System.Net;
using System.Runtime.InteropServices;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Repositories;
using Leaderboard.Domain.Services;
using Leaderboard.Infrastructure.Messaging;
using Leaderboard.Infrastructure.Services;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Leaderboard.Test.Collection;

public sealed class CapacityTests
{
    [Fact]
    public async Task Integrated_collector_sustains_k6_arrivals()
    {
        string? mode = Environment.GetEnvironmentVariable("LEADERBOARD_CAPACITY_MODE");
        if (string.IsNullOrEmpty(mode))
            Assert.Skip("Opt in with LEADERBOARD_CAPACITY_MODE. See scripts/collection/README.md.");
        int seconds = mode switch
        {
            "smoke" => 5,
            "acceptance" => 600,
            _ => throw new ArgumentException("Expected smoke or acceptance."),
        };
        string directory = Environment.GetEnvironmentVariable("LEADERBOARD_CAPACITY_OUTPUT")
            ?? throw new ArgumentException("Set LEADERBOARD_CAPACITY_OUTPUT to a fresh directory.");
        Directory.CreateDirectory(directory);
        await using var marker = new FileStream(
            Path.Combine(directory, "started"),
            FileMode.CreateNew
        );
        var driver = new CapacityDriver(directory, seconds);
        driver.Report(new { Result = "INCOMPLETE", Seconds = seconds });
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken
        );
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds + 120));
        CancellationToken token = timeout.Token;
        await using var warehouse = await WarehouseTestHarness.CreateAsync(token);
        await using var stack = await CollectorStack.CreateAsync(warehouse.RawEventStore);
        using var probe = new CapacityProbe(stack, warehouse.RawEventStore, seconds * 50);
        string[] exchanges = GameEventContract
            .Events.Select(e => CapacityProbe.Exchange(stack.Options.QueueName, e.EventType))
            .Distinct()
            .ToArray();
        try
        {
            await using var app = BuildPublisher(stack, warehouse, probe, exchanges);
            await app.StartAsync(token);
            await stack.WaitForConsumerAsync();
            var build = await warehouse.Mongo.Database.RunCommandAsync<BsonDocument>(
                new BsonDocument("buildInfo", 1),
                cancellationToken: token
            );
            var started = DateTimeOffset.UtcNow;
            var (exitCode, k6) = await driver.RunAsync(
                app.Urls.Single(),
                stack.Options.QueueName,
                probe,
                token
            );
            // Give the final partial batch a chance to flush, then close the
            // consumer channel so any outstanding deliveries return to ready.
            for (int i = 0; i < 30 && probe.Inserted < probe.Confirmed; i++)
                await Task.Delay(TimeSpan.FromSeconds(1), token);
            await app.StopAsync(token);
            await CollectorStack.WaitAsync(async () =>
                (
                    await stack.Channel.QueueDeclarePassiveAsync(stack.Options.QueueName, token)
                ).ConsumerCount == 0
            );
            var queue = await stack.Channel.QueueDeclarePassiveAsync(
                stack.Options.QueueName,
                token
            );
            var dead = await stack.Channel.QueueDeclarePassiveAsync(
                stack.Options.DeadLetterQueueName,
                token
            );
            var evidence = await probe.ReconcileAsync(token);
            bool clean =
                exitCode == 0
                && k6.Requests == seconds * 50
                && k6.Confirmed == k6.Requests
                && k6.Dropped == 0
                && k6.DurationMs >= seconds * 1000
                && evidence.Matches(seconds * 50)
                && queue.MessageCount == 0
                && dead.MessageCount == 0
                && evidence.Delay.MaxLatenessMs <= 200;
            string result = Verdict(seconds, exitCode, k6, clean, evidence.Delay.StableInserts);
            driver.Report(
                new
                {
                    Result = result,
                    StartedAt = started,
                    FinishedAt = DateTimeOffset.UtcNow,
                    Rate = 50,
                    Seconds = seconds,
                    Environment = new
                    {
                        Runtime = RuntimeInformation.FrameworkDescription,
                        Platform = RuntimeInformation.OSDescription,
                        Environment.ProcessorCount,
                        RabbitMq = stack.BrokerVersion,
                        MongoDb = build["version"].AsString,
                        Queue = stack.Options.QueueName,
                        Database = warehouse.Mongo.DatabaseName,
                        QueueType = "quorum",
                        WriteConcern = "majority + journal",
                        stack.Options.BatchSize,
                        BatchTimeoutMs = stack.Options.BatchTimeout.TotalMilliseconds,
                        Routes = GameEventContract.Events.Count,
                    },
                    K6 = k6,
                    ExitCode = exitCode,
                    Evidence = evidence,
                    driver.Backlog,
                    FinalReady = queue.MessageCount,
                    ActiveConsumersAfterStop = queue.ConsumerCount,
                    DeadLetters = dead.MessageCount,
                }
            );
            Assert.True(
                clean && (mode == "smoke" || result == "PASS"),
                $"Collector {mode} returned {result}. Inspect {directory}/report.json."
            );
        }
        finally
        {
            foreach (string exchange in exchanges)
                await stack.Channel.ExchangeDeleteAsync(
                    exchange,
                    cancellationToken: CancellationToken.None
                );
        }
    }

    internal static string Verdict(int seconds, int exitCode, K6Result k6, bool clean, bool stable)
    {
        if (seconds != 600 || k6.DurationMs < 600_000 || exitCode is not (0 or 99))
            return "INCOMPLETE";
        return clean && stable ? "PASS" : "FAIL";
    }

    private static WebApplication BuildPublisher(
        CollectorStack stack,
        WarehouseTestHarness warehouse,
        CapacityProbe probe,
        string[] exchanges
    )
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.Sources.Clear();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        var settings = stack.ConsumerSettings();
        for (int i = 0; i < exchanges.Length; i++)
            settings[$"RawEventConsumer:SourceExchanges:{i}"] = exchanges[i];
        builder.Configuration.AddInMemoryCollection(settings);
        builder
            .Services.AddSingleton<IClock, SystemClock>()
            .AddSingleton<IRawEventStore>(probe)
            .AddScoped(_ => warehouse.CreateDbContext())
            .AddSingleton<MatchEndTrigger>()
            .AddMessaging(builder.Configuration);
        var app = builder.Build();
        app.MapPost("/publish/{index:int}", probe.PublishAsync);
        return app;
    }
}
