using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Test.Integration.Warehouse;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public class HeroRankPositionTests
{
    [Fact]
    public async Task Position_follows_the_public_order_and_counts_only_the_ranked()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();
        await harness.RawEventStore.AppendAsync(
            [
                XpAwarded(Ari, second.ToString(), 200, Origin),
                XpAwarded(Bo, first.ToString(), 900, Origin),
                XpAwarded(Ari, third.ToString(), 50, Origin),
            ],
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(5, token);
        var queries = new HeroRankingQueries(db);

        var best = await queries.GetRankPositionAsync(first.ToString(), token);
        var middle = await queries.GetRankPositionAsync(second.ToString(), token);
        var last = await queries.GetRankPositionAsync(third.ToString(), token);
        var unknown = await queries.GetRankPositionAsync(Guid.NewGuid().ToString(), token);

        Assert.Equal(1, best.Rank);
        Assert.Equal(2, middle.Rank);
        Assert.Equal(3, last.Rank);
        Assert.All([best, middle, last, unknown], position =>
            Assert.Equal(3, position.RankedHeroes)
        );
        Assert.Null(unknown.Rank);
    }

    [Fact]
    public async Task Position_before_any_generation_is_published_ranks_nobody()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await using var db = harness.CreateDbContext();

        var position = await new HeroRankingQueries(db).GetRankPositionAsync(
            Guid.NewGuid().ToString(),
            token
        );

        Assert.Null(position.Rank);
        Assert.Equal(0, position.RankedHeroes);
    }
}
