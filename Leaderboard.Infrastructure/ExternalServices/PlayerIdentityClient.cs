using Grpc.Core;
using Leaderboard.Application.Ports;
using Microsoft.Extensions.Options;
using Player.Contracts.V1;

namespace Leaderboard.Infrastructure.ExternalServices;

public sealed class PlayerIdentityClient(
    IOptions<PlayerGrpcOptions> options,
    PlayerIdentityService.PlayerIdentityServiceClient? client = null
) : IPlayerIdentityClient
{
    public async Task<PlayerIdentity> ResolveAsync(
        string externalUserId,
        CancellationToken cancellationToken
    )
    {
        if (client is null)
            return new PlayerIdentity(false, null);

        try
        {
            using var call = client.ResolvePlayerIdAsync(
                new ResolvePlayerIdRequest { ExternalUserId = externalUserId },
                deadline: DateTime.UtcNow.AddSeconds(options.Value.TimeoutSeconds),
                cancellationToken: cancellationToken
            );
            var reply = await call.ResponseAsync;
            return Guid.TryParse(reply.PlayerId, out var id) && id != Guid.Empty
                ? new PlayerIdentity(true, id)
                : new PlayerIdentity(false, null);
        }
        catch (RpcException exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new PlayerIdentity(exception.StatusCode == StatusCode.NotFound, null);
        }
    }
}
