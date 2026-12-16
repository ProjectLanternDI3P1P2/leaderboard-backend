using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

namespace Leaderboard.Test.Collection;

internal sealed record K6Result(int Requests, int Confirmed, int Dropped, double DurationMs);

internal sealed record QueueSample(
    double Seconds,
    int Ready,
    int Unacknowledged,
    int Confirms,
    int Inserts,
    int Acknowledged
);

internal sealed class CapacityDriver(string directory, int seconds)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public List<QueueSample> Backlog { get; } = [];

    public void Begin()
    {
        Directory.CreateDirectory(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any())
            throw new IOException("Capacity results require a new or empty directory.");
        using var marker = new FileStream(Path.Combine(directory, "started"), FileMode.CreateNew);
        Report(new { Result = "INCOMPLETE", Seconds = seconds });
    }

    public void Report(object data)
    {
        string path = Path.Combine(directory, "report.json");
        File.WriteAllText(
            path + ".tmp",
            JsonSerializer.Serialize(data, Json) + Environment.NewLine
        );
        File.Move(path + ".tmp", path, true);
    }

    public async Task<(int ExitCode, K6Result Summary, bool Drained)> RunAsync(
        string url,
        string queue,
        CapacityProbe probe,
        CancellationToken token
    )
    {
        string summary = Path.Combine(directory, "k6.json");
        ProcessStartInfo start = new("k6")
        {
            UseShellExecute = false,
            ArgumentList =
            {
                "run",
                "--quiet",
                "--no-usage-report",
                "--address=",
                Path.Combine(AppContext.BaseDirectory, "collector.k6.js"),
            },
        };
        start.Environment["CAPACITY_URL"] = url;
        start.Environment["CAPACITY_SECONDS"] = seconds.ToString(
            System.Globalization.CultureInfo.InvariantCulture
        );
        start.Environment["CAPACITY_SUMMARY"] = summary;
        start.Environment["NO_PROXY"] = "127.0.0.1";
        using var broker = CollectorStack.CreateManagementClient();
        using var k6 = Process.Start(start)
            ?? throw new InvalidOperationException("Could not start k6.");
        var clock = Stopwatch.StartNew();
        try
        {
            Task done = k6.WaitForExitAsync(token);
            while (await Task.WhenAny(done, Task.Delay(TimeSpan.FromSeconds(10), token)) != done)
            {
                await SampleAsync(broker, queue, probe, clock, token);
                Report(
                    new
                    {
                        Result = "INCOMPLETE",
                        Seconds = seconds,
                        Backlog,
                    }
                );
            }
            await done;
        }
        finally
        {
            if (!k6.HasExited)
                k6.Kill(entireProcessTree: true);
        }
        var result = JsonSerializer.Deserialize<K6Result>(
            await File.ReadAllTextAsync(summary, token)
        ) ?? throw new InvalidDataException("Missing k6 summary.");
        // The Mongo insert finishes before the match-end trigger and broker ACKs.
        // Management counters also lag. Require an up-to-date ACK count on our
        // run-specific queue before shutting down the consumer.
        for (int i = 0; i < 30; i++)
        {
            QueueSample last = await SampleAsync(broker, queue, probe, clock, token);
            if (last.Acknowledged >= probe.Confirmed && last.Ready == 0 && last.Unacknowledged == 0)
                return (k6.ExitCode, result, true);
            await Task.Delay(TimeSpan.FromSeconds(1), token);
        }

        return (k6.ExitCode, result, false);
    }

    private async Task<QueueSample> SampleAsync(
        HttpClient broker,
        string queue,
        CapacityProbe probe,
        Stopwatch clock,
        CancellationToken token
    )
    {
        JsonElement depth = await broker.GetFromJsonAsync<JsonElement>(
            $"api/queues/%2F/{queue}",
            token
        );
        int acks =
            depth.TryGetProperty("message_stats", out var stats)
            && stats.TryGetProperty("ack", out var ack)
                ? ack.GetInt32()
                : 0;
        var sample = new QueueSample(
            clock.Elapsed.TotalSeconds,
            depth.GetProperty("messages_ready").GetInt32(),
            depth.GetProperty("messages_unacknowledged").GetInt32(),
            probe.Confirmed,
            probe.Inserted,
            acks
        );
        Backlog.Add(sample);
        return sample;
    }
}
