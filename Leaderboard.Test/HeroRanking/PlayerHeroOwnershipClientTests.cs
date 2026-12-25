using System.Net;
using System.Net.Http.Json;
using Leaderboard.Application.Ports;
using Leaderboard.Infrastructure.ExternalServices;

namespace Leaderboard.Test.HeroRanking;

public sealed class PlayerHeroOwnershipClientTests
{
    [Fact]
    public async Task Looks_up_the_hero_for_the_trusted_gateway_identity()
    {
        Guid heroId = Guid.NewGuid();
        using var http = CreateClient(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(
                $"https://player.test/api/player/v1/me/heroes/{heroId:D}",
                request.RequestUri?.AbsoluteUri
            );
            Assert.Equal("keycloak-subject", Assert.Single(request.Headers.GetValues("X-User-Id")));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { id = heroId, classCode = "mage" }),
            };
        });

        var result = await new PlayerHeroOwnershipClient(http).CheckAsync(
            "keycloak-subject",
            heroId,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HeroOwnership.Owned, result.Ownership);
        Assert.Equal("mage", result.ClassCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, HeroOwnership.Denied)]
    [InlineData(HttpStatusCode.Forbidden, HeroOwnership.Denied)]
    [InlineData(HttpStatusCode.Unauthorized, HeroOwnership.Denied)]
    [InlineData(HttpStatusCode.Gone, HeroOwnership.Denied)]
    [InlineData(HttpStatusCode.Redirect, HeroOwnership.Unavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HeroOwnership.Unavailable)]
    public async Task Requires_positive_proof_to_confirm_ownership(
        HttpStatusCode statusCode,
        HeroOwnership expected
    )
    {
        using var http = CreateClient(_ => new HttpResponseMessage(statusCode));

        var result = await new PlayerHeroOwnershipClient(http).CheckAsync(
            "keycloak-subject",
            Guid.NewGuid(),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(expected, result.Ownership);
    }

    [Theory]
    [InlineData("{\"id\":\"e3a9d576-9d8a-4939-a3a6-f98891305937\"}")]
    [InlineData("not-json")]
    public async Task Treats_wrong_hero_or_unreadable_success_response_as_unavailable(string body)
    {
        using var http = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body),
        });

        var result = await new PlayerHeroOwnershipClient(http).CheckAsync(
            "keycloak-subject",
            Guid.Parse("1f1e7721-e9bc-4ac4-a53c-86952e8a889f"),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HeroOwnership.Unavailable, result.Ownership);
    }

    [Fact]
    public async Task Treats_a_connection_failure_as_unavailable()
    {
        using var http = CreateClient(_ => throw new HttpRequestException("Connection refused."));

        var result = await new PlayerHeroOwnershipClient(http).CheckAsync(
            "keycloak-subject",
            Guid.NewGuid(),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HeroOwnership.Unavailable, result.Ownership);
    }

    [Fact]
    public async Task Treats_a_missing_player_base_address_as_unavailable()
    {
        using var http = new HttpClient(
            new StubHandler(_ => throw new InvalidOperationException("Unexpected request."))
        );

        var result = await new PlayerHeroOwnershipClient(http).CheckAsync(
            "keycloak-subject",
            Guid.NewGuid(),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HeroOwnership.Unavailable, result.Ownership);
    }

    private static HttpClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new StubHandler(respond)) { BaseAddress = new Uri("https://player.test") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(respond(request));
    }
}
