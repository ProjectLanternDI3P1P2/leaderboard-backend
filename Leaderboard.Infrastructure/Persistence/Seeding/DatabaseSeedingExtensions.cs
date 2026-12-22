using Leaderboard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Leaderboard.Infrastructure.Persistence.Seeding;

public static class DatabaseSeedingExtensions
{
    private static readonly (int Rank, string HeroId, string Name, int Level)[] DemoPlayerHeroes =
    [
        (7, "00000000-0000-0000-0000-000000000101", "Aldric", 9),
        (58, "00000000-0000-0000-0000-000000000102", "Sahra", 7),
        (210, "00000000-0000-0000-0000-000000000103", "Corvin", 11),
    ];
    private static readonly string[] DemoPlayerHeroIds = DemoPlayerHeroes
        .Select(hero => hero.HeroId)
        .ToArray();

    public static async Task MigrateDevelopmentDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default
    )
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        LeaderboardDbContext context =
            scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
        IConfiguration configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        string demoPlayerId = configuration["DevelopmentSeed:PlayerId"]
            ?? throw new InvalidOperationException("DevelopmentSeed:PlayerId is required.");
        string demoPlayerName = configuration["DevelopmentSeed:PlayerName"] ?? "demo";

        await context.Database.MigrateAsync(cancellationToken);
        await RepairDevelopmentHeroIdsAsync(
            context,
            demoPlayerId,
            demoPlayerName,
            cancellationToken
        );
        await SeedDevelopmentHeroesAsync(context, demoPlayerId, demoPlayerName, cancellationToken);
        var heroes = await context
            .HeroRankings.AsNoTracking()
            .Where(hero =>
                hero.HeroId.StartsWith("demo-hero-") || DemoPlayerHeroIds.Contains(hero.HeroId)
            )
            .ToListAsync(cancellationToken);
        if (heroes.Count > 0)
        {
            await SeedDevelopmentStatisticsAsync(context, heroes, cancellationToken);
            await DevelopmentRankingPeriods.SeedAsync(
                context,
                heroes,
                DateTimeOffset.UtcNow,
                cancellationToken
            );
        }
    }

    private static async Task RepairDevelopmentHeroIdsAsync(
        LeaderboardDbContext context,
        string demoPlayerId,
        string demoPlayerName,
        CancellationToken cancellationToken
    )
    {
        // Early leaderboard seeds invented hero IDs independently of Player.
        // Replace only those three development rows, keeping their ranking figures.
        var legacyIds = DemoPlayerHeroes.Select(hero => $"demo-hero-{hero.Rank:000}").ToArray();
        List<HeroRanking> legacy = await context
            .HeroRankings.Where(hero => legacyIds.Contains(hero.HeroId))
            .ToListAsync(cancellationToken);
        if (legacy.Count == 0)
            return;

        await using var transaction = await context.Database.BeginTransactionAsync(
            cancellationToken
        );
        foreach (HeroRanking old in legacy)
        {
            int rank = int.Parse(old.HeroId[^3..]);
            var playerHero = DemoPlayerHeroes.Single(hero => hero.Rank == rank);
            bool alreadyRepaired = await context.HeroRankings.AnyAsync(
                hero => hero.HeroId == playerHero.HeroId,
                cancellationToken
            );

            List<HeroStatisticValue> oldValues = await context
                .HeroStatisticValues.Where(value => value.HeroId == old.HeroId)
                .ToListAsync(cancellationToken);
            context.HeroStatisticValues.RemoveRange(oldValues);
            context.HeroRankings.Remove(old);
            await context.SaveChangesAsync(cancellationToken);

            if (alreadyRepaired)
                continue;

            context.HeroRankings.Add(
                new HeroRanking
                {
                    HeroId = playerHero.HeroId,
                    HeroName = playerHero.Name,
                    HeroClass = old.HeroClass,
                    PlayerId = demoPlayerId,
                    PlayerName = demoPlayerName,
                    AllTimeXp = old.AllTimeXp,
                    SeasonXp = old.SeasonXp,
                    WeekXp = old.WeekXp,
                    Level = playerHero.Level,
                    Runs = old.Runs,
                    WinRate = old.WinRate,
                    LastActivityAt = old.LastActivityAt,
                    CreatedAt = old.CreatedAt,
                    SeededAt = old.SeededAt,
                    IsPending = old.IsPending,
                    RankDelta = old.RankDelta,
                }
            );
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task SeedDevelopmentHeroesAsync(
        LeaderboardDbContext context,
        string demoPlayerId,
        string demoPlayerName,
        CancellationToken cancellationToken
    )
    {
        Dictionary<string, HeroRanking> existingHeroes =
            await context.HeroRankings.ToDictionaryAsync(hero => hero.HeroId, cancellationToken);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        var heroes = new List<HeroRanking>(DemoHeroCount);

        for (int rank = 1; rank <= DemoHeroCount; rank++)
        {
            DemoHero demo = DescribeDemoHero(rank);
            if (existingHeroes.Count == 0)
                heroes.Add(CreateDemoHero(demo, now, demoPlayerId, demoPlayerName));
            else if (existingHeroes.TryGetValue(demo.HeroId, out HeroRanking? existingHero))
                RepairDemoHero(existingHero, demo, demoPlayerId);
        }

        context.HeroRankings.AddRange(heroes);
        await context.SaveChangesAsync(cancellationToken);
    }

    private const int DemoHeroCount = 220;

    private static readonly string[] DemoNames =
    [
        "Aldric",
        "Brenna",
        "Corvin",
        "Dahlia",
        "Eamon",
        "Fenna",
        "Garrick",
        "Hestia",
    ];
    private static readonly string[] DemoClasses = ["warrior", "shaman", "mage"];

    private sealed record DemoHero(
        int Rank,
        string HeroId,
        string? PlayerHeroName,
        int WholePercent,
        double WinRate,
        long Xp,
        int Level
    );

    private static DemoHero DescribeDemoHero(int rank)
    {
        var playerHero = DemoPlayerHeroes.FirstOrDefault(hero => hero.Rank == rank);
        int wholePercent = rank == 7 ? 64 : 20 + rank * 29 % 60;
        int tenth = rank == 7 ? 2 : 1 + rank * 17 % 9;
        long xp = 1_500_000 - (rank - 1) * 6_500 + (rank * 7919) % 3000;
        return new DemoHero(
            rank,
            playerHero.HeroId ?? $"demo-hero-{rank:000}",
            playerHero.Name,
            wholePercent,
            (10 * wholePercent + tenth) / 1000.0,
            xp,
            playerHero.Level > 0 ? playerHero.Level : 1 + (int)(xp / HeroRanking.XpPerLevel)
        );
    }

    private static void RepairDemoHero(HeroRanking existing, DemoHero demo, string demoPlayerId)
    {
        // Earlier development data stored the demo Keycloak subject as owner.
        if (
            demo.PlayerHeroName is not null
            && existing.PlayerId == "00000000-0000-0000-0000-000000000010"
        )
            existing.PlayerId = demoPlayerId;
        if (Math.Abs(existing.WinRate - demo.WholePercent / 100.0) < 1e-9)
            existing.WinRate = demo.WinRate;
        if (demo.Level > 60 && existing.Level == 60 && existing.AllTimeXp == demo.Xp)
            existing.Level = demo.Level;
    }

    private static HeroRanking CreateDemoHero(
        DemoHero demo,
        DateTimeOffset now,
        string demoPlayerId,
        string demoPlayerName
    )
    {
        int rank = demo.Rank;
        bool inSeason = rank != 210 && rank % 11 is not (1 or 4 or 6 or 9 or 10);
        DateTimeOffset? lastActivity = DemoLastActivity(rank, inSeason, now);
        double seasonShare = rank == 7 ? 0.7 : 0.25 + (rank * 37 % 50) / 100.0;
        long? seasonXp = inSeason ? (long)Math.Round(demo.Xp * seasonShare) : null;
        long? weekXp =
            seasonXp is { } season && lastActivity > now.AddDays(-7)
                ? (long)Math.Round(season * (0.05 + rank * 53 % 20 / 100.0))
                : null;
        string name = DemoNames[rank % DemoNames.Length];
        (string? playerId, string? playerName) = rank switch
        {
            9 or 73 or 150 => (null, null),
            7 or 58 or 210 => (demoPlayerId, demoPlayerName),
            _ => ($"demo-player-{rank % 70:000}", name),
        };

        return new HeroRanking
        {
            HeroId = demo.HeroId,
            HeroName = demo.PlayerHeroName ?? $"{name} of the Lantern",
            HeroClass = rank switch
            {
                7 => "warrior",
                58 => "shaman",
                210 => "mage",
                _ => DemoClasses[(rank * 7 + 1) % DemoClasses.Length],
            },
            PlayerId = playerId,
            PlayerName = playerName,
            AllTimeXp = demo.Xp,
            SeasonXp = seasonXp,
            WeekXp = weekXp,
            Level = demo.Level,
            Runs = rank == 199 ? 0 : 30 + rank * 13 % 170,
            WinRate = demo.WinRate,
            LastActivityAt = lastActivity,
            CreatedAt = now.AddDays(-(inSeason ? 40 + rank % 60 : 200 + rank)),
            SeededAt = now,
            IsPending = rank == 7 || rank % 29 == 4,
            RankDelta = DemoRankDelta(rank),
        };
    }

    private static DateTimeOffset? DemoLastActivity(int rank, bool inSeason, DateTimeOffset now)
    {
        if (rank == 199)
            return null;
        return inSeason
            ? now.AddMinutes(-((rank * 7919 % (13 * 24 * 60)) + 1))
            : now.AddDays(-(35 + rank * 13 % 120));
    }

    private static int? DemoRankDelta(int rank)
    {
        if (rank == 7)
            return 3;
        return rank % 13 == 0 ? null : rank * 31 % 13 - 7;
    }

    private static async Task SeedDevelopmentStatisticsAsync(
        LeaderboardDbContext context,
        IReadOnlyCollection<HeroRanking> heroes,
        CancellationToken cancellationToken
    )
    {
        var existing = (
            await context
                .HeroStatisticValues.AsNoTracking()
                .Select(value => new { value.HeroId, value.Key })
                .ToListAsync(cancellationToken)
        )
            .Select(value => (value.HeroId, value.Key))
            .ToHashSet();

        var missing = heroes
            .SelectMany(StatisticValues)
            .Where(value => !existing.Contains((value.HeroId, value.Key)))
            .ToList();
        if (missing.Count == 0)
            return;

        context.HeroStatisticValues.AddRange(missing);
        await context.SaveChangesAsync(cancellationToken);
    }

    private static IEnumerable<HeroStatisticValue> StatisticValues(HeroRanking hero)
    {
        long wins = (long)Math.Floor(hero.Runs * hero.WinRate);
        (string Key, long Value)[] values =
        [
            ("games_played", hero.Runs),
            ("games_completed", hero.Runs),
            ("lobbies_joined", hero.Runs),
            ("dungeons_started", hero.Runs),
            ("dungeons_completed", wins),
            ("rooms_explored", hero.Runs * 8L),
            ("chests_opened", hero.Runs * 2L),
            ("combats_fought", hero.Runs * 5L),
            ("combats_won", wins * 5),
            ("actions_performed", hero.Runs * 25L),
            ("consumables_used", hero.Runs),
            ("rewards_earned", wins * 2),
            ("items_consumed", hero.Runs),
            ("purchases_made", hero.Runs / 3),
            ("equipment_changes", hero.Runs / 2),
        ];
        return values.Select(value => new HeroStatisticValue
        {
            HeroId = hero.HeroId,
            Key = value.Key,
            Value = value.Value,
            Origin = HeroStatisticValue.DevelopmentSeedOrigin,
        });
    }
}
