using System.Net;
using System.Net.Http.Json;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Application.Ports;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class StatisticsExplorerTests
{
    private static readonly Guid Player = Guid.Parse(Ari);
    private static readonly Guid Hero = Guid.NewGuid();

    [Fact]
    public async Task Before_publication_active_targets_have_unknown_progress_and_no_fictitious_grants()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        await using var factory = new LeaderboardWebApplicationFactory(
            db.Database.GetConnectionString()!
        );
        var ownership = new Mock<IPlayerHeroOwnershipClient>(MockBehavior.Strict);
        ownership
            .Setup(client => client.CheckAsync("subject", Hero, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HeroAccess(HeroOwnership.Owned, "mage"));
        var identity = new Mock<IPlayerIdentityClient>(MockBehavior.Strict);
        identity
            .Setup(client => client.ResolveAsync("subject", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PlayerIdentity(true, Player));
        await using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(ownership.Object);
                services.AddSingleton(identity.Object);
            })
        );
        using var client = app.CreateClient();
        string root = $"/api/leaderboard/v1/players/me/heroes/{Hero:D}";
        using var anonymous = await client.GetAsync($"{root}/statistics/explorer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        const string accountPath = "/api/leaderboard/v1/players/me/achievements";
        using var anonymousAccount = await client.GetAsync(accountPath, token);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousAccount.StatusCode);
        client.DefaultRequestHeaders.Add("X-User-Id", "subject");
        using var account = await client.GetAsync(accountPath, token);
        account.EnsureSuccessStatusCode();
        Assert.True(account.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain("conditionFr", await account.Content.ReadAsStringAsync(token));
        var objectives = await account.Content.ReadFromJsonAsync<HeroAchievements>(token);
        Assert.NotNull(objectives);
        Assert.Null(objectives.AsOf);
        Assert.Equal(40, objectives.Items.Count);
        Assert.Equal(7, objectives.Items.Count(x => x.ClassProgress is { Length: 0 }));
        Assert.All(objectives.Items, item =>
        {
            Assert.Equal("player", item.Scope);
            Assert.Null(item.HeroClass);
            Assert.False(item.Complete);
            Assert.Null(item.Value);
            Assert.Null(item.GrantedAt);
            Assert.Null(item.UnlockRate);
        });
        using var response = await client.GetAsync($"{root}/statistics/explorer?locale=fr", token);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain("\"number\":", await response.Content.ReadAsStringAsync(token));
        var catalogue = await response.Content.ReadFromJsonAsync<StatisticsExplorer>(token);
        Assert.NotNull(catalogue);
        Assert.Equal(312, catalogue.Items.Count);
        Assert.Null(catalogue.AsOf);
        Assert.Equal("Published score", catalogue.Items.First().Label);
        Assert.All(catalogue.Items, item =>
        {
            Assert.Empty(item.Values);
            Assert.Equal(item.Category == 1 ? "unavailable" : "notRequested", item.Status);
        });

        using var targets = await client.GetAsync($"{root}/achievements", token);
        targets.EnsureSuccessStatusCode();
        Assert.True(targets.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain("conditionFr", await targets.Content.ReadAsStringAsync(token));
        var achievements = await targets.Content.ReadFromJsonAsync<HeroAchievements>(token);
        Assert.NotNull(achievements);
        Assert.Equal(44, achievements.Items.Count);
        Assert.Equal(8, achievements.Items.Count(a => a.HeroClass == "mage"));
        Assert.Equal(44, achievements.Items.Select(a => a.AchievementId).Distinct().Count());
        Assert.All(achievements.Items, item =>
        {
            Assert.True(item.Target > 0);
            Assert.False(item.Complete);
            Assert.Null(item.Value);
            Assert.Null(item.GrantedAt);
            Assert.Null(item.UnlockRate);
        });
    }

    [Fact]
    public async Task Every_family_is_readable_for_a_single_player_with_a_consistent_catalogue()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await harness.RawEventStore.AppendAsync(
            [
                XpAwarded(Ari, Hero.ToString(), 1000, Origin),
                XpAwarded(Bo, Guid.NewGuid().ToString(), 2500, Origin),
            ],
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(2, token);
        await using var db = harness.CreateDbContext();
        using var http = new HttpClient(new Profile(Hero))
        {
            BaseAddress = new Uri("https://player.test"),
        };
        var queries = new HeroRankingQueries(db, profiles: new PlayerHeroProfilesClient(http));

        var all = new List<ExplorerStatistic>();
        for (int category = 1; category <= StatisticsRequest.CategoryCount; category++)
        {
            var result = await queries.GetExplorerAsync(new(Player, Hero, category), token);
            Assert.Equal(Hero, result.HeroId);
            Assert.NotNull(result.AsOf);
            Assert.Equal(category, result.Category);
            Assert.Equal(312, result.Items.Count);
            Assert.Equal(
                ["score", "total-xp", "level", "win-rate", "last-activity"],
                result.Items.Take(5).Select(item => item.Key)
            );
            Assert.All(result.Items.Where(x => x.Category != category), item =>
            {
                Assert.Equal("notRequested", item.Status);
                Assert.Empty(item.Values);
            });
            var family = result.Items.Where(x => x.Category == category).ToList();
            Assert.NotEmpty(family);
            Assert.DoesNotContain(family, item => item.Status == "notRequested");
            all.AddRange(family);
        }
        Assert.Equal(312, all.Select(x => x.Key).Distinct().Count());
        Assert.Equal(292, all.Count(x => x.Scope == "hero"));
        Assert.Equal(14, all.Count(x => x.Scope == "account"));
        Assert.Equal(6, all.Count(x => x.Scope == "wallet"));
        ExplorerStatistic Metric(string key) => all.Single(item => item.Key == key);
        string Scalar(string key) => Assert.Single(Metric(key).Values).Value;
        Assert.Equal("Ranking", Metric("score").Family);
        Assert.Equal("Total XP", Metric("total-xp").Label);
        Assert.Equal("1000", Scalar("total-xp"));
        Assert.Contains(
            new StatisticReading("Total XP (1000 × 1)", "1000"),
            Metric("score_breakdown").Values
        );
        Assert.Contains(
            new StatisticReading("Dungeons won (0 × 50)", "0"),
            Metric("score_breakdown").Values
        );
        Assert.Equal("available", Metric("total-xp").Status);
        Assert.Equal("unavailable", Metric("win-rate").Status);
        Assert.EndsWith("+00:00", Scalar("last-activity"));
        foreach (
            var counter in new[]
            {
                "dungeons_started",
                "games_completed",
                "dungeons_completed",
                "runs_solo",
                "runs_in_party",
                "lobbies_joined",
            }
        )
        {
            Assert.Equal("available", Metric(counter).Status);
            Assert.Equal("0", Scalar(counter));
        }
        Assert.NotEmpty(Scalar("xp_into_level"));
        Assert.Equal(
            1m,
            decimal.Parse(
                Scalar("matchmaking_percentile"),
                System.Globalization.CultureInfo.InvariantCulture
            )
        );
        Assert.Equal("7", Scalar("account_sessions"));
        Assert.Equal("0", Scalar("account_ng_plus"));
        Assert.Equal("12", Scalar("account_max_level"));
        Assert.Equal("2", Scalar("active_heroes"));
        Assert.Equal("1000", Scalar("account_total_xp"));
        Assert.Equal(
            36,
            int.Parse(Scalar("achievements_unlocked")) + int.Parse(Scalar("achievements_remaining"))
        );
        Assert.NotEmpty(Metric("achievement_progress").Values);
    }

    [Theory]
    [InlineData("lost", "unavailable", true)]
    [InlineData("pending", "unavailable", false)]
    [InlineData("won", "available", false)]
    public async Task A_confirmed_absence_requires_the_relevant_run_evidence(
        string outcome,
        string firstVictory,
        bool confirmedNoVictory
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var start = EventFixtures.Load("run-started.json");
        start.OccurredAt = Timestamp.FromDateTimeOffset(Origin);
        var run = start.DungeonRunStarted;
        var actor = run.Participants[0];
        run.Participants.RemoveAt(1);
        await harness.RawEventStore.AppendAsync(
            [FromEnvelope(start, Origin), XpAwarded(actor.PlayerId, actor.HeroId, 10, Origin)],
            token
        );
        if (outcome != "pending")
        {
            var finishedAt = Origin.AddMinutes(2);
            var end = EventFixtures.Load($"run-ended-{outcome}.json");
            end.OccurredAt = Timestamp.FromDateTimeOffset(finishedAt);
            end.DungeonRunEnded.DungeonId = run.DungeonId;
            end.DungeonRunEnded.Participants.RemoveAt(1);
            await harness.RawEventStore.AppendAsync([FromEnvelope(end, finishedAt)], token);
        }
        await harness.StartAsync(token);
        await harness.RunAsync(2, token);
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);

        async Task<ExplorerStatistic> Read(int category, string key)
        {
            var request = new StatisticsRequest(
                Guid.Parse(actor.PlayerId),
                Guid.Parse(actor.HeroId),
                category
            );
            return (await queries.GetExplorerAsync(request, token)).Items.Single(item =>
                item.Key == key
            );
        }

        var victory = await Read(2, "first_win_at");
        Assert.Equal(firstVictory, victory.Status);
        Assert.Equal(confirmedNoVictory, victory.NotOccurred);
        Assert.Equal(firstVictory == "available" ? 1 : 0, victory.Values.Count);
        if (outcome != "pending")
        {
            var floors = await Read(2, "avg_final_floor");
            Assert.Equal(
                ["All outcomes", outcome == "won" ? "Victory" : "Defeat"],
                floors.Values.Select(value => value.Label).Order(StringComparer.Ordinal)
            );
            var party = Assert.Single((await Read(5, "wins_by_party_size")).Values);
            Assert.Equal(new StatisticReading("Solo", outcome == "won" ? "1" : "0"), party);
        }
        if (outcome == "won")
            Assert.Equal("All wins", Assert.Single((await Read(2, "fastest_win")).Values).Label);
        var difficulty = await Read(4, "highest_difficulty_won");
        Assert.Equal("unavailable", difficulty.Status);
        Assert.Equal(confirmedNoVictory, difficulty.NotOccurred);
        Assert.True((await Read(5, "party_win_rate")).NotOccurred);
        var combats = await Read(7, "combats_fought");
        Assert.Equal("unavailable", combats.Status);
        Assert.False(combats.NotOccurred);
        if (confirmedNoVictory)
        {
            var wins = await Read(2, "dungeons_completed");
            Assert.Equal("available", wins.Status);
            Assert.Equal("0", Assert.Single(wins.Values).Value);
            Assert.True((await Read(3, "time_to_first_win")).NotOccurred);
            Assert.True((await Read(12, "fewest_steps_win")).NotOccurred);
            Assert.True((await Read(14, "wins_by_weapon")).NotOccurred);
        }
    }

    [Fact]
    public async Task Account_profile_is_ignored_when_the_hero_is_missing()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        using var http = new HttpClient(new Profile(Guid.NewGuid()))
        {
            BaseAddress = new Uri("https://player.test"),
        };
        var queries = new HeroRankingQueries(db, profiles: new PlayerHeroProfilesClient(http));
        var result = await queries.GetExplorerAsync(new(Player, Hero, 16), token);
        Assert.All(result.Items.Where(x => x.Scope == "account"), item =>
            Assert.Equal("unavailable", item.Status)
        );
    }

    private sealed class Profile(Guid hero) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken token
        )
        {
            Assert.Equal(
                $"/api/player/v1/players/{Player:D}/public-profile",
                request.RequestUri!.AbsolutePath
            );
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(
                        new PublicPlayer(
                            Player,
                            "Ari",
                            "ari",
                            0,
                            [new(hero, "A", "mage", 3), new(Guid.NewGuid(), "B", "warrior", 12)],
                            new(7)
                        )
                    ),
                }
            );
        }
    }
}
