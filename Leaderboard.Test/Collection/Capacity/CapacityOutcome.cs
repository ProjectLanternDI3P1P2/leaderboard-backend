namespace Leaderboard.Test.Collection;

internal sealed record CapacityOutcome(
    int Seconds,
    int ExitCode,
    K6Result K6,
    CapacityEvidence Evidence,
    bool Drained,
    uint FinalReady,
    uint DeadLetters
)
{
    // k6 exit 99 is a completed run with failed thresholds. Other nonzero
    // codes cannot provide an acceptance verdict, even with partial metrics.
    public string Result
    {
        get
        {
            if (Seconds != 600 || K6.DurationMs < 600_000 || ExitCode is not (0 or 99))
                return "INCOMPLETE";

            return PassedChecks ? "PASS" : "FAIL";
        }
    }

    public bool PassedChecks =>
        ExitCode == 0
        && K6.Requests == Seconds * 50
        && K6.Confirmed == K6.Requests
        && K6.Dropped == 0
        && K6.DurationMs >= Seconds * 1000
        && Evidence.Matches(Seconds * 50)
        && Drained
        && FinalReady == 0
        && DeadLetters == 0
        && Evidence.Delay.MaxLatenessMs <= 200
        && (Seconds == 5 || (Seconds == 600 && Evidence.Delay.StableInserts));
}
