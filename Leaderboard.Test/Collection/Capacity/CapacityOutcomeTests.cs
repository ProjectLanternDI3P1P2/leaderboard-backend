using System.Text.Json;

namespace Leaderboard.Test.Collection;

public sealed class CapacityOutcomeTests
{
    private static readonly K6Result Complete = new(30000, 30000, 0, 600001);
    private static readonly CapacityMetrics Steady = CapacityMetrics.Calculate(
        Enumerable.Range(0, 30000).Select(index => new CapacitySample(index, 2, 450, 1)).ToArray()
    );
    private static readonly CapacityEvidence AllStored = new(
        30000,
        30000,
        30000,
        30000,
        30000,
        0,
        0,
        0,
        0,
        Steady
    );
    private static readonly CapacityOutcome Accepted = new(600, 0, Complete, AllStored, true, 0, 0);

    [Fact]
    public void Requires_all_confirms_storage_evidence_and_no_backlog()
    {
        Assert.Equal("PASS", Accepted.Result);
        CapacityOutcome[] violations =
        [
            Accepted with
            {
                ExitCode = 99,
            },
            Accepted with
            {
                K6 = Complete with { Dropped = 1 },
            },
            Accepted with
            {
                K6 = Complete with { Confirmed = 29999 },
            },
            Accepted with
            {
                Evidence = AllStored with { UniqueMessageIds = 29999, Missing = 1, Duplicates = 1 },
            },
            Accepted with
            {
                Evidence = AllStored with { Mismatches = 1 },
            },
            Accepted with
            {
                Evidence = AllStored with { Delay = Steady with { StableInserts = false } },
            },
            Accepted with
            {
                Drained = false,
            },
            Accepted with
            {
                FinalReady = 1,
            },
            Accepted with
            {
                DeadLetters = 1,
            },
        ];
        Assert.All(violations, run => Assert.Equal("FAIL", run.Result));
    }

    [Fact]
    public void A_smoke_run_an_interruption_or_a_truncated_run_cannot_be_accepted()
    {
        Assert.Equal("INCOMPLETE", (Accepted with { Seconds = 5 }).Result);
        Assert.Equal("INCOMPLETE", (Accepted with { ExitCode = 105 }).Result);
        Assert.Equal(
            "INCOMPLETE",
            (Accepted with { K6 = Complete with { DurationMs = 599999 } }).Result
        );
    }

    [Fact]
    public void A_missing_final_report_stays_incomplete_and_cannot_reuse_old_evidence()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var driver = new CapacityDriver(folder.FullName, 600);
            driver.Begin();
            string path = Path.Combine(folder.FullName, "report.json");
            var report = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path));
            Assert.Equal("INCOMPLETE", report.GetProperty("Result").GetString());
            Assert.Throws<IOException>(driver.Begin);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
