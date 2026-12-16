using Grpc.Core;
using Leaderboard.Application.Ports;
using Leaderboard.Infrastructure.ExternalServices;
using Microsoft.Extensions.Options;
using Moq;
using Player.Contracts.V1;

namespace Leaderboard.Test.HeroRanking;

public sealed class PlayerIdentityClientTests
{
    private const string ExternalUserId = "test-subject";
    private const string PlayerId = "05ebe3fc-2d97-412e-af53-8bed75307e2c";

    [Theory]
    [InlineData(PlayerId, true)]
    [InlineData("", false)]
    [InlineData("invalid", false)]
    [InlineData("00000000-0000-0000-0000-000000000000", false)]
    public async Task Only_a_valid_internal_player_id_can_own_rankings(string id, bool valid)
    {
        var token = TestContext.Current.CancellationToken;
        var client = CreateClient(
            Task.FromResult(new ResolvePlayerIdReply { PlayerId = id }),
            token
        );

        var identity = await client.ResolveAsync(ExternalUserId, token);

        Assert.Equal(new PlayerIdentity(valid, valid ? Guid.Parse(id) : null), identity);
    }

    [Theory]
    [InlineData(StatusCode.NotFound, true)]
    [InlineData(StatusCode.Unavailable, false)]
    [InlineData(StatusCode.DeadlineExceeded, false)]
    public async Task Only_a_missing_player_is_a_successful_empty_lookup(
        StatusCode status,
        bool available
    )
    {
        var token = TestContext.Current.CancellationToken;
        var client = CreateClient(Failure(status), token);

        Assert.Equal(
            new PlayerIdentity(available, null),
            await client.ResolveAsync(ExternalUserId, token)
        );
    }

    [Fact]
    public async Task Missing_endpoint_does_not_fall_back_to_the_external_subject()
    {
        var client = new PlayerIdentityClient(Options.Create(new PlayerGrpcOptions()));

        var result = await client.ResolveAsync(PlayerId, TestContext.Current.CancellationToken);

        Assert.Equal(new PlayerIdentity(false, null), result);
    }

    [Fact]
    public async Task Request_cancellation_is_propagated()
    {
        using var source = new CancellationTokenSource();
        var client = CreateClient(Failure(StatusCode.Cancelled), source.Token);
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.ResolveAsync(ExternalUserId, source.Token)
        );
    }

    private static Task<ResolvePlayerIdReply> Failure(StatusCode code) =>
        Task.FromException<ResolvePlayerIdReply>(
            new RpcException(new Status(code, "Lookup failed"))
        );

    private static PlayerIdentityClient CreateClient(
        Task<ResolvePlayerIdReply> response,
        CancellationToken token
    )
    {
        var grpc = new Mock<PlayerIdentityService.PlayerIdentityServiceClient>(MockBehavior.Strict);
        var options = new PlayerGrpcOptions { TimeoutSeconds = 12 };
        var earliest = DateTime.UtcNow.AddSeconds(options.TimeoutSeconds);
        grpc.Setup(service =>
                service.ResolvePlayerIdAsync(
                    It.Is<ResolvePlayerIdRequest>(request =>
                        request.ExternalUserId == ExternalUserId
                    ),
                    null,
                    It.Is<DateTime?>(deadline =>
                        deadline >= earliest
                        && deadline <= DateTime.UtcNow.AddSeconds(options.TimeoutSeconds)
                    ),
                    token
                )
            )
            .Returns(() =>
                new AsyncUnaryCall<ResolvePlayerIdReply>(
                    response,
                    Task.FromResult(new Metadata()),
                    () => Status.DefaultSuccess,
                    () => new Metadata(),
                    () => { }
                )
            );
        return new PlayerIdentityClient(Options.Create(options), grpc.Object);
    }
}
