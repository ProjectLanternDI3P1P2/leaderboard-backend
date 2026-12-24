namespace Leaderboard.Domain.ValueObjects;

/// <summary>Progression within one level, derived solely from a persisted XP total.</summary>
public readonly record struct HeroProgress(int Level, long IntoLevel, long ForNextLevel)
{
    public const int CurveVersion = 1;

    public static HeroProgress FromTotal(long totalXp)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(totalXp);
        // Level N costs 100*N*(N+9). Sum the first n costs exactly, even when
        // the next threshold exceeds Int64.MaxValue.
        static Int128 Threshold(int n) => (Int128)100 * n * (n + 1) * (n + 14) / 3;

        int low = 0;
        int high = 1;
        while (Threshold(high) <= totalXp)
            high *= 2;

        while (high - low > 1)
        {
            int middle = (low + high) / 2;
            if (Threshold(middle) <= totalXp)
                low = middle;
            else
                high = middle;
        }

        return new HeroProgress(high, totalXp - (long)Threshold(low), 100L * high * (high + 9));
    }
}
