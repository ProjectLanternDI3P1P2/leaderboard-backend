using Grpc.Core;
using Grpc.Net.Client;
using Leaderboard.Contracts.V1;

namespace Leaderboard.Test.Integration.HeroRanking;

/// <summary>The rank service is mapped on the real host and answers over HTTP/2.</summary>
public sealed class LeaderboardRankGrpcIntegrationTests : IAsyncLifetime
{
    private TestDatabase database = null!;
    private LeaderboardWebApplicationFactory factory = null!;

    public async ValueTask InitializeAsync()
    {
        database = await TestDatabase.CreateAsync($"leaderboard_test_rank_{Guid.NewGuid():N}");
        factory = new LeaderboardWebApplicationFactory(database.ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        await factory.DisposeAsync();
        await database.DisposeAsync();
    }

    private LeaderboardRankService.LeaderboardRankServiceClient Client()
    {
        factory.CreateClient(); // starts the host
        var channel = GrpcChannel.ForAddress(
            factory.Server.BaseAddress,
            new GrpcChannelOptions { HttpHandler = factory.Server.CreateHandler() }
        );
        return new LeaderboardRankService.LeaderboardRankServiceClient(channel);
    }

    [Fact]
    public async Task A_hero_that_nobody_ranked_is_answered_as_unranked()
    {
        GetHeroRankReply reply = await Client()
            .GetHeroRankAsync(
                new GetHeroRankRequest { HeroId = Guid.NewGuid().ToString("D") },
                cancellationToken: TestContext.Current.CancellationToken
            );

        Assert.False(reply.Ranked);
        Assert.Equal(0, reply.Rank);
    }

    [Fact]
    public async Task A_malformed_hero_id_is_refused_with_invalid_argument()
    {
        var failure = await Assert.ThrowsAsync<RpcException>(async () =>
            await Client()
                .GetHeroRankAsync(
                    new GetHeroRankRequest { HeroId = "nope" },
                    cancellationToken: TestContext.Current.CancellationToken
                )
        );

        Assert.Equal(StatusCode.InvalidArgument, failure.StatusCode);
    }
}
