namespace Leaderboard.Test.Collection;

internal sealed record CapacitySample(
    int Index,
    double ReceiptMs,
    double InsertMs,
    double LatenessMs
);

internal sealed record CapacityWindow(
    int Minute,
    int Count,
    double ReceiptP95Ms,
    double InsertP95Ms,
    double MaxLatenessMs
);

internal sealed record CapacityMetrics(
    CapacityWindow[] Windows,
    double? ReceiptSlopeMsPerMinute,
    double? ReceiptLastMinusFirstMs,
    double? InsertSlopeMsPerMinute,
    double? InsertLastMinusFirstMs,
    bool StableInserts
)
{
    private const int PerMinute = 50 * 60;

    public double MaxLatenessMs => Windows.Length == 0 ? 0 : Windows.Max(w => w.MaxLatenessMs);

    public static CapacityMetrics Calculate(IReadOnlyCollection<CapacitySample> samples)
    {
        // Use the scheduled publication minute even when a batch completes in the next one.
        var ordered = samples.OrderBy(s => s.Index).ToArray();
        var windows = ordered
            .GroupBy(s => s.Index / PerMinute)
            .Select(g => new CapacityWindow(
                g.Key + 1,
                g.Count(),
                P95(g.Select(s => s.ReceiptMs)),
                P95(g.Select(s => s.InsertMs)),
                g.Max(s => s.LatenessMs)
            ))
            .ToArray();

        if (windows.Length < 2)
            return new(windows, null, null, null, null, false);

        var complete =
            ordered.Length % PerMinute == 0
            && ordered.Select(s => s.Index).SequenceEqual(Enumerable.Range(0, ordered.Length));
        var receipt = Trend(windows, w => w.ReceiptP95Ms);
        var insert = Trend(windows, w => w.InsertP95Ms);
        return new(
            windows,
            receipt.Slope,
            receipt.Delta,
            insert.Slope,
            insert.Delta,
            complete && insert.Slope <= 0 && insert.Delta <= 0
        );
    }

    private static double P95(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted[(int)Math.Ceiling(0.95 * sorted.Length) - 1];
    }

    private static (double Slope, double Delta) Trend(
        CapacityWindow[] windows,
        Func<CapacityWindow, double> value
    )
    {
        // Centring the minutes cancels the intercept in the least-squares fit.
        double mean = windows.Average(w => w.Minute);
        double first = value(windows[0]);
        double covariance = windows.Sum(w => (w.Minute - mean) * (value(w) - first));
        double variance = windows.Sum(w => (w.Minute - mean) * (w.Minute - mean));
        return (covariance / variance, value(windows[^1]) - first);
    }
}
