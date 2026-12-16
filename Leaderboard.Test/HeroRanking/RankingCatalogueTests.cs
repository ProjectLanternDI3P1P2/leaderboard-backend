using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.Warehouse;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Leaderboard.Test.HeroRanking;

public sealed class RankingCatalogueTests
{
    [Fact]
    public void Sort_permissions_and_score_contributions_are_independent()
    {
        var catalogue = RankingCatalogue.Default;
        Assert.Equal(
            catalogue.Statistics.Count,
            catalogue.Statistics.DistinctBy(item => item.Key).Count()
        );
        Assert.Equal(
            ["score", "total-xp", "level", "win-rate", "last-activity", "dungeons_completed"],
            catalogue.Statistics.Where(item => item.Sortable).Select(item => item.Key)
        );
        Assert.False(RankingCatalogue.IsSortable("games_completed"));
        Assert.False(RankingCatalogue.IsSortable("unknown"));
        Assert.True(RankingCatalogue.IsSortable("level"));
        Assert.Equal(0, catalogue.Weight("level"));
        Assert.Equal(5, catalogue.Weight("bosses_killed"));
        Assert.Equal(2, catalogue.Weight("secondary_bosses_killed"));
        Assert.Equal(50, catalogue.Weight("dungeons_completed"));
        Assert.All(catalogue.Statistics.Where(item => !item.Counted), item =>
            Assert.Equal(1, item.Multiplier)
        );
        Assert.Equal(1, RankingCatalogue.Published(null).Weight("total-xp"));
        Assert.Equal(0, RankingCatalogue.Published(null).Weight("dungeons_completed"));
    }

    [Fact]
    public void Each_worker_scope_gets_one_consistent_configuration_and_can_read_saved_rules()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Ranking:Statistics:dungeons_completed:Multiplier"] = "100";
        config["Ranking:Statistics:games_completed:Counted"] = "true";
        using var services = new ServiceCollection().AddWarehouse(config).BuildServiceProvider();
        using var first = services.CreateScope();
        var original = first.ServiceProvider.GetRequiredService<RankingCatalogue>();
        config["Ranking:Statistics:dungeons_completed:Multiplier"] = "12";
        config["Ranking:Statistics:total-xp:Counted"] = "false";
        using var next = services.CreateScope();
        var changed = next.ServiceProvider.GetRequiredService<RankingCatalogue>();
        Assert.Same(original, first.ServiceProvider.GetRequiredService<RankingCatalogue>());
        Assert.Equal(1, original.Weight("games_completed"));
        Assert.Equal(100, original.Weight("dungeons_completed"));
        Assert.Equal(12, changed.Weight("dungeons_completed"));
        Assert.Equal(0, changed.Weight("total-xp"));
        Assert.Equal(original.Statistics, RankingCatalogue.Published(original.Rules).Statistics);
        Assert.Equal(changed.Rules, RankingCatalogue.Published(changed.Rules).Rules);
    }

    [Theory]
    [InlineData("unknown", 1)]
    [InlineData("score", 1)]
    [InlineData("rooms_explored", 1)]
    [InlineData("win-rate", 1)]
    [InlineData("last-activity", 1)]
    [InlineData("dungeons_completed", -1)]
    public void Refuse_invalid_score_rules(string key, int multiplier)
    {
        var overrides = new Dictionary<string, ScoreRule> { [key] = new(true, multiplier) };
        Assert.ThrowsAny<ArgumentException>(() => new RankingCatalogue(overrides));
    }
}
