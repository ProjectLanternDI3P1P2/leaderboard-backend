using Google.Protobuf.WellKnownTypes;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Infrastructure.ExternalServices;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class HybridVictoryTests
{
    [Fact]
    public async Task Mixed_party_unlocks_the_shaman_rule_but_only_personal_wins_count_per_player()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var shaman = new Hero(Ari, "shaman");
        var otherShaman = new Hero(Ari, "shaman");
        var knockedOut = new Hero(Ari, "mage");
        var pending = new Hero(Ari, "warrior");
        var warrior = new Hero(Bo, "warrior");
        var mage = new Hero(Cy, "mage");
        var defeated = new Hero(Guid.NewGuid().ToString(), "warrior");
        await harness.RawEventStore.AppendAsync(
            [
                Created(shaman),
                Created(otherShaman),
                Created(knockedOut),
                Created(pending),
                Created(warrior),
                Created(mage),
                Created(defeated),
                .. Run(1, RunOutcome.Won, [shaman, warrior, mage]),
                .. Run(3, RunOutcome.Won, [otherShaman]),
                .. Run(5, RunOutcome.Won, [knockedOut, warrior], knockedOut),
                .. Run(7, RunOutcome.Lost, [defeated]),
                Run(9, RunOutcome.Won, [pending])[0], // Only D01 has arrived.
            ],
            token
        );
        await PublishAsync(harness, token);
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);

        var items = (await queries.GetAchievementsAsync(shaman.Id, token)).Items;
        Assert.Equal(44, items.Count);
        Assert.All(items, item => Assert.Equal("hero", item.Scope));
        Assert.Equal(8, items.Count(item => item.HeroClass == "shaman"));
        Assert.Equal(36, items.Count(item => item.HeroClass is null));
        var team = Assert.Single(items, item => item.AchievementId == "shaman_perfect_team");
        Assert.Equal("shaman", team.HeroClass);
        Assert.Equal("The perfect team", team.LabelEn);
        Assert.NotNull(team.GrantedAt);
        Assert.Equal(0.5, team.UnlockRate);
        var catalogue = new List<HeroAchievement>(items);
        foreach (var hero in new[] { warrior, mage })
        {
            var definitions = (await queries.GetAchievementsAsync(hero.Id, token)).Items;
            Assert.Equal(44, definitions.Count);
            catalogue.AddRange(definitions.Where(a => a.HeroClass == hero.ClassCode));
        }
        var stats = await queries.GetExplorerAsync(
            new(Guid.Parse(Ari), Guid.Parse(shaman.Id), 17),
            token
        );
        Assert.Equal(44, stats.Items.Single(i => i.Key == "achievement_unlock_rate").Values.Count);
        Assert.Contains(stats.Items.Single(i => i.Key == "achievement_unlocked_at").Values, v =>
            v.Label == "The perfect team · v1"
        );
        var solo = (await queries.GetAchievementsAsync(otherShaman.Id, token)).Items;
        var soloTeam = Assert.Single(solo, item => item.AchievementId == team.AchievementId);
        Assert.Null(soloTeam.GrantedAt);
        var allies = (await queries.GetAchievementsAsync(warrior.Id, token)).Items;
        Assert.DoesNotContain(allies, item => item.AchievementId == team.AchievementId);

        var account = await queries.GetPlayerAchievementsAsync(Guid.Parse(Ari), token);
        catalogue.AddRange(account.Items);
        Assert.Equal(100, catalogue.Select(a => a.AchievementId).Distinct().Count());
        Assert.All(catalogue, a =>
        {
            Assert.True(a.Target > 0);
            Assert.False(string.IsNullOrWhiteSpace(a.LabelEn));
            Assert.Equal(a.Label, a.LabelEn);
            Assert.False(string.IsNullOrWhiteSpace(a.ConditionEn));
        });
        var played = Assert.Single(account.Items, i => i.AchievementId == "all_classes_played");
        Assert.NotNull(played.GrantedAt);
        Assert.Equal(2L, Assert.Single(account.Items, i => i.AchievementId == "century").Value);
        await AssertWinsAsync(queries, Ari, ["shaman"], token);
        await AssertWinsAsync(queries, Bo, ["warrior"], token);
        await AssertWinsAsync(queries, Cy, ["mage"], token);
        await AssertWinsAsync(queries, defeated.Owner, [], token);
    }

    [Fact]
    public async Task Three_personal_victories_survive_hero_deletion_redelivery_and_full_replay()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var mage = new Hero(Ari, "mage");
        var warrior = new Hero(Ari, "warrior");
        var shaman = new Hero(Ari, "shaman");
        using var profiles = new SeededHeroProfiles(mage.Id);
        using var http = new HttpClient(profiles) { BaseAddress = new Uri("http://player") };
        var player = new PlayerHeroProfilesClient(http);
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);

        await harness.RawEventStore.AppendAsync(
            [Created(mage), .. Run(1, RunOutcome.Won, [mage])],
            token
        );
        await PublishAsync(harness, token, player);
        await AssertWinsAsync(queries, Ari, ["mage"], token);
        profiles.Delete(mage.Id);
        await PublishAsync(harness, token, player);
        Assert.Null(await queries.GetDetailAsync(mage.Id, token));
        await AssertWinsAsync(queries, Ari, ["mage"], token);

        await harness.RawEventStore.AppendAsync(
            [Created(warrior), .. Run(3, RunOutcome.Won, [warrior])],
            token
        );
        await PublishAsync(harness, token);
        await AssertWinsAsync(queries, Ari, ["mage", "warrior"], token);

        var lastRun = Run(5, RunOutcome.Won, [shaman]);
        await harness.RawEventStore.AppendAsync([Created(shaman), .. lastRun], token);
        await PublishAsync(harness, token);
        string[] all = ["mage", "shaman", "warrior"];
        var firstGrant = await AssertWinsAsync(queries, Ari, all, token);
        await harness.RawEventStore.AppendAsync(
            [Redelivery(lastRun[1], Origin.AddMinutes(7))],
            token
        );
        await PublishAsync(harness, token);
        Assert.Equal(firstGrant, await AssertWinsAsync(queries, Ari, all, token));
        var account = await queries.GetPlayerAchievementsAsync(Guid.Parse(Ari), token);
        Assert.Equal(3L, Assert.Single(account.Items, i => i.AchievementId == "century").Value);
        Assert.Null(await queries.GetDetailAsync(mage.Id, token));
    }

    private static async Task<DateTimeOffset?> AssertWinsAsync(
        HeroRankingQueries queries,
        string owner,
        string[] expected,
        CancellationToken token
    )
    {
        var items = (await queries.GetPlayerAchievementsAsync(Guid.Parse(owner), token)).Items;
        Assert.Equal(40, items.Count);
        Assert.All(items, item => Assert.Equal("player", item.Scope));
        var wins = Assert.Single(items, item => item.AchievementId == "all_classes_victory");
        Assert.Null(wins.HeroClass);
        Assert.Equal("Master of all three classes", wins.Label);
        Assert.False(string.IsNullOrWhiteSpace(wins.ConditionEn));
        Assert.Equal(3, wins.Target);
        Assert.Equal((long)expected.Length, wins.Value);
        Assert.NotNull(wins.ClassProgress);
        Assert.Equal(expected.Order(), wins.ClassProgress.Order());
        Assert.Equal(expected.Length == 3, wins.GrantedAt.HasValue);
        return wins.GrantedAt;
    }

    private static async Task PublishAsync(
        WarehouseTestHarness harness,
        CancellationToken token,
        PlayerHeroProfilesClient? profiles = null
    )
    {
        var pending = await harness.StartAsync(token);
        await harness.RunAsync(2, token, heroProfiles: profiles);
        var rebuild = await harness.GetRebuildAsync(pending.Id);
        Assert.Equal(WarehouseRebuildStatus.Completed, rebuild.Status);
    }

    private sealed record Hero(string Owner, string ClassCode)
    {
        public string Id { get; } = Guid.NewGuid().ToString();
        public Actor Actor => new() { PlayerId = Owner, HeroId = Id };
    }

    private static RawEvent Created(Hero hero)
    {
        var message = EventFixtures.Load("hero-created.json");
        message.MessageId = Guid.NewGuid().ToString();
        message.OccurredAt = Timestamp.FromDateTimeOffset(Origin);
        message.HeroCreated.Actor = hero.Actor;
        message.HeroCreated.ClearHeroClassId();
        message.HeroCreated.ClassCode = hero.ClassCode;
        Assert.Empty(GameEventContract.Validate(message));
        return FromEnvelope(message, Origin);
    }

    private static RawEvent[] Run(
        int minute,
        RunOutcome outcome,
        Hero[] party,
        Hero? knockedOut = null
    )
    {
        var start = EventFixtures.Load("run-started.json");
        var end = EventFixtures.Load("run-ended-won.json");
        var d01 = start.DungeonRunStarted;
        var d02 = end.DungeonRunEnded;
        var at = Origin.AddMinutes(minute);
        start.MessageId = Guid.NewGuid().ToString();
        end.MessageId = Guid.NewGuid().ToString();
        start.OccurredAt = Timestamp.FromDateTimeOffset(at);
        end.OccurredAt = Timestamp.FromDateTimeOffset(at.AddMinutes(1));
        d01.DungeonId = d02.DungeonId = Guid.NewGuid().ToString();
        d01.GameSessionId = d02.GameSessionId = Guid.NewGuid().ToString();
        start.CorrelationId = end.CorrelationId = d01.GameSessionId;
        d01.Participants.Clear();
        d02.Participants.Clear();
        d02.Outcome = outcome;
        d02.Complete = true;
        foreach (var hero in party)
        {
            d01.Participants.Add(hero.Actor);
            d01.Roster.Add(
                new StartingHero
                {
                    HeroId = hero.Id,
                    ClassCode = hero.ClassCode,
                    DungeonLevelAtStart = 4,
                    HeroLevelAtStart = 12,
                }
            );
            if (hero != knockedOut)
                d02.Participants.Add(hero.Actor);
            var down = hero == knockedOut || outcome == RunOutcome.Lost;
            d02.Evidence.Add(
                new FinalHero { HeroId = hero.Id, FinalState = down ? "ko" : "standing" }
            );
        }
        Assert.Empty(GameEventContract.Validate(start));
        Assert.Empty(GameEventContract.Validate(end));
        return [FromEnvelope(start, at), FromEnvelope(end, at.AddMinutes(1))];
    }
}
