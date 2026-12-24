using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Test.HeroRanking;

public sealed class HeroRankingQueriesTests
{
    [Theory]
    [InlineData(1_499_999, 60, 24_999)]
    [InlineData(1_500_000, 61, 0)]
    [InlineData(1_501_919, 61, 1_919)]
    public async Task Hero_detail_reports_the_xp_earned_inside_the_current_level(
        long totalXp,
        int level,
        long levelXp
    )
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using LeaderboardDbContext database = CreateDatabase();
        var hero = Hero("brenna", "mage", "owner", totalXp, null, null);
        hero.Level = level;
        database.HeroRankings.Add(hero);
        await database.SaveChangesAsync(cancellationToken);

        var detail = await new HeroRankingQueries(database).GetDetailAsync(
            hero.HeroId,
            cancellationToken
        );

        Assert.NotNull(detail);
        Assert.Equal(level, detail.Level);
        Assert.Equal(levelXp, detail.XpIntoLevel);
        Assert.Equal(25_000, detail.XpForNextLevel);
    }

    [Theory]
    [InlineData("week", "mage", "total-xp", "aster", 1, 1, false)]
    [InlineData("week", null, "total-xp", "aster", 2, 0, false)]
    [InlineData("week", "mage", "win-rate", "aster", 3, -2, false)]
    [InlineData("week", "mage", "total-xp", "nova", 3, null, true)]
    [InlineData("season", "mage", "total-xp", "aster", 2, -1, false)]
    [InlineData("all-time", "mage", "total-xp", "aster", 3, -2, false)]
    public async Task Ranking_compares_the_selected_class_and_sort_before_search(
        string period,
        string? heroClass,
        string sort,
        string name,
        int rank,
        int? delta,
        bool isNew
    )
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using LeaderboardDbContext database = CreateDatabase();
        database.HeroRankings.AddRange(
            Hero("aster", "mage", "me", 700, null, null),
            Hero("shadow", "mage", "other", 900, null, null),
            Hero("nova", "mage", "other", 1200, null, null),
            Hero("ward", "warrior", "other", 1000, null, null)
        );
        DateTimeOffset today = DateTimeOffset.UtcNow;
        var week = TestPeriod("week", "current", today.AddDays(-1), today.AddDays(6));
        var previousWeek = TestPeriod("week", "previous", week.StartsAt.AddDays(-7), week.StartsAt);
        var season = TestPeriod("season", "current", today.AddDays(-30), today.AddDays(60));
        var previousSeason = TestPeriod(
            "season",
            "previous",
            season.StartsAt.AddDays(-90),
            season.StartsAt
        );
        var previousGlobal = TestPeriod(
            "all-time",
            "previous",
            DateTimeOffset.UnixEpoch,
            today.AddMinutes(-1)
        );
        database.RankingPeriods.AddRange(
            week,
            previousWeek,
            season,
            previousSeason,
            previousGlobal
        );
        database.HeroPeriodScores.AddRange(
            TestScore(week, "aster", 90, 0.3),
            TestScore(week, "shadow", 70, 0.9),
            TestScore(week, "nova", 60, 0.6),
            TestScore(week, "ward", 150),
            TestScore(previousWeek, "aster", 50, 0.95),
            TestScore(previousWeek, "shadow", 80, 0.2),
            TestScore(previousWeek, "ward", 50),
            TestScore(season, "aster", 300),
            TestScore(season, "shadow", 400),
            TestScore(previousSeason, "aster", 320),
            TestScore(previousSeason, "shadow", 200),
            TestScore(previousGlobal, "aster", 650),
            TestScore(previousGlobal, "shadow", 500)
        );
        await database.SaveChangesAsync(cancellationToken);

        var queries = new HeroRankingQueries(database);
        var result = await queries.GetPublicAsync(
            heroClass,
            period,
            name,
            sort,
            1,
            1,
            cancellationToken
        );
        var entry = Assert.Single(result.Entries);
        Assert.Equal(rank, entry.Rank);
        Assert.Equal(delta, entry.RankDelta);
        Assert.Equal(isNew, entry.IsNew);
        Assert.Equal(previousSeason.Id, result.Season.PreviousSeasonId);

        var authenticated = await queries.GetPageAsync(
            new HeroRankingRequest("me", heroClass, period, name, sort, 1, 1),
            cancellationToken
        );
        Assert.Equal(delta, Assert.Single(authenticated.Entries).RankDelta);
    }

    [Fact]
    public async Task Demo_values_use_the_catalogue_and_preserve_raw_xp()
    {
        var token = TestContext.Current.CancellationToken;
        await using var db = CreateDatabase();
        db.HeroRankings.Add(Hero("mira", "mage", "owner", 700, null, null));
        db.HeroStatisticValues.AddRange(
            new HeroStatisticValue
            {
                HeroId = "mira",
                Key = "dungeons_completed",
                Value = 1,
            },
            new HeroStatisticValue
            {
                HeroId = "mira",
                Key = "bosses_killed",
                Value = 2,
            },
            new HeroStatisticValue
            {
                HeroId = "mira",
                Key = "secondary_bosses_killed",
                Value = 3,
            },
            new HeroStatisticValue
            {
                HeroId = "mira",
                Key = "lobbies_joined",
                Value = 40,
            }
        );
        await db.SaveChangesAsync(token);
        var queries = new HeroRankingQueries(db);
        var result = await queries.GetPublicAsync(null, "all-time", null, "score", 1, 50, token);
        var row = Assert.Single(result.Entries);
        Assert.Equal(766, row.Score);
        Assert.Equal(700, row.TotalXp);
    }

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
        Assert.All(pages.SelectMany(page => page.Entries), entry =>
        {
            Assert.Null(entry.RankDelta);
            Assert.False(entry.IsNew);
        });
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
        Assert.Equal("ASTERRA", leader.PlayerName);
        Assert.Null(leader.PlayerId);
        Assert.Equal(300, leader.TotalXp);
        Assert.Equal(1, leader.Rank);
        var next = Assert.Single(second.Entries);
        Assert.Equal("aster-the-mage", next.HeroId);
        Assert.Equal(3, next.Rank);
        Assert.Equal([1, 3], first.Podium.Select(hero => hero.Rank));
        Assert.All(first.Podium, entry => Assert.Null(entry.PlayerId));
        Assert.All(first.Top, entry => Assert.Null(entry.PlayerId));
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
            new HeroRankingRequest("demo-sub", "mage", "all-time", null, "level", 1, 10),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(2, result.TotalCount);
        Assert.Equal([1, 2], result.Entries.Select(entry => entry.Rank));
        HeroRankingEntry mine = Assert.Single(result.Me);
        Assert.Equal(1, mine.Rank);
        Assert.Equal("me", mine.PlayerId);
        Assert.Equal("second", mine.HeroId);
        Assert.Equal(mine, result.Entries[0]);
        Assert.Null(result.Entries[1].PlayerId);

        var anotherAccount = await queries.GetPageAsync(
            new HeroRankingRequest("another-sub", "mage", "all-time", null, "level", 1, 10),
            TestContext.Current.CancellationToken
        );
        Assert.Empty(anotherAccount.Me);
        Assert.All(anotherAccount.Entries, entry => Assert.Null(entry.PlayerId));

        var unresolved = await queries.GetPageAsync(
            new HeroRankingRequest(null, "mage", "all-time", null, "level", 1, 10),
            TestContext.Current.CancellationToken
        );
        Assert.Empty(unresolved.Me);
        Assert.All(unresolved.Entries, entry => Assert.Null(entry.PlayerId));

        var season = await queries.GetPageAsync(
            new HeroRankingRequest("demo-sub", null, "season", null, "total-xp", 1, 10),
            TestContext.Current.CancellationToken
        );
        Assert.Equal(2, season.TotalCount);
        Assert.DoesNotContain(season.Entries, entry => entry.HeroId == "third");
    }

    [Fact]
    public async Task Personal_ranks_use_the_weighted_class_ranking_before_pagination()
    {
        var token = TestContext.Current.CancellationToken;
        await using var database = CreateDatabase();
        string playerId = Guid.NewGuid().ToString("D");
        database.HeroRankings.AddRange(
            Hero("ward", "warrior", "other", 400, null, null),
            Hero("rival", "mage", "other", 320, null, null),
            Hero("aster", "mage", playerId, 300, null, null),
            Hero("mira", "mage", playerId, 100, null, null)
        );
        // Only Aster has completed a dungeon. Disable the fixture's legacy win estimate.
        foreach (var hero in database.HeroRankings.Local)
        {
            hero.Runs = 0;
        }
        database.HeroStatisticValues.Add(
            new HeroStatisticValue
            {
                HeroId = "aster",
                Key = "dungeons_completed",
                Value = 1,
            }
        );
        await database.SaveChangesAsync(token);

        var queries = new HeroRankingQueries(database);
        Task<HeroRankingPage> Rank(string? owner, string? heroClass) =>
            queries.GetPageAsync(
                new HeroRankingRequest(owner, heroClass, "all-time", null, "score", 1, 1),
                token
            );

        var overall = await Rank(playerId, null);
        Assert.Equal(4, overall.TotalCount);
        Assert.Equal([2, 4], overall.Me.Select(entry => entry.Rank));

        var mages = await Rank(playerId, "mage");
        Assert.Equal(3, mages.TotalCount);
        Assert.Equal(
            [("aster", 1, 350L), ("mira", 3, 100L)],
            mages.Me.Select(entry => (entry.HeroId, entry.Rank, entry.Score))
        );
        Assert.All(mages.Me, entry => Assert.Equal("me", entry.PlayerId));
        Assert.Equal(mages.Me[0], Assert.Single(mages.Entries));

        var shamans = await Rank(playerId, "shaman");
        Assert.Equal(0, shamans.TotalCount);
        Assert.Empty(shamans.Entries);
        Assert.Empty(shamans.Me);

        var unregistered = await Rank(null, "mage");
        Assert.Empty(unregistered.Me);
        Assert.Equal("aster", Assert.Single(unregistered.Entries).HeroId);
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
        var statistics = await queries.GetStatisticsAsync(
            "first",
            TestContext.Current.CancellationToken
        );

        Assert.Equal("first", Assert.Single(publicRanking.Top).HeroId);
        Assert.Equal("first", Assert.Single(publicRanking.Entries).HeroId);
        Assert.Equal("first", detail?.HeroId);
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

    private static RankingPeriod TestPeriod(
        string kind,
        string label,
        DateTimeOffset start,
        DateTimeOffset end
    ) =>
        new()
        {
            Id = $"demo-{kind}-{label}",
            Kind = kind,
            Label = label,
            StartsAt = start,
            EndsAt = end,
        };

    private static HeroPeriodScore TestScore(
        RankingPeriod period,
        string heroId,
        long xp,
        double rate = 0.5
    ) =>
        new()
        {
            PeriodId = period.Id,
            HeroId = heroId,
            HeroClass = heroId == "ward" ? "warrior" : "mage",
            Xp = xp,
            Level = 1,
            Runs = 20,
            WinRate = rate,
        };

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
