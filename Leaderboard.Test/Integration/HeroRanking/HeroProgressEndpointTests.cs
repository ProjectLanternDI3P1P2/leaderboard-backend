using System.Net;
using System.Text.Json;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class HeroProgressEndpointTests : IAsyncLifetime
{
    private const string Route = "/api/leaderboard/v1/heroes/progress";
    private const string HeroId = "1f1e7721-e9bc-4ac4-a53c-86952e8a889f";
    private TestDatabase database = null!;
    private LeaderboardWebApplicationFactory factory = null!;

    public async ValueTask InitializeAsync()
    {
        database = await TestDatabase.CreateAsync($"leaderboard_test_progress_{Guid.NewGuid():N}");
        factory = new LeaderboardWebApplicationFactory(database.ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        await factory.DisposeAsync();
        await database.DisposeAsync();
    }

    [Fact]
    public async Task GetHeroProgress_SeveralHeroes_ReturnsTheLatestCreditsInTheOrderAsked()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var veteran = Guid.Parse(HeroId);
        var newcomer = Guid.NewGuid();
        var legacy = Guid.NewGuid();
        var other = Guid.NewGuid();
        var lastCombat = Guid.NewGuid();
        var otherCombat = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
            db.HeroXpAwards.AddRange(
                Award(veteran, lastCombat, 118, 1_340),
                Award(veteran, Guid.NewGuid(), 1_222, 1_222),
                Award(veteran, null, 50_000, 90_000),
                Award(legacy, null, 700, 700),
                Award(other, otherCombat, 1_000, 1_000)
            );
            await db.SaveChangesAsync(token);
        }

        // Act
        using var response = await Client()
            .GetAsync(
                $"{Route}?heroId={newcomer}&heroId={HeroId.ToUpperInvariant()}&heroId={legacy}"
                    + $"&heroId={HeroId}&heroId={other}",
                token
            );

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        string expected = $$"""
            [
              {"heroId":"{{newcomer}}","level":1,"xpIntoLevel":0,"xpForNextLevel":1000,"lastCombatId":null,"lastCombatXp":null},
              {"heroId":"{{HeroId}}","level":2,"xpIntoLevel":340,"xpForNextLevel":2200,"lastCombatId":"{{lastCombat}}","lastCombatXp":118},
              {"heroId":"{{legacy}}","level":1,"xpIntoLevel":0,"xpForNextLevel":1000,"lastCombatId":null,"lastCombatXp":null},
              {"heroId":"{{other}}","level":2,"xpIntoLevel":0,"xpForNextLevel":2200,"lastCombatId":"{{otherCombat}}","lastCombatXp":1000}
            ]
            """;
        using var expectedJson = JsonDocument.Parse(expected);
        using var actualJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        Assert.True(
            JsonElement.DeepEquals(expectedJson.RootElement, actualJson.RootElement),
            actualJson.RootElement.GetRawText()
        );
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("?heroId=" + HeroId + "&runId=00000000-0000-0000-0000-000000000000", 1)]
    [InlineData("?heroId=", 1)]
    [InlineData("?heroId=not-a-guid", 1)]
    [InlineData("?heroId=" + HeroId + "&heroId=not-a-guid", 1)]
    [InlineData("?heroId=00000000-0000-0000-0000-000000000000", 1)]
    [InlineData("?heroId=" + HeroId, 11)]
    public async Task GetHeroProgress_InvalidHeroIds_ReturnsBadRequest(string query, int count)
    {
        string repeated = query + string.Concat(Enumerable.Repeat("&heroId=" + HeroId, count - 1));

        using var response = await Client()
            .GetAsync(Route + repeated, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetHeroProgress_TenHeroIds_IsAccepted()
    {
        string query = string.Join('&', Enumerable.Repeat("heroId=" + HeroId, 10));

        using var response = await Client()
            .GetAsync($"{Route}?{query}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("?heroId=" + HeroId)]
    [InlineData("?heroId=not-a-guid")]
    public async Task GetHeroProgress_WithoutIdentity_ReturnsUnauthorized(string query)
    {
        using var response = await factory
            .CreateClient()
            .GetAsync(Route + query, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetHeroProgress_RunFilterCountsOnlyThatRunsCombatCredits()
    {
        var token = TestContext.Current.CancellationToken;
        var hero = Guid.Parse(HeroId);
        var run = Guid.NewGuid();
        var first = Award(hero, Guid.NewGuid(), 200, 200);
        var second = Award(hero, Guid.NewGuid(), 90, 290);
        var legacy = Award(hero, null, 8000, 8000);
        first.RunId = second.RunId = legacy.RunId = run;
        var later = Award(hero, Guid.NewGuid(), 1000, 1290);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
            db.HeroXpAwards.AddRange(first, second, legacy, later);
            await db.SaveChangesAsync(token);
        }
        using var response = await Client().GetAsync($"{Route}?heroId={hero}&runId={run}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var progress = body.RootElement[0];
        Assert.Equal(290, progress.GetProperty("runXp").GetInt64());
        Assert.Equal(2, progress.GetProperty("level").GetInt32());
        var credited = progress
            .GetProperty("runCombatIds")
            .EnumerateArray()
            .Select(e => e.GetGuid())
            .ToHashSet();
        Assert.True(credited.SetEquals([first.CombatId!.Value, second.CombatId!.Value]));
        var settled = progress
            .GetProperty("runSettledCombatIds")
            .EnumerateArray()
            .Select(e => e.GetGuid())
            .ToHashSet();
        Assert.True(settled.SetEquals(credited));
    }

    [Fact]
    public async Task GetHeroProgress_ConfirmedExclusionSettlesWithoutInventingAnAward()
    {
        var token = TestContext.Current.CancellationToken;
        var hero = Guid.Parse(HeroId);
        var run = Guid.NewGuid();
        var combat = Guid.NewGuid();
        var otherCombat = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LeaderboardDbContext>();
            foreach (var id in new[] { combat, otherCombat })
            {
                db.CombatXpReceipts.Add(
                    new CombatXpReceipt
                    {
                        CombatId = id,
                        RunId = id == combat ? run : Guid.NewGuid(),
                        SourceMessageId = Guid.NewGuid(),
                        DungeonMessageId = Guid.NewGuid(),
                        SessionId = Guid.NewGuid(),
                        DungeonLevel = 1,
                        Floor = 1,
                        FormulaVersion = 1,
                        SchemaVersion = 1,
                        Amount = 118,
                        OccurredAt = DateTimeOffset.UnixEpoch,
                        ReceivedAt = DateTimeOffset.UnixEpoch,
                    }
                );
                db.CombatXpDecisions.Add(
                    new CombatXpDecision
                    {
                        CombatId = id,
                        HeroId = hero,
                        PlayerId = Guid.NewGuid(),
                        CheckedAt = DateTimeOffset.UnixEpoch,
                        Eligible = false,
                    }
                );
            }
            await db.SaveChangesAsync(token);
        }
        using var response = await Client().GetAsync($"{Route}?heroId={hero}&runId={run}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var progress = body.RootElement[0];
        Assert.Equal(0, progress.GetProperty("runXp").GetInt64());
        Assert.Equal(0, progress.GetProperty("runCombatIds").GetArrayLength());
        Assert.Equal(
            combat,
            Assert.Single(progress.GetProperty("runSettledCombatIds").EnumerateArray()).GetGuid()
        );
    }

    private HttpClient Client()
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", "keycloak-subject");
        return client;
    }

    private static HeroXpAward Award(Guid heroId, Guid? combatId, long amount, long total) =>
        new()
        {
            Id = Guid.NewGuid(),
            HeroId = heroId,
            PlayerId = Guid.NewGuid(),
            CombatId = combatId,
            RunId = Guid.NewGuid(),
            SessionId = Guid.NewGuid(),
            SourceMessageId = Guid.NewGuid(),
            Amount = amount,
            TotalXpAfter = total,
            OccurredAt = DateTimeOffset.UnixEpoch,
        };
}
