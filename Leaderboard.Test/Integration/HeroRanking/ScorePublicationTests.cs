using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class ScorePublicationTests
{
    private static readonly DateTimeOffset Start = Origin.AddHours(1);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task Reweight_and_enable_statistics_without_replaying_history_or_leaking_pending_rules()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var win = EventFixtures.Load("run-ended-won.json");
        var heroes = win.DungeonRunEnded.Participants;
        var winner = heroes[0];
        var other = heroes[1];
        heroes.RemoveAt(1);
        await harness.RawEventStore.AppendAsync(
            [
                XpAwarded(winner.PlayerId, winner.HeroId, 100, Origin),
                XpAwarded(other.PlayerId, other.HeroId, 175, Origin),
                FromEnvelope(win, Origin.AddSeconds(1)),
            ],
            token
        );
        await using var db = harness.CreateDbContext();
        var initial = WarehouseRebuild.Request(Start);
        db.WarehouseRebuilds.Add(initial);
        await db.SaveChangesAsync(token);
        await harness.RunAsync(2, token);
        var queries = new HeroRankingQueries(db);
        var original = await Page(queries, token);
        Assert.Equal([175L, 150L], Scores(original));
        Assert.Equal(
            [winner.HeroId, other.HeroId],
            (await Page(queries, token, "dungeons_completed")).Entries.Select(e => e.HeroId)
        );
        Assert.Equal(
            [1L, 0L],
            (await Page(queries, token, "dungeons_completed")).Entries.Select(e =>
                e.SortValue!.Value
            )
        );

        // Two additional games for the second hero only. An excluded statistic
        // changes a raw counter but leaves score and order untouched.
        var losses = Enumerable
            .Range(1, 2)
            .Select(i =>
            {
                var loss = EventFixtures.Load("run-ended-lost.json");
                loss.MessageId = Guid.NewGuid().ToString();
                loss.DungeonRunEnded.Participants.Clear();
                loss.DungeonRunEnded.Participants.Add(other.Clone());
                return FromEnvelope(loss, Start.AddSeconds(i));
            })
            .ToArray();
        await harness.RawEventStore.AppendAsync(losses, token);
        await Schedule(harness, Start.AddMinutes(2), RankingCatalogue.Default, token);
        await harness.RunAsync(1, token);
        var unchanged = await Page(queries, token);
        Assert.Equal(Scores(original), Scores(unchanged));
        Assert.Equal(2, unchanged.Entries[0].Runs);

        var weights = new Dictionary<string, ScoreRule>
        {
            ["dungeons_completed"] = new(Multiplier: 100),
        };
        var doubled = new RankingCatalogue(weights);
        var pending = await Schedule(harness, Start.AddMinutes(4), doubled, token);
        Assert.NotNull(pending.BaseGenerationId);
        var during = await Page(new HeroRankingQueries(db, doubled), token);
        Assert.Equal(unchanged.Catalogue, during.Catalogue);
        Assert.Equal(Scores(unchanged), Scores(during));
        await harness.RunAsync(1, token, catalogue: doubled);
        var recalculated = await Page(queries, token);
        Assert.Equal([200L, 175L], Scores(recalculated));
        Assert.Equal(100, recalculated.Entries[0].TotalXp);
        Assert.Equal(doubled.Statistics, recalculated.Catalogue);
        var byXp = await Page(queries, token, "total-xp");
        Assert.Equal([175L, 200L], Scores(byXp));
        var done = await harness.GetRebuildAsync(pending.Id);
        Assert.Equal(0, done.EventsProcessed);

        weights["games_completed"] = new(true, 50);
        var enabled = new RankingCatalogue(weights);
        await Schedule(harness, Start.AddMinutes(6), enabled, token);
        await harness.RunAsync(1, token, catalogue: enabled);
        var final = await Page(queries, token);
        Assert.Equal([275L, 250L], Scores(final));
        var personal = await queries.GetPageAsync(
            winner.PlayerId,
            null,
            "all-time",
            null,
            "score",
            1,
            1,
            token
        );
        Assert.Equal(final.Catalogue, personal.Catalogue);
        Assert.Equal(275, Assert.Single(personal.Entries).Score);
        var me = Assert.Single(personal.Me);
        Assert.Equal(250, me.Score);
        Assert.Equal(2, me.Rank);
        Assert.Equal(winner.HeroId, me.HeroId);
        await new WarehouseRebuildScheduler(
            db,
            harness.RawEventStore,
            catalogue: enabled
        ).ScheduleIfNeededAsync(Start.AddMinutes(8), Interval, token);
        Assert.Equal(4, await db.WarehouseRebuilds.CountAsync(token));
    }

    private static async Task<WarehouseRebuild> Schedule(
        WarehouseTestHarness harness,
        DateTimeOffset now,
        RankingCatalogue catalogue,
        CancellationToken token
    )
    {
        await using var db = harness.CreateDbContext();
        await new WarehouseRebuildScheduler(
            db,
            harness.RawEventStore,
            catalogue: catalogue
        ).ScheduleIfNeededAsync(now, Interval, token);
        return await db.WarehouseRebuilds.SingleAsync(
            r => r.Status == WarehouseRebuildStatus.Pending,
            token
        );
    }

    private static long[] Scores(PublicHeroRanking page) =>
        page.Entries.Select(e => e.Score).ToArray();

    private static Task<PublicHeroRanking> Page(
        HeroRankingQueries queries,
        CancellationToken token,
        string sort = "score"
    ) => queries.GetPublicAsync(null, "all-time", null, sort, 1, 50, token);
}
