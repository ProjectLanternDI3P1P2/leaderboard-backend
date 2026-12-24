using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Infrastructure.Persistence.Seeding;

internal static class DevelopmentRankingPeriods
{
    private const string PreviousGlobalId = "demo-all-time-previous";

    public static async Task SeedAsync(
        LeaderboardDbContext context,
        IReadOnlyCollection<HeroRanking> heroes,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset today = new(now.UtcDateTime.Date, TimeSpan.Zero);
        DateTimeOffset weekStart = today.AddDays(-((int)today.DayOfWeek + 6) % 7);
        DateTimeOffset seasonStart = new(
            now.Year,
            1 + (now.Month - 1) / 3 * 3,
            1,
            0,
            0,
            0,
            TimeSpan.Zero
        );
        RankingPeriod[] periods =
        [
            Week(weekStart),
            Week(weekStart.AddDays(-7)),
            Season(seasonStart),
            Season(seasonStart.AddMonths(-3)),
            new()
            {
                Id = PreviousGlobalId,
                Kind = RankingPeriod.AllTime,
                Label = "Previous global snapshot",
                StartsAt = DateTimeOffset.UnixEpoch,
                EndsAt = heroes.Min(hero => hero.SeededAt).AddMinutes(-1),
            },
        ];
        string[] periodIds = periods.Select(period => period.Id).ToArray();
        HashSet<string> existingPeriods = (
            await context
                .RankingPeriods.Where(period => periodIds.Contains(period.Id))
                .Select(period => period.Id)
                .ToListAsync(cancellationToken)
        ).ToHashSet();
        var existingScores = await context
            .HeroPeriodScores.Where(score => periodIds.Contains(score.PeriodId))
            .ToDictionaryAsync(score => (score.PeriodId, score.HeroId), cancellationToken);

        context.RankingPeriods.AddRange(
            periods.Where(period => !existingPeriods.Contains(period.Id))
        );
        foreach (HeroRanking hero in heroes)
        {
            foreach (RankingPeriod period in periods)
            {
                StoreScore(
                    context,
                    hero,
                    period,
                    now,
                    existingScores.GetValueOrDefault((period.Id, hero.HeroId))
                );
            }
        }
        await context.SaveChangesAsync(cancellationToken);
    }

    private static void StoreScore(
        LeaderboardDbContext context,
        HeroRanking hero,
        RankingPeriod period,
        DateTimeOffset now,
        HeroPeriodScore? existing
    )
    {
        if (period.Kind == RankingPeriod.AllTime && existing is not null)
            return;

        HeroPeriodScore? score =
            period.Kind == RankingPeriod.AllTime
                ? PreviousGlobalScore(hero, period)
                : PeriodScore(hero, period, now);
        if (score is null)
            return;

        if (existing is null)
            context.HeroPeriodScores.Add(score);
        else
            context.Entry(existing).CurrentValues.SetValues(score);
    }

    private static RankingPeriod Week(DateTimeOffset start) =>
        new()
        {
            Id = $"demo-week-{start:yyyy-MM-dd}",
            Kind = RankingPeriod.Week,
            Label = $"Week of {start:yyyy-MM-dd}",
            StartsAt = start,
            EndsAt = start.AddDays(7),
        };

    private static RankingPeriod Season(DateTimeOffset start) =>
        new()
        {
            Id = $"demo-season-{start:yyyy-MM-dd}",
            Kind = RankingPeriod.Season,
            Label = $"Season {start.Year} Q{1 + (start.Month - 1) / 3}",
            StartsAt = start,
            EndsAt = start.AddMonths(3),
        };

    private static HeroPeriodScore? PreviousGlobalScore(HeroRanking hero, RankingPeriod period)
    {
        if (hero.CreatedAt >= period.EndsAt)
            return null;

        int variation = Sample(hero.HeroId, period.EndsAt, 12);
        return new HeroPeriodScore
        {
            PeriodId = period.Id,
            HeroId = hero.HeroId,
            HeroClass = hero.HeroClass,
            Xp = hero.AllTimeXp * (86 + variation) / 100,
            Level = Math.Max(1, hero.Level - variation % 3),
            Runs = Math.Max(0, hero.Runs - variation),
            WinRate = Math.Clamp(hero.WinRate + (variation - 5) * .008, 0, 1),
            LastActivityAt =
                hero.LastActivityAt >= period.EndsAt
                    ? period.EndsAt.AddDays(-1 - variation)
                    : hero.LastActivityAt,
        };
    }

    private static HeroPeriodScore? PeriodScore(
        HeroRanking hero,
        RankingPeriod period,
        DateTimeOffset now
    )
    {
        if (hero.Runs == 0)
            return null;

        long xp = 0;
        int runs = 0;
        int wins = 0;
        DateTimeOffset? lastActivity = null;
        DateTimeOffset cutoff = now < period.EndsAt ? now : period.EndsAt;
        for (DateTimeOffset day = period.StartsAt; day < cutoff; day = day.AddDays(1))
        {
            int sample = Sample(hero.HeroId, day, 10000);
            DateTimeOffset activity = day.AddMinutes(sample % (24 * 60));
            if (activity < hero.CreatedAt || activity >= cutoff || sample % 5 > 1)
                continue;

            int dailyRuns = 1 + sample % 3;
            xp += Math.Max(1, hero.AllTimeXp / 1000) * dailyRuns * (1 + sample % 4);
            runs += dailyRuns;
            wins += (int)
                Math.Round(dailyRuns * Math.Clamp(hero.WinRate + (sample % 7 - 3) * .08, 0, 1));
            lastActivity = activity;
        }

        if (lastActivity is null)
            return null;

        DateTimeOffset lastDay = cutoff.AddTicks(-1);
        int quartersAgo =
            (now.Year - lastDay.Year) * 4 + (now.Month - 1) / 3 - (lastDay.Month - 1) / 3;
        return new HeroPeriodScore
        {
            PeriodId = period.Id,
            HeroId = hero.HeroId,
            HeroClass = hero.HeroClass,
            Xp = xp,
            Level = Math.Max(1, hero.Level - quartersAgo),
            Runs = runs,
            WinRate = (double)wins / runs,
            LastActivityAt = lastActivity,
        };
    }

    private static int Sample(string heroId, DateTimeOffset date, int max)
    {
        // Use the same activity for a day that belongs to both a week and a season.
        int dayNumber = DateOnly.FromDateTime(date.UtcDateTime).DayNumber;
        var key = string.Create(CultureInfo.InvariantCulture, $"{heroId}:{dayNumber}");
        byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        uint sample = BinaryPrimitives.ReadUInt32LittleEndian(digest);
        return (int)(sample % (uint)max);
    }
}
