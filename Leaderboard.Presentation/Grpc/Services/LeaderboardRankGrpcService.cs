using Grpc.Core;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Contracts.V1;

namespace Leaderboard.Presentation.Grpc.Services;

/// <summary>
/// Internal gRPC surface used by Player to match heroes of a similar rank. It carries no user
/// identity: the port is reachable inside the cluster only, like the other services' gRPC ports.
/// </summary>
public sealed class LeaderboardRankGrpcService(IHeroRankingQueries queries)
    : LeaderboardRankService.LeaderboardRankServiceBase
{
    public override async Task<GetHeroRankReply> GetHeroRank(
        GetHeroRankRequest request,
        ServerCallContext context
    )
    {
        if (!Guid.TryParseExact(request.HeroId, "D", out Guid heroId) || heroId == Guid.Empty)
        {
            throw new RpcException(
                new Status(StatusCode.InvalidArgument, "hero_id must be a canonical UUID.")
            );
        }

        HeroRankPosition position = await queries.GetRankPositionAsync(
            heroId.ToString("D"),
            context.CancellationToken
        );
        return new GetHeroRankReply
        {
            Ranked = position.Rank is not null,
            Rank = position.Rank ?? 0,
            RankedHeroes = position.RankedHeroes,
        };
    }
}
