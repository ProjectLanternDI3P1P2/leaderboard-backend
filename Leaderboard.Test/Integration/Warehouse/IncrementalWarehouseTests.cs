using FluentAssertions;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.Exceptions;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Infrastructure.Persistence.Warehouse;
using Leaderboard.Infrastructure.Warehouse;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.Warehouse;

public sealed class IncrementalWarehouseTests
{
    private static readonly DateTimeOffset Cutoff = Origin.AddDays(1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Resumed_increment_matches_full_replay_when_roster_and_outcome_span_generations(
        bool endFirst
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var start = EventFixtures.Load("run-started.json");
        var roster = start.DungeonRunStarted.Participants;
        var winner = roster[0];
        var eliminated = roster[1];
        var end = EventFixtures.Load("run-ended-won.json");
        end.DungeonRunEnded.Participants.RemoveAt(1);
        var join = FromEnvelope(EventFixtures.Load("participant-creator.json"), Origin);

        await SeedAsync(
            harness,
            [
                FromEnvelope(endFirst ? end : start, Origin),
                join,
                HeroCreated(winner.PlayerId, winner.HeroId, Origin),
                XpAwarded(winner.PlayerId, winner.HeroId, 1200, Origin),
                XpAwarded(eliminated.PlayerId, eliminated.HeroId, 900, Origin),
                Action(winner.PlayerId, "rewards.gold-earned", Origin, 41),
                Action(Cy, "combat.skill-used", Origin),
            ],
            token
        );
        var baseline = await ReadAsync(harness, token);

        // A late start was stamped before the cutoff but flushed after publication.
        var next = FromEnvelope(endFirst ? start : end, Cutoff.AddSeconds(endFirst ? -1 : 1));
        await harness.RawEventStore.AppendAsync(
            [
                next,
                Redelivery(join, Cutoff.AddSeconds(2)),
                XpAwarded(winner.PlayerId, winner.HeroId, 1600, Cutoff.AddSeconds(3)),
                Action(winner.PlayerId, "rewards.gold-earned", Cutoff.AddSeconds(3), 9),
            ],
            token
        );
        await using var db = harness.CreateDbContext();
        if (endFirst)
        {
            var scheduler = new WarehouseRebuildScheduler(db, harness.RawEventStore);
            await scheduler.ScheduleIfNeededAsync(
                Cutoff.AddMinutes(2),
                TimeSpan.FromMinutes(1),
                token
            );
        }
        else
            await NotifyAsync(harness, next, Cutoff.AddMinutes(2), token);

        var pending = await db
            .WarehouseRebuilds.AsNoTracking()
            .SingleAsync(r => r.Status == WarehouseRebuildStatus.Pending, token);
        Assert.NotNull(pending.BaseGenerationId);
        Assert.True(pending.IncrementalFrom > Origin);
        await InterruptAsync(harness, token);
        (await ReadAsync(harness, token)).Should().BeEquivalentTo(baseline);

        await harness.ResumeAsync(pending.Id, token);
        await harness.RunAsync(1, token);
        var completed = await harness.GetRebuildAsync(pending.Id);
        Assert.Equal(WarehouseRebuildStatus.Completed, completed.Status);
        Assert.Equal(4, completed.EventsProcessed);
        Assert.Equal(3, completed.EventsApplied);
        Assert.Equal(1, completed.DuplicatesIgnored);
        var state = await db.WarehouseState.AsNoTracking().SingleAsync(token);
        Assert.Equal(completed.GenerationId, state.ActiveGenerationId);
        Assert.Equal(pending.BaseGenerationId, state.HistoryGenerationId);
        Assert.Equal(10, await db.WarehouseProcessedMessages.CountAsync(token));
        async Task<string[]> FactsAsync() =>
            await db
                .Database.SqlQueryRaw<string>(
                    """
                    SELECT concat_ws('|', message_id, hero_id, player_id, action_type, action_unit,
                                     game_session_id, dungeon_id, value, occurred_at, received_at)
                    FROM warehouse_active_facts ORDER BY message_id, hero_id
                    """
                )
                .ToArrayAsync(token);
        var facts = await FactsAsync();
        Assert.Equal(11, facts.Length); // one message per action plus the second starting hero
        var incremental = await ReadAsync(harness, token);
        Assert.Equal(2, incremental.Entries.Count);
        Assert.All(incremental.Entries, entry => Assert.Equal(1, entry.Runs));
        Assert.Equal(1d, incremental.Entries[0].WinRate);
        Assert.Equal(0d, incremental.Entries[1].WinRate);

        var manual = await harness.StartAsync(token);
        await harness.RunAsync(50, token);
        var replay = await harness.GetRebuildAsync(manual.Id);
        Assert.Null(replay.IncrementalFrom);
        Assert.Equal(11, replay.EventsProcessed);
        var refreshed = await db.WarehouseState.AsNoTracking().SingleAsync(token);
        Assert.Equal(replay.GenerationId, refreshed.HistoryGenerationId);
        (await ReadAsync(harness, token)).Should().BeEquivalentTo(incremental);
        Assert.Equal(facts, await FactsAsync());
    }

    [Fact]
    public async Task Delayed_terminal_notification_outside_the_overlap_survives_an_intermediate_publication()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var start = FromEnvelope(EventFixtures.Load("run-started.json"), Origin);
        await SeedAsync(harness, [start], token);
        await using var db = harness.CreateDbContext();
        var scheduler = new WarehouseRebuildScheduler(db, harness.RawEventStore);
        await harness.RawEventStore.AppendAsync(
            // The late receipt's millisecond is the only slice that needs replay.
            [Action(Cy, "combat.skill-used", Cutoff.AddMinutes(11))],
            token
        );
        await scheduler.ScheduleIfNeededAsync(Cutoff.AddHours(1), TimeSpan.FromMinutes(1), token);
        await harness.RunAsync(1, token);

        var end = FromEnvelope(EventFixtures.Load("run-ended-won.json"), Cutoff.AddMinutes(10));
        await harness.RawEventStore.AppendAsync([end], token);
        await NotifyAsync(harness, end, Cutoff.AddHours(2), token);
        await harness.RunAsync(1, token);
        var latest = await db
            .WarehouseRebuilds.AsNoTracking()
            .OrderByDescending(r => r.RequestedAt)
            .FirstAsync(token);
        Assert.Equal(
            end.ReceivedAt.ToUnixTimeMilliseconds(),
            Assert.Single(latest.LateReceiptMilliseconds)
        );
        Assert.Equal(1, latest.EventsApplied);
        Assert.Equal(1, latest.EventsProcessed);
        var results = await db
            .HeroDungeonStatistics.Where(s => s.GenerationId == latest.GenerationId)
            .ToListAsync(token);
        Assert.Equal(2, results.Count);
        Assert.All(results, hero => Assert.Equal(1, hero.DungeonsCompleted));

        var duplicate = Redelivery(end, Cutoff.AddHours(3));
        await harness.RawEventStore.AppendAsync([duplicate], token);
        await NotifyAsync(harness, duplicate, Cutoff.AddHours(4), token);
        await scheduler.ScheduleIfNeededAsync(Cutoff.AddHours(4), TimeSpan.FromMinutes(1), token);
        Assert.Equal(3, await db.WarehouseRebuilds.CountAsync(token));
    }

