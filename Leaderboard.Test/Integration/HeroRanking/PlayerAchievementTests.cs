using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class PlayerAchievementTests
{
    [Fact]
    public async Task Experience_across_two_heroes_grants_once_and_counts_one_account_in_rarity()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var first = Guid.NewGuid().ToString();
        var second = Guid.NewGuid().ToString();
        var xp = XpAwarded(Ari, first, 6000, Origin);
        await harness.RawEventStore.AppendAsync(
            [
                xp,
                XpAwarded(Ari, second, 5000, Origin),
                XpAwarded(Bo, Guid.NewGuid().ToString(), 5000, Origin),
            ],
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(2, token);
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        var account = await queries.GetPlayerAchievementsAsync(Guid.Parse(Ari), token);
        Assert.NotNull(account.AsOf);
        Assert.Equal(40, account.Items.Count);
        var grant = Assert.Single(account.Items, a => a.AchievementId == "ten_thousand_xp");
        Assert.Equal(11000L, grant.Value);
        Assert.Equal(0.5, grant.UnlockRate);
        Assert.NotNull(grant.GrantedAt);
        Assert.True(grant.Complete);
        Assert.All(
            account.Items.Where(i => i.StatKey.StartsWith("full_", StringComparison.Ordinal)),
            i =>
            {
                Assert.Null(i.Value);
                Assert.Null(i.GrantedAt);
            }
        );
        foreach (var hero in new[] { first, second })
        {
            var awards = (await queries.GetAchievementsAsync(hero, token)).Items;
            Assert.Null(Assert.Single(awards, i => i.AchievementId == "total-xp").GrantedAt);
        }
        var other = await queries.GetPlayerAchievementsAsync(Guid.Parse(Bo), token);
        var partial = Assert.Single(other.Items, i => i.AchievementId == grant.AchievementId);
        Assert.Equal(5000L, partial.Value);
        Assert.Null(partial.GrantedAt);
        Assert.True(partial.Complete);

        await harness.RawEventStore.AppendAsync([Redelivery(xp, Origin.AddMinutes(2))], token);
        await harness.StartAsync(token);
        await harness.RunAsync(2, token);
        var replay = await queries.GetPlayerAchievementsAsync(Guid.Parse(Ari), token);
        Assert.Equal(
            grant,
            Assert.Single(replay.Items, i => i.AchievementId == grant.AchievementId)
        );
        Assert.Equal(
            11000L,
            Assert.Single(replay.Items, i => i.AchievementId == "million_xp").Value
        );

        await db.Database.ExecuteSqlAsync(
            $"UPDATE warehouse_ranking_rules SET retired_at={Origin} WHERE achievement_id={grant.AchievementId}",
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(2, token);
        var retired = await queries.GetPlayerAchievementsAsync(Guid.Parse(Ari), token);
        var history = Assert.Single(retired.Items, i => i.AchievementId == grant.AchievementId);
        Assert.True(history.Retired);
        Assert.Equal(grant.GrantedAt, history.GrantedAt);
        Assert.Null(history.UnlockRate);
        var remaining = await queries.GetPlayerAchievementsAsync(Guid.Parse(Bo), token);
        Assert.DoesNotContain(remaining.Items, i => i.AchievementId == grant.AchievementId);

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO warehouse_ranking_rules(achievement_id,version,label,stat_key,target,scope,eligible_filter,required_streams,active_from)
            VALUES ({grant.AchievementId},2,'Revised','lifetime_xp',5000,'player','published_player',ARRAY['X01'],{Origin})
            """,
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(2, token);
        var revised = (await queries.GetPlayerAchievementsAsync(Guid.Parse(Bo), token)).Items;
        var current = Assert.Single(revised, i => i.AchievementId == grant.AchievementId);
        Assert.Equal(2, current.Version);
        Assert.Equal(1d, current.UnlockRate);
        var original = (await queries.GetPlayerAchievementsAsync(Guid.Parse(Ari), token)).Items;
        var kept = Assert.Single(original, i => i.AchievementId == grant.AchievementId);
        Assert.Equal(1, kept.Version);
        Assert.Equal(grant.GrantedAt, kept.GrantedAt);
        Assert.Null(kept.UnlockRate);
    }
}
