using System.Net;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Application.Ports;
using Leaderboard.Test.Integration;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;

namespace Leaderboard.Test.HeroRanking;

/// <summary>The names and defaults of the paging parameters are part of the public API.</summary>
public sealed class HeroRankingPagingEndpointTests : IAsyncLifetime
{
    private readonly Mock<IHeroRankingQueries> queries = new();
    private TestDatabase database = null!;
    private LeaderboardWebApplicationFactory factory = null!;

    public async ValueTask InitializeAsync()
    {
        database = await TestDatabase.CreateAsync($"leaderboard_test_paging_{Guid.NewGuid():N}");
        factory = new LeaderboardWebApplicationFactory(database.ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        await factory.DisposeAsync();
        await database.DisposeAsync();
    }

    [Theory]
    [InlineData("", 1, 50)]
    [InlineData("?page=3&pageSize=20", 3, 20)]
    public async Task GetHeroes_ReadsThePageFromTheQueryString(string query, int page, int pageSize)
    {
        using HttpResponseMessage response = await GetHeroesAsync(query);

        Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());
        queries.Verify(
            port =>
                port.GetPageAsync(
                    It.Is<HeroRankingRequest>(asked =>
                        asked.Page == page && asked.PageSize == pageSize
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData("?page=0")]
    [InlineData("?page=first")]
    [InlineData("?pageSize=101")]
    public async Task GetHeroes_InvalidPage_ReturnsBadRequest(string query)
    {
        using HttpResponseMessage response = await GetHeroesAsync(query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        queries.VerifyNoOtherCalls();
    }

    private async Task<HttpResponseMessage> GetHeroesAsync(string query)
    {
        var identities = new Mock<IPlayerIdentityClient>();
        identities
            .Setup(client => client.ResolveAsync("subject", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PlayerIdentity(true, null));
        await using var app = factory.WithWebHostBuilder(host =>
            host.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHeroRankingQueries>();
                services.AddSingleton(queries.Object);
                services.RemoveAll<IPlayerIdentityClient>();
                services.AddSingleton(identities.Object);
            })
        );
        using HttpClient client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", "subject");
        return await client.GetAsync(
            "/api/leaderboard/v1/heroes" + query,
            TestContext.Current.CancellationToken
        );
    }
}
