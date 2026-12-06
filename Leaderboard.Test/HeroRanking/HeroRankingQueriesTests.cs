using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Test.HeroRanking;

public sealed class HeroRankingQueriesTests
{
    [Fact]
    public async Task Public_ranking_pages_fifty_heroes_with_stable_ties_and_no_gaps()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using LeaderboardDbContext database = CreateDatabase();
        database.HeroRankings.AddRange(
            Enumerable
                .Range(1, 110)
                .Reverse()
                .Select(index => Hero($"hero-{index:000}", "warrior", "owner", 1000, null, null))
        );
        await database.SaveChangesAsync(cancellationToken);

        var queries = new HeroRankingQueries(database);
        var pages = new[]
        {
            await queries.GetPublicAsync(
                null,
                "all-time",
                null,
                "total-xp",
                1,
                50,
                cancellationToken
            ),
            await queries.GetPublicAsync(
                null,
                "all-time",
                null,
                "total-xp",
                2,
                50,
                cancellationToken
            ),
            await queries.GetPublicAsync(
                null,
                "all-time",
                null,
                "total-xp",
                3,
                50,
                cancellationToken
            ),
        };

        Assert.All(pages, page => Assert.Equal(110, page.TotalCount));
        Assert.Equal([50, 50, 10], pages.Select(page => page.Entries.Count));
        Assert.Equal(
            Enumerable.Range(1, 110).Select(index => $"hero-{index:000}"),
            pages.SelectMany(page => page.Entries).Select(hero => hero.HeroId)
        );
        Assert.Equal(
            Enumerable.Range(1, 110),
            pages.SelectMany(page => page.Entries).Select(hero => hero.Rank)
        );
        Assert.Equal([1, 2, 3], pages[0].Podium.Select(hero => hero.Rank));
        Assert.Equal(Enumerable.Range(1, 10), pages[0].Top.Select(hero => hero.Rank));
        Assert.Equal(1, pages[0].LeadersByClass[0].Entry?.Rank);
    }

    [Theory]
    [InlineData("level")]
    [InlineData("win-rate")]
    [InlineData("last-activity")]
    public async Task Public_ranking_calculates_positions_before_name_search_and_pagination(
        string sort
    )
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using LeaderboardDbContext database = CreateDatabase();
        var warrior = Hero("aster-warrior", "warrior", "other", 1000, 600, 10);
        var mage = Hero("aster-the-mage", "mage", "other", 300, 500, 20);
        var shadow = Hero("shadow", "mage", "other", 600, 400, 40);
        var moonlight = Hero("moonlight", "mage", "ASTERRA", 900, 300, 30);
        var outOfSeason = Hero("aster-out-of-season", "mage", "other", 1000, null, null);
        DateTimeOffset now = DateTimeOffset.UnixEpoch.AddDays(10);
        warrior.LastActivityAt = outOfSeason.LastActivityAt = now;
        moonlight.LastActivityAt = now.AddDays(-1);
        shadow.LastActivityAt = now.AddDays(-2);
        mage.LastActivityAt = now.AddDays(-3);
        warrior.WinRate = outOfSeason.WinRate = 1;
        moonlight.WinRate = 0.9;
        shadow.WinRate = 0.6;
        mage.WinRate = 0.4;
        database.HeroRankings.AddRange(warrior, mage, shadow, moonlight, outOfSeason);
        await database.SaveChangesAsync(cancellationToken);

        var queries = new HeroRankingQueries(database);
        var first = await queries.GetPublicAsync(
            "mage",
            "season",
            " Aster ",
            sort,
            1,
            1,
            cancellationToken
        );
        var second = await queries.GetPublicAsync(
            "mage",
            "season",
            " Aster ",
            sort,
            2,
            1,
            cancellationToken
        );

        Assert.Equal(2, first.TotalCount);
        Assert.Equal(2, second.TotalCount);
        var leader = Assert.Single(first.Entries);
        Assert.Equal("moonlight", leader.HeroId);
        Assert.Equal("ASTERRA", leader.PlayerId);
        Assert.Equal(300, leader.TotalXp);
        Assert.Equal(1, leader.Rank);
        var next = Assert.Single(second.Entries);
        Assert.Equal("aster-the-mage", next.HeroId);
        Assert.Equal(3, next.Rank);
        Assert.Equal([1, 3], first.Podium.Select(hero => hero.Rank));
        Assert.Equal(first.Podium, second.Podium);
        Assert.Equal(first.Podium, first.Top);
        var classLeader = Assert.Single(first.LeadersByClass, item => item.Entry is not null);
        Assert.Equal("mage", classLeader.HeroClass);
        Assert.Equal(leader, classLeader.Entry);
    }

    [Fact]
    public async Task Empty_public_ranking_returns_an_empty_page()
    {
        await using LeaderboardDbContext database = CreateDatabase();

        var result = await new HeroRankingQueries(database).GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            1,
            50,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.Entries);
    }

    [Fact]
    public async Task Ranking_reranks_the_selected_class_and_highlights_authenticated_player()
    {
        await using LeaderboardDbContext database = CreateDatabase();
        database.HeroRankings.AddRange(
            Hero("first", "warrior", "other", 300, 20, 10),
            Hero("second", "mage", "demo-sub", 200, 40, 5),
            Hero("third", "mage", "other", 100, null, null)
        );
        await database.SaveChangesAsync(TestContext.Current.CancellationToken);

        var queries = new HeroRankingQueries(database);
        var result = await queries.GetPageAsync(
            "demo-sub",
            "mage",
            "all-time",
            null,
            "level",
            1,
            10,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(2, result.TotalCount);
        Assert.Equal([1, 2], result.Entries.Select(entry => entry.Rank));
        Assert.Single(result.Me);
        Assert.Equal(1, result.Me[0].Rank);
        Assert.Equal("me", result.Me[0].PlayerId);
        Assert.Equal("second", result.Me[0].HeroId);

        var anotherAccount = await queries.GetPageAsync(
            "another-sub",
            "mage",
            "all-time",
            null,
            "level",
            1,
            10,
            TestContext.Current.CancellationToken
        );
        Assert.Empty(anotherAccount.Me);

        var season = await queries.GetPageAsync(
            "demo-sub",
            null,
            "season",
            null,
            "total-xp",
            1,
            10,
            TestContext.Current.CancellationToken
        );
        Assert.Equal(2, season.TotalCount);
        Assert.DoesNotContain(season.Entries, entry => entry.HeroId == "third");
    }

    [Fact]
    public async Task Public_ranking_and_hero_endpoints_read_the_same_backend_rows()
    {
        await using LeaderboardDbContext database = CreateDatabase();
        database.HeroRankings.Add(Hero("first", "warrior", "me", 300, 20, 10));
        database.HeroStatisticValues.Add(
            new HeroStatisticValue
            {
                HeroId = "first",
                Key = "games_played",
                Value = 99,
                Origin = HeroStatisticValue.DevelopmentSeedOrigin,
            }
        );
        await database.SaveChangesAsync(TestContext.Current.CancellationToken);

        var queries = new HeroRankingQueries(database);
        var publicRanking = await queries.GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            1,
            50,
            TestContext.Current.CancellationToken
        );
        var detail = await queries.GetDetailAsync("first", TestContext.Current.CancellationToken);
        var facts = await queries.GetFactsAsync("first", TestContext.Current.CancellationToken);
        var statistics = await queries.GetStatisticsAsync(
            "first",
            TestContext.Current.CancellationToken
        );

        Assert.Equal("first", Assert.Single(publicRanking.Top).HeroId);
        Assert.Equal("first", Assert.Single(publicRanking.Entries).HeroId);
        Assert.Equal("first", detail?.HeroId);
        Assert.Equal(300, facts?.XpFromFacts);
        Assert.Equal(99, statistics.Statistics.Single(item => item.Key == "games_played").Value);
        Assert.True(statistics.IsDemo);
    }

    private static LeaderboardDbContext CreateDatabase()
    {
        var options = new DbContextOptionsBuilder<LeaderboardDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new LeaderboardDbContext(options);
    }

    private static Leaderboard.Domain.Entities.HeroRanking Hero(
        string id,
        string heroClass,
        string playerId,
        long xp,
        long? seasonXp,
        long? weekXp
    ) =>
        new()
        {
            HeroId = id,
            HeroName = id,
            HeroClass = heroClass,
            PlayerId = playerId,
            PlayerName = playerId,
            AllTimeXp = xp,
            SeasonXp = seasonXp,
            WeekXp = weekXp,
            Level = (int)(xp / 100),
            Runs = 4,
            WinRate = 0.5,
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-10),
            SeededAt = DateTimeOffset.UtcNow,
            LastActivityAt = DateTimeOffset.UtcNow.AddDays(-1),
        };
}