    [Fact]
    public async Task New_increment_recovers_old_receipt_ranges_from_an_interrupted_checkpoint()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await SeedAsync(
            harness,
            [FromEnvelope(EventFixtures.Load("run-started.json"), Origin)],
            token
        );
        var late = FromEnvelope(EventFixtures.Load("run-ended-won.json"), Origin.AddMinutes(1));
        await harness.RawEventStore.AppendAsync([late], token);
        await NotifyAsync(harness, late, Cutoff.AddMinutes(1), token);
        await InterruptAsync(harness, token);
        var other = FromEnvelope(EventFixtures.Load("run-ended-lost.json"), Cutoff.AddMinutes(2));
        await harness.RawEventStore.AppendAsync([other], token);
        await NotifyAsync(harness, other, Cutoff.AddMinutes(3), token);
        await harness.RunAsync(1, token);

        await using var db = harness.CreateDbContext();
        var state = await db.WarehouseState.SingleAsync(token);
        Assert.Equal(
            3,
            await db.WarehouseProcessedMessages.CountAsync(
                m => m.GenerationId == state.HistoryGenerationId,
                token
            )
        );
        var snapshots = await db.HeroDungeonStatistics.ToListAsync(token);
        Assert.Equal(4, snapshots.Count);
        Assert.All(snapshots.Where(row => row.GenerationId == state.ActiveGenerationId), row =>
            Assert.Equal(1, row.DungeonsCompleted)
        );
    }

    [Fact]
    public async Task Superseded_increment_cannot_resume_against_a_different_base()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await SeedAsync(
            harness,
            [FromEnvelope(EventFixtures.Load("run-started.json"), Origin)],
            token
        );
        var end = FromEnvelope(EventFixtures.Load("run-ended-won.json"), Cutoff.AddMinutes(1));
        await harness.RawEventStore.AppendAsync([end], token);
        await NotifyAsync(harness, end, Cutoff.AddMinutes(2), token);
        await InterruptAsync(harness, token);
        await using var db = harness.CreateDbContext();
        var interrupted = await db
            .WarehouseRebuilds.AsNoTracking()
            .SingleAsync(r => r.Status == WarehouseRebuildStatus.Interrupted, token);

        var manual = await harness.StartAsync(token);
        await harness.RunAsync(10, token);
        await Assert.ThrowsAsync<ConflictException>(() =>
            harness.ResumeAsync(interrupted.Id, token)
        );
        var current = await db.WarehouseState.SingleAsync(token);
        Assert.Equal(
            (await harness.GetRebuildAsync(manual.Id)).GenerationId,
            current.ActiveGenerationId
        );
    }

    private static async Task InterruptAsync(WarehouseTestHarness harness, CancellationToken token)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.RunAsync(
                1,
                stop.Token,
                new InterruptingRawEventStore(harness.RawEventStore, 1, stop)
            )
        );
    }

    private static async Task SeedAsync(
        WarehouseTestHarness harness,
        RawEvent[] events,
        CancellationToken token
    )
    {
        await harness.RawEventStore.AppendAsync(events, token);
        await using var db = harness.CreateDbContext();
        db.WarehouseRebuilds.Add(WarehouseRebuild.Request(Cutoff));
        await db.SaveChangesAsync(token);
        await harness.RunAsync(10, token);
    }

    private static async Task NotifyAsync(
        WarehouseTestHarness harness,
        RawEvent end,
        DateTimeOffset now,
        CancellationToken token
    )
    {
        await using var db = harness.CreateDbContext();
        db.Set<WarehouseMatchEnd>()
            .Add(
                new WarehouseMatchEnd
                {
                    MessageId = end.MessageId!.Value,
                    ReceivedAt = end.ReceivedAt,
                }
            );
        await db.SaveChangesAsync(token);
        await new WarehouseRebuildScheduler(db, harness.RawEventStore).ScheduleMatchEndsAsync(
            now,
            token
        );
    }

    private static async Task<Projection> ReadAsync(
        WarehouseTestHarness harness,
        CancellationToken token
    )
    {
        await using var db = harness.CreateDbContext();
        var state = await db.WarehouseState.SingleAsync(token);
        var queries = new HeroRankingQueries(db);
        var ranking = await queries.GetPublicAsync(
            null,
            "all-time",
            null,
            "total-xp",
            1,
            50,
            token
        );
        var counters = new Dictionary<string, IReadOnlyList<HeroStatistic>>();
        foreach (var entry in ranking.Entries)
        {
            var profile = await queries.GetStatisticsAsync(entry.HeroId, token);
            Assert.Equal(state.ActivatedAt, profile.ConsolidatedAt);
            counters.Add(entry.HeroId, profile.Statistics);
        }
        return new Projection(
            await harness.GetGenerationAsync(state.ActiveGenerationId!.Value),
            ranking.Entries,
            counters
        );
    }

    private sealed record Projection(
        WarehouseContent Warehouse,
        IReadOnlyList<HeroRankingEntry> Entries,
        Dictionary<string, IReadOnlyList<HeroStatistic>> Counters
    );
}
