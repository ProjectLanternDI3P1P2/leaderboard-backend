using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using HeroRankingEntity = Leaderboard.Domain.Entities.HeroRanking;

namespace Leaderboard.Test.Integration.HeroRankings;

public sealed class DevelopmentHeroSeedingTests
{
    private const string DemoPlayerId = "00000000-0000-0000-0000-000000000001";
    private const string DemoWarriorId = "00000000-0000-0000-0000-000000000101";
    private const string DemoMageId = "00000000-0000-0000-0000-000000000103";

    [Theory]
    [InlineData("Development", null, false)]
    [InlineData("Development", "false", false)]
    [InlineData("Development", "true", true)]
    [InlineData("Production", "true", false)]
    public async Task Only_explicit_development_demo_mode_overrides_a_published_generation(
        string environmentName,
        string? setting,
        bool expectDemo
    )
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using TestDatabase database = await TestDatabase.CreateAsync(DatabaseName());
        await using ServiceProvider services = CreateServices(database.ConnectionString);
        await services.MigrateDevelopmentDatabaseAsync(token);
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
        var configuration = new ConfigurationBuilder();
        if (setting is not null)
            configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["DevelopmentSeed:UseDemoRanking"] = setting }
            );
        var queries = new HeroRankingQueries(
            context,
            environment: Mock.Of<IHostEnvironment>(env => env.EnvironmentName == environmentName),
            configuration: configuration.Build()
        );

        var now = DateTimeOffset.UtcNow;
        var rebuild = WarehouseRebuild.Request(now);
        rebuild.Start(now);
        rebuild.Complete(now);
        context.WarehouseRebuilds.Add(rebuild);
        var state = await context.WarehouseState.SingleAsync(token);
        state.ActiveGenerationId = rebuild.GenerationId;
        state.ActivatedAt = now;
        await context.SaveChangesAsync(token);

        var empty = await queries.GetPublicAsync(null, "all-time", null, "score", 1, 50, token);
        Assert.Equal(expectDemo ? 217 : 0, empty.TotalCount);
        Assert.Equal(expectDemo, await queries.GetDetailAsync(DemoWarriorId, token) is not null);

        // A hero can have real activity before earning any XP or points.
        context.HeroLobbyStatistics.Add(
            new HeroLobbyStatistic
            {
                GenerationId = rebuild.GenerationId,
                HeroId = DemoWarriorId,
                LobbiesJoined = 2,
            }
        );
        var hero = new HeroRankingSnapshot
        {
            GenerationId = rebuild.GenerationId,
            HeroId = DemoWarriorId,
            PlayerId = DemoPlayerId,
            HeroName = "Live warrior",
            FirstSeenAt = now,
            LastActivityAt = now,
        };
        context.HeroRankingSnapshots.Add(hero);
        await context.SaveChangesAsync(token);
        var stats = await queries.GetStatisticsAsync(DemoWarriorId, token);
        Assert.Equal(expectDemo, stats.IsDemo);
        if (expectDemo)
            Assert.Equal(15, stats.Statistics.Count);
        else
            Assert.Equal(
                2,
                Assert.Single(stats.Statistics, stat => stat.Key == "lobbies_joined").Value
            );

        hero.Score = 50;
        await context.SaveChangesAsync(token);
        var ranking = await queries.GetPublicAsync(null, "all-time", null, "score", 1, 50, token);
        var page = await queries.GetPageAsync(
            new HeroRankingRequest(DemoPlayerId, null, "all-time", null, "score", 1, 50),
            token
        );
        Assert.Equal(expectDemo ? 217 : 1, ranking.TotalCount);
        Assert.Equal(ranking.TotalCount, page.TotalCount);
        Assert.Equal(expectDemo ? 3 : 1, page.Me.Count);
        var detail = await queries.GetDetailAsync(DemoWarriorId, token);
        Assert.NotNull(detail);
        Assert.Equal(expectDemo ? "Aldric" : hero.HeroName, detail.HeroName);
        if (expectDemo)
        {
            var profile = (
                await queries.GetProfileAsync(new(DemoPlayerId, DemoWarriorId, null, 1), token)
            ).Profile!;
            Assert.True(profile.IsDemo);
            Assert.Equal(3, profile.Heroes.Count);
            Assert.Equal(20, profile.Runs.Count);
            Assert.Equal(detail.LastRuns, profile.Runs.Take(4));
            var other = (
                await queries.GetProfileAsync(new("demo-player-001", null, null, 1), token)
            ).Profile!;
            Assert.True(other.IsDemo);
            Assert.True(other.TotalCount > 20);
        }
        Assert.Equal(expectDemo, (await queries.GetStatisticsAsync(DemoWarriorId, token)).IsDemo);
    }

    [Fact]
    public async Task Development_startup_seeds_Player_hero_ids_and_statistics_once()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync(DatabaseName());
        await using ServiceProvider services = CreateServices(database.ConnectionString);
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        await services.MigrateDevelopmentDatabaseAsync(cancellationToken);
        await using (AsyncServiceScope initialScope = services.CreateAsyncScope())
        {
            LeaderboardDbContext initial =
                initialScope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
            var warrior = await initial.HeroRankings.SingleAsync(
                hero => hero.HeroId == DemoWarriorId,
                cancellationToken
            );
            Assert.Equal(0.642, warrior.WinRate);
            warrior.WinRate = 0.64;
            warrior.PlayerId = "00000000-0000-0000-0000-000000000010";
            var brenna = await initial.HeroRankings.SingleAsync(
                hero => hero.HeroId == "demo-hero-001",
                cancellationToken
            );
            Assert.Equal(61, brenna.Level);
            brenna.Level = 60;
            await initial.SaveChangesAsync(cancellationToken);
        }
        await services.MigrateDevelopmentDatabaseAsync(cancellationToken);

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        LeaderboardDbContext context =
            scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
        Assert.Equal(220, await context.HeroRankings.CountAsync(cancellationToken));
        Assert.Equal(
            3,
            await context.HeroRankings.CountAsync(
                hero => hero.PlayerId == DemoPlayerId,
                cancellationToken
            )
        );
        Assert.Equal(3300, await context.HeroStatisticValues.CountAsync(cancellationToken));
        var queries = new HeroRankingQueries(context);
        var ranking = await queries.GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            1,
            50,
            cancellationToken
        );
        Assert.Equal(217, ranking.TotalCount);
        const string deletedId = "demo-hero-009";
        Assert.DoesNotContain(ranking.Entries, hero => hero.HeroId == deletedId);
        Assert.Null(await queries.GetDetailAsync(deletedId, cancellationToken));
        Assert.Empty((await queries.GetStatisticsAsync(deletedId, cancellationToken)).Statistics);

        var brennaDetail = await new HeroRankingQueries(context).GetDetailAsync(
            "demo-hero-001",
            cancellationToken
        );
        Assert.NotNull(brennaDetail);
        Assert.Equal(61, brennaDetail.Level);
        Assert.Equal(1_919, brennaDetail.XpIntoLevel);
        var periods = await context.RankingPeriods.ToListAsync(cancellationToken);
        Assert.Equal(2, periods.Count(period => period.Kind == RankingPeriod.Week));
        Assert.Equal(2, periods.Count(period => period.Kind == RankingPeriod.Season));
        Assert.Single(periods, period => period.Kind == RankingPeriod.AllTime);
        var closedWeek = periods
            .Where(period => period.Kind == RankingPeriod.Week)
            .MinBy(period => period.StartsAt)!;
        var weeklyScores = await context
            .HeroPeriodScores.Where(score => score.PeriodId == closedWeek.Id)
            .ToListAsync(cancellationToken);
        Assert.NotEmpty(weeklyScores);
        Assert.All(weeklyScores, score =>
        {
            Assert.True(score.Xp > 0);
            Assert.InRange(
                score.LastActivityAt!.Value,
                closedWeek.StartsAt,
                closedWeek.EndsAt.AddTicks(-1)
            );
        });
        var weeklyRanking = await new HeroRankingQueries(context).GetPublicAsync(
            null,
            RankingPeriod.Week,
            null,
            "total-xp",
            1,
            50,
            cancellationToken
        );
        Assert.All(weeklyRanking.Entries, entry =>
            Assert.True(entry.IsNew || entry.RankDelta.HasValue)
        );
        Assert.Equal(
            0.642,
            await context
                .HeroRankings.Where(hero => hero.HeroId == DemoWarriorId)
                .Select(hero => hero.WinRate)
                .SingleAsync(cancellationToken)
        );
        Assert.False(
            await context.HeroRankings.AnyAsync(
                hero => hero.HeroId == "demo-hero-007",
                cancellationToken
            )
        );

        HeroRankingEntity? mage = await context.HeroRankings.SingleOrDefaultAsync(
            hero => hero.HeroId == DemoMageId,
            cancellationToken
        );
        Assert.NotNull(mage);
        Assert.Equal("Corvin", mage.HeroName);
        Assert.Equal(11, mage.Level);
        var statistics = await new HeroRankingQueries(context).GetStatisticsAsync(
            DemoMageId,
            cancellationToken
        );
        Assert.True(statistics.IsDemo);
        Assert.Equal(15, statistics.Statistics.Count);
    }

    [Fact]
    public async Task Development_startup_repairs_legacy_demo_hero_without_losing_its_rank()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync(DatabaseName());
        await using ServiceProvider services = CreateServices(database.ConnectionString);
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        await using (AsyncServiceScope scope = services.CreateAsyncScope())
        {
            LeaderboardDbContext context =
                scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
            context.HeroRankings.Add(
                new HeroRankingEntity
                {
                    HeroId = "demo-hero-007",
                    HeroName = "Old seed hero",
                    HeroClass = "warrior",
                    PlayerId = "me",
                    PlayerName = "Old seed player",
                    AllTimeXp = 123_456,
                    Level = 50,
                    Runs = 4,
                    WinRate = 0.5,
                    CreatedAt = DateTimeOffset.UtcNow.AddDays(-1),
                    SeededAt = DateTimeOffset.UtcNow,
                }
            );
            context.HeroStatisticValues.Add(
                new HeroStatisticValue
                {
                    HeroId = "demo-hero-007",
                    Key = "games_played",
                    Value = 4,
                    Origin = HeroStatisticValue.DevelopmentSeedOrigin,
                }
            );
            await context.SaveChangesAsync(cancellationToken);
        }

        await services.MigrateDevelopmentDatabaseAsync(cancellationToken);

        await using (AsyncServiceScope scope = services.CreateAsyncScope())
        {
            LeaderboardDbContext context =
                scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
            Assert.False(
                await context.HeroRankings.AnyAsync(
                    hero => hero.HeroId == "demo-hero-007",
                    cancellationToken
                )
            );
            Assert.False(
                await context.HeroStatisticValues.AnyAsync(
                    value => value.HeroId == "demo-hero-007",
                    cancellationToken
                )
            );
            HeroRankingEntity hero = await context.HeroRankings.SingleAsync(
                item => item.HeroId == DemoWarriorId,
                cancellationToken
            );
            Assert.Equal(DemoPlayerId, hero.PlayerId);
            Assert.Equal("Aldric", hero.HeroName);
            Assert.Equal(123_456, hero.AllTimeXp);
            Assert.Equal(0.5, hero.WinRate);
            Assert.Equal(
                15,
                await context.HeroStatisticValues.CountAsync(
                    value => value.HeroId == hero.HeroId,
                    cancellationToken
                )
            );
        }
    }

    private static string DatabaseName() => $"leaderboard_hero_seed_{Guid.NewGuid():N}";

    private static ServiceProvider CreateServices(string connectionString)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["DevelopmentSeed:PlayerId"] = DemoPlayerId,
                    ["DevelopmentSeed:PlayerName"] = "demo",
                }
            )
            .Build();
        return new ServiceCollection()
            .AddSingleton(configuration)
            .AddDbContext<LeaderboardDbContext>(options => options.UseNpgsql(connectionString))
            .BuildServiceProvider();
    }
}
