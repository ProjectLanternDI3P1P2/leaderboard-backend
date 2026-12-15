using Leaderboard.Domain.ValueObjects;

namespace Leaderboard.Test.HeroRanking;

public sealed class HeroProgressTests
{
    [Theory]
    [InlineData(0, 1, 0, 1000)]
    [InlineData(999, 1, 999, 1000)]
    [InlineData(1000, 2, 0, 2200)]
    [InlineData(3199, 2, 2199, 2200)]
    [InlineData(3200, 3, 0, 3600)]
    [InlineData(6800, 4, 0, 5200)]
    [InlineData(6891, 4, 91, 5200)]
    [InlineData(12000, 5, 0, 7000)]
    [InlineData(19000, 6, 0, 9000)]
    public void ReportsRealThresholds(long total, int level, long into, long required) =>
        Assert.Equal(new HeroProgress(level, into, required), HeroProgress.FromTotal(total));

    [Fact]
    public void HandlesTheFullLedgerRange()
    {
        HeroProgress highest = HeroProgress.FromTotal(long.MaxValue);
        Assert.InRange(highest.IntoLevel, 0, highest.ForNextLevel - 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => HeroProgress.FromTotal(-1));
    }
}
