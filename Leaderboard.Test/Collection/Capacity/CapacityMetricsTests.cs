namespace Leaderboard.Test.Collection;

public sealed class CapacityMetricsTests
{
    [Fact]
    public void Uses_nearest_rank_and_groups_by_publication_even_for_out_of_order_receipts()
    {
        var samples = Enumerable
            .Range(0, 6000)
            .Select(i => new CapacitySample(i, i + 1, 6000 - i, i == 2999 ? 7 : 1))
            .Reverse()
            .ToArray();

        var metrics = CapacityMetrics.Calculate(samples);

        Assert.Equal(new CapacityWindow(1, 3000, 2850, 5850, 7), metrics.Windows[0]);
        Assert.Equal(new CapacityWindow(2, 3000, 5850, 2850, 1), metrics.Windows[1]);
        Assert.Equal(7, metrics.MaxLatenessMs);
        Assert.Equal(3000d, metrics.ReceiptSlopeMsPerMinute);
        Assert.Equal(3000d, metrics.ReceiptLastMinusFirstMs);
        Assert.True(metrics.StableInserts);
    }

    [Theory]
    [InlineData(1, 20, 9, 1.6, false)]
    [InlineData(20, 1, 11, -1.6, false)]
    [InlineData(10, 10, 10, 0, true)]
    [InlineData(9, 8, 7, -1, true)]
    public void Requires_both_a_non_positive_insert_slope_and_no_final_regression(
        double second,
        double third,
        double fourth,
        double slope,
        bool stable
    )
    {
        double[] delays = [10, second, third, fourth];
        var samples = Enumerable
            .Range(0, 12000)
            .Select(i => new CapacitySample(i, 1, delays[i / 3000], 0))
            .ToArray();

        var metrics = CapacityMetrics.Calculate(samples);

        Assert.Equal(slope, metrics.InsertSlopeMsPerMinute);
        Assert.Equal(fourth - 10, metrics.InsertLastMinusFirstMs);
        Assert.Equal(stable, metrics.StableInserts);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3000)]
    [InlineData(5999)]
    [InlineData(6001)]
    public void Missing_or_partial_windows_cannot_pass(int count)
    {
        var samples = Enumerable
            .Range(0, count)
            .Select(i => new CapacitySample(i, 1, 2, 0))
            .ToArray();

        Assert.False(CapacityMetrics.Calculate(samples).StableInserts);
    }

    [Fact]
    public void A_duplicate_index_cannot_hide_a_missing_sample()
    {
        var samples = Enumerable
            .Range(0, 6000)
            .Select(i => new CapacitySample(i == 1 ? 0 : i, 1, 2, 0))
            .ToArray();

        Assert.False(CapacityMetrics.Calculate(samples).StableInserts);
    }
}
