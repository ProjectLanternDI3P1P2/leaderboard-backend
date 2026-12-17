using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Leaderboard.Test.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class HeroMatchTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    public async Task Reconcile_each_hero_with_distinct_terminal_messages_even_when_results_arrive_first(
        int batchSize
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var start = EventFixtures.Load("run-started.json");
        var roster = start.DungeonRunStarted.Participants;
        roster[1].PlayerId = roster[0].PlayerId;
        roster.Add(new Actor { PlayerId = RawEventBuilder.Bo, HeroId = Guid.NewGuid().ToString() });
        var victory = EventFixtures.Load("run-ended-won.json");
        victory.DungeonRunEnded.Participants[1].PlayerId = roster[0].PlayerId;
        var loss = EventFixtures.Load("run-ended-lost.json");
        var abandonment = EventFixtures.Load("run-ended-abandoned.json");
        // A separate run in the same session and a separate session must not inherit the roster.
        loss.DungeonRunEnded.GameSessionId = start.DungeonRunStarted.GameSessionId;
        loss.DungeonRunEnded.Participants.RemoveAt(1);
        abandonment.DungeonRunEnded.DungeonId = start.DungeonRunStarted.DungeonId;
        abandonment.DungeonRunEnded.GameSessionId = Guid.NewGuid().ToString();
        abandonment.DungeonRunEnded.Participants.RemoveAt(0);
        GameEventEnvelope[] deliveries = [victory, victory, start, loss, start, abandonment, loss];
        foreach (var delivery in deliveries)
        {
            delivery.TransactionId = start.TransactionId;
            Assert.Empty(GameEventContract.Validate(delivery));
        }
        await harness.RawEventStore.AppendAsync(
            deliveries
                .Select(
                    (message, index) =>
                        RawEventBuilder.FromEnvelope(
                            message,
                            RawEventBuilder.Origin.AddSeconds(index)
                        )
                )
                .ToArray(),
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(batchSize, token);
        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        var facts = deliveries.DistinctBy(message => message.MessageId).ToArray();
        foreach (var actor in roster)
        {
            var ends = facts
                .Select(message => message.DungeonRunEnded)
                .OfType<DungeonRunEnded>()
                .Where(end =>
                    end.Participants.Any(a => a.HeroId == actor.HeroId)
                    || (
                        end.DungeonId == start.DungeonRunStarted.DungeonId
                        && end.GameSessionId == start.DungeonRunStarted.GameSessionId
                    )
                );
            var stats = (
                await queries.GetStatisticsAsync(actor.HeroId, token)
            ).Statistics.ToDictionary(s => s.Key, s => s.Value);
            Assert.Equal(1, stats["dungeons_started"]);
            Assert.Equal(ends.LongCount(), stats["games_completed"]);
            Assert.Equal(
                ends.LongCount(end =>
                    end.Outcome == RunOutcome.Won
                    && end.Participants.Any(a => a.HeroId == actor.HeroId)
                ),
                stats["dungeons_completed"]
            );
        }

        // Only distinct facts survive in the history used by subsequent increments.
        Assert.Equal(7, await db.Set<WarehouseRunParticipant>().CountAsync(token));
        var rebuild = await db.WarehouseRebuilds.SingleAsync(token);
        Assert.Equal(4, rebuild.EventsApplied);
        Assert.Equal(3, rebuild.DuplicatesIgnored);
    }

    [Fact]
    public async Task Resumed_rebuild_reuses_the_checkpointed_roster_and_switches_counters_together()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var start = EventFixtures.Load("run-started.json");
        var won = EventFixtures.Load("run-ended-won.json");
        var roster = start.DungeonRunStarted.Participants;
        won.DungeonRunEnded.Participants.RemoveAt(1);
        RawEvent first = RawEventBuilder.FromEnvelope(start, RawEventBuilder.Origin);
        await harness.RawEventStore.AppendAsync(
            [
                first,
                RawEventBuilder.XpAwarded(
                    roster[0].PlayerId,
                    roster[0].HeroId,
                    1200,
                    RawEventBuilder.Origin.AddMilliseconds(10)
                ),
                RawEventBuilder.XpAwarded(
                    roster[1].PlayerId,
                    roster[1].HeroId,
                    900,
                    RawEventBuilder.Origin.AddMilliseconds(20)
                ),
            ],
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(1, token);

        await using var db = harness.CreateDbContext();
        var queries = new HeroRankingQueries(db);
        var before = await queries.GetStatisticsAsync(roster[0].HeroId, token);
        Assert.Equal(0, before.Statistics.Single(s => s.Key == "games_completed").Value);
        await harness.RawEventStore.AppendAsync(
            [RawEventBuilder.FromEnvelope(won, RawEventBuilder.Origin.AddSeconds(1))],
            token
        );
        var pending = await harness.StartAsync(token);
        var pendingProfile = await queries.GetStatisticsAsync(roster[0].HeroId, token);
        Assert.True(pendingProfile.IsConsolidating);
        Assert.Equal(before.Statistics, pendingProfile.Statistics);
        var previousRanking = await queries.GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            1,
            50,
            token
        );
        Assert.All(previousRanking.Entries, entry => Assert.Equal(0, entry.Runs));
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.RunAsync(
                1,
                stop.Token,
                new InterruptingRawEventStore(harness.RawEventStore, 1, stop)
            )
        );
        Assert.Equal(
            2,
            await db.Set<WarehouseRunParticipant>()
                .CountAsync(
                    fact =>
                        fact.GenerationId
                        != db.WarehouseState.Select(state => state.HistoryGenerationId).Single(),
                    token
                )
        );
        var during = await queries.GetStatisticsAsync(roster[0].HeroId, token);
        Assert.Equal(before.ConsolidatedAt, during.ConsolidatedAt);
        Assert.Equal(before.Statistics, during.Statistics);

        await harness.ResumeAsync(pending.Id, token);
        await harness.RunAsync(1, token);
        var published = await queries.GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            1,
            50,
            token
        );
        Assert.Equal(2, published.Entries.Count);
        for (int i = 0; i < roster.Count; i++)
        {
            var after = await queries.GetStatisticsAsync(roster[i].HeroId, token);
            Assert.False(after.IsConsolidating);
            Assert.Equal(published.ConsolidatedAt, after.ConsolidatedAt);
            Assert.Equal(1, published.Entries[i].Runs);
            var detail = await queries.GetDetailAsync(roster[i].HeroId, token);
            Assert.Equal(i == 0 ? "victory" : "defeat", Assert.Single(detail!.LastRuns).Outcome);
            Assert.Equal(i == 0 ? 1d : 0d, published.Entries[i].WinRate);
            Assert.NotEqual(before.ConsolidatedAt, after.ConsolidatedAt);
            Assert.Equal(1, after.Statistics.Single(s => s.Key == "games_completed").Value);
            Assert.Equal(
                i == 0 ? 1 : 0,
                after.Statistics.Single(s => s.Key == "dungeons_completed").Value
            );
        }
    }
}
