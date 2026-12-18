using Grpc.Core;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Contracts.V1;
using Leaderboard.Presentation.Grpc.Services;
using Moq;

namespace Leaderboard.Test.Presentation;

public class LeaderboardRankGrpcServiceTests
{
    private readonly Mock<IHeroRankingQueries> queries = new();
    private readonly Guid hero = Guid.NewGuid();

    [Fact]
    public async Task A_ranked_hero_answers_its_position_and_the_size_of_the_ranking()
    {
        queries
            .Setup(q => q.GetRankPositionAsync(hero.ToString("D"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HeroRankPosition(7, 120));

        var reply = await Service().GetHeroRank(Request(hero.ToString("D")), Context());

        Assert.True(reply.Ranked);
        Assert.Equal(7, reply.Rank);
        Assert.Equal(120, reply.RankedHeroes);
    }

    [Fact]
    public async Task An_unranked_hero_is_an_answer_not_an_error()
    {
        queries
            .Setup(q => q.GetRankPositionAsync(hero.ToString("D"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HeroRankPosition(null, 120));

        var reply = await Service().GetHeroRank(Request(hero.ToString("D")), Context());

        Assert.False(reply.Ranked);
        Assert.Equal(0, reply.Rank);
        Assert.Equal(120, reply.RankedHeroes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("0194A7C0B1E24F6A8C3D5E7F90123456")]
    public async Task A_malformed_hero_id_is_refused_before_any_read(string heroId)
    {
        var failure = await Assert.ThrowsAsync<RpcException>(() =>
            Service().GetHeroRank(Request(heroId), Context())
        );

        Assert.Equal(StatusCode.InvalidArgument, failure.StatusCode);
        queries.VerifyNoOtherCalls();
    }

    private LeaderboardRankGrpcService Service() => new(queries.Object);

    private static GetHeroRankRequest Request(string heroId) => new() { HeroId = heroId };

    private static ServerCallContext Context() => TestServerCallContext.Create();
}
