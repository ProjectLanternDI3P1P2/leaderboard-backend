using Google.Protobuf.WellKnownTypes;
using Leaderboard.Infrastructure.Persistence.Repositories;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Integration.HeroRanking.AdvancedEvidenceTests;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class RunContextTests
{
    private static readonly string First = EventFixtures
        .Load("run-started.json")
        .DungeonRunStarted.Participants[0]
        .HeroId;
    private static readonly string Second = EventFixtures
        .Load("run-started.json")
        .DungeonRunStarted.Participants[1]
        .HeroId;

    private static object Stream(string kind, int count, bool complete = true) =>
        new
        {
            kind,
            count,
            complete,
            first_seq = 1,
            last_seq = count,
            revision = 1,
        };

    private static object Arrival(
        Guid transition,
        string hero,
        int stream,
        int place,
        int living
    ) =>
        new
        {
            @event = "D10",
            stream_seq = stream,
            hero_id = hero,
            floor_number = 1,
            gate_seq = place,
            is_ghost = false,
            transition_id = transition,
            party_size = 2,
            living_party_size = living,
        };

    private static object Interval(
        string hero,
        int stream,
        int sequence,
        int from,
        int to,
        string state
    ) =>
        new
        {
            @event = "D13",
            stream_seq = stream,
            hero_id = hero,
            interval_seq = sequence,
            started_at = Origin.AddMinutes(from),
            ended_at = Origin.AddMinutes(to),
            state,
            reason = state == "active" ? "exploration" : "combat_start",
            policy_version = "2",
        };

    private static async Task PublishRunAsync(
        WarehouseTestHarness harness,
        int resumeAt = 10,
        int lastInterval = 3,
        bool activityComplete = true,
        int otherPlace = 2,
        bool gatesComplete = true,
        int startAt = 0,
        int endAt = 20,
        int? leftAt = null,
        int living = 2
    )
    {
        var token = TestContext.Current.CancellationToken;
        var start = EventFixtures.Load("run-started.json");
        var end = EventFixtures.Load("run-ended-won.json");
        start.OccurredAt = Timestamp.FromDateTimeOffset(Origin);
        end.OccurredAt = Timestamp.FromDateTimeOffset(Origin.AddMinutes(20));
        var participants = start.DungeonRunStarted.Participants;
        if (leftAt is int departure)
        {
            end.DungeonRunEnded.Participants.RemoveAt(0);
            end.DungeonRunEnded.Evidence.Add(
                new Leaderboard.Contracts.Collection.V1.FinalHero
                {
                    HeroId = First,
                    FinalState = "left",
                    PresenceUntil = Timestamp.FromDateTimeOffset(Origin.AddMinutes(departure)),
                }
            );
        }
        var transition = Guid.NewGuid();
        var summary = Batch(
            "dungeon",
            new
            {
                @event = "D14",
                stream_seq = 1,
                revision = 1,
                complete = true,
                expected_combat_ids = Array.Empty<string>(),
                streams = new[]
                {
                    Stream("D03", 1),
                    Stream("D10", 2, gatesComplete),
                    Stream("D13", 4, activityComplete),
                },
            }
        );
        // Delivery order and envelope owner must not determine either hero's result.
        var details = Batch(
            "dungeon",
            new
            {
                @event = "D03",
                stream_seq = 1,
                transition_seq = 1,
                transition_id = transition,
                from_floor_number = 1,
                to_floor_number = 2,
                participants = participants.Select(p => new
                {
                    hero_id = p.HeroId,
                    player_id = p.PlayerId,
                    is_ghost = false,
                }),
            },
            Arrival(transition, First, 2, otherPlace, living),
            Arrival(transition, Second, 1, 1, living),
            Interval(First, 4, lastInterval, resumeAt, endAt, "active"),
            Interval(Second, 3, 1, 0, 20, "active"),
            Interval(First, 2, 2, 5, 10, "waiting"),
            Interval(First, 1, 1, startAt, 5, "active")
        );
        await harness.RawEventStore.AppendAsync(
            [
                FromEnvelope(start, Origin),
                .. participants.Select(p => XpAwarded(p.PlayerId, p.HeroId, 10, Origin)),
                FromEnvelope(end, Origin.AddMinutes(20)),
                Redelivery(summary, Origin.AddMinutes(21)),
                Redelivery(details, Origin.AddMinutes(22)),
                Redelivery(details, Origin.AddMinutes(23)),
            ],
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(2, token);
    }

    [Fact]
    public async Task Twenty_minutes_with_five_waiting_count_fifteen_and_only_one_hero_is_first()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await PublishRunAsync(harness);
        await using var db = harness.CreateDbContext();
        var times = await db
            .Database.SqlQuery<TimeSpan>(
                $"""
                SELECT active_run_time AS "Value" FROM warehouse_activity_runs
                WHERE policy_version='2' ORDER BY hero_id={First} DESC
                """
            )
            .ToListAsync(token);
        var queries = new HeroRankingQueries(db);
        var player = Guid.Parse(
            EventFixtures.Load("run-started.json").DungeonRunStarted.Participants[0].PlayerId
        );
        var stats = await queries.GetExplorerAsync(new(player, Guid.Parse(First), 2), token);
        var active = Assert.Single(
            stats.Items.Single(item => item.Key == "active_run_time").Values
        );
        Assert.Equal(
            900m,
            decimal.Parse(active.Value, System.Globalization.CultureInfo.InvariantCulture)
        );
        Assert.EndsWith(" · v2", active.Label);
        var gate = await queries.GetExplorerAsync(new(player, Guid.Parse(First), 12), token);
        Assert.Equal(
            "0",
            Assert.Single(gate.Items.Single(item => item.Key == "gate_first").Values).Value
        );
        Assert.Equal(new[] { TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(20) }, times);
        Assert.Equal(
            Second,
            await db
                .Database.SqlQueryRaw<string>(
                    """
                    SELECT hero_id AS "Value" FROM warehouse_gate_statistics WHERE gate_first=1
                    """
                )
                .SingleAsync(token)
        );
        Assert.Equal(
            0L,
            await db
                .Database.SqlQuery<long>(
                    $"""SELECT gate_first AS "Value" FROM warehouse_gate_statistics WHERE hero_id={First}"""
                )
                .SingleAsync(token)
        );
    }

    [Theory]
    [InlineData(1, 20, null, null)]
    [InlineData(0, 19, null, null)]
    [InlineData(0, 21, null, null)]
    [InlineData(0, 20, 16, null)]
    [InlineData(0, 16, 16, 11)]
    public async Task Intervals_cover_exactly_the_heroes_presence(
        int startAt,
        int endAt,
        int? departure,
        int? minutes
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await PublishRunAsync(harness, startAt: startAt, endAt: endAt, leftAt: departure);
        await using var db = harness.CreateDbContext();
        var times = await db
            .Database.SqlQuery<TimeSpan>(
                $"""SELECT active_run_time AS "Value" FROM warehouse_activity_runs WHERE hero_id={First}"""
            )
            .ToListAsync(token);
        if (minutes is int duration)
            Assert.Equal(TimeSpan.FromMinutes(duration), Assert.Single(times));
        else
            Assert.Empty(times);
    }

    [Theory]
    [InlineData(9, 3, true)] // Overlap
    [InlineData(11, 3, true)] // Gap
    [InlineData(10, 4, true)] // Missing personal sequence despite a complete stream
    [InlineData(10, 3, false)] // The producer cannot certify the clock
    public async Task Unverified_intervals_do_not_cancel_the_gate_result(
        int resumeAt,
        int sequence,
        bool complete
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await PublishRunAsync(harness, resumeAt, sequence, complete);
        await using var db = harness.CreateDbContext();
        var heroes = await db
            .Database.SqlQueryRaw<string>(
                """SELECT hero_id AS "Value" FROM warehouse_activity_runs"""
            )
            .ToListAsync(token);
        if (complete)
            Assert.Equal(Second, Assert.Single(heroes));
        else
            Assert.Empty(heroes);
        Assert.Equal(
            Second,
            await db
                .Database.SqlQueryRaw<string>(
                    """SELECT hero_id AS "Value" FROM warehouse_gate_statistics WHERE gate_first=1"""
                )
                .SingleAsync(token)
        );
    }

    [Theory]
    [InlineData(2, true, 1)] // One living hero cannot race ghosts
    [InlineData(1, true, 2)] // Two contenders for first place
    [InlineData(2, false, 2)] // Arrival order not certified
    public async Task Unverified_arrivals_award_no_first_place_and_preserve_activity(
        int otherPlace,
        bool complete,
        int living
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        await PublishRunAsync(
            harness,
            otherPlace: otherPlace,
            gatesComplete: complete,
            living: living
        );
        await using var db = harness.CreateDbContext();
        Assert.False(
            await db
                .Database.SqlQueryRaw<bool>(
                    """SELECT EXISTS(SELECT FROM warehouse_gate_statistics WHERE gate_first>0) AS "Value" """
                )
                .SingleAsync(token)
        );
        Assert.Equal(
            TimeSpan.FromMinutes(15),
            await db
                .Database.SqlQuery<TimeSpan>(
                    $"""SELECT active_run_time AS "Value" FROM warehouse_activity_runs WHERE hero_id={First}"""
                )
                .SingleAsync(token)
        );
    }
}
