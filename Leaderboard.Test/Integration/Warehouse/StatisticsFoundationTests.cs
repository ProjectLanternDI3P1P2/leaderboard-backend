using Google.Protobuf.WellKnownTypes;
using Leaderboard.Domain.Enums;
using Leaderboard.Domain.ValueObjects;
using Leaderboard.Test.Collection;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.Warehouse;

public sealed class StatisticsFoundationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    public async Task Reconcile_late_roster_without_counting_a_redelivery_or_losing_the_owner(
        int batchSize
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var start = EventFixtures.Load("run-started.json");
        var end = EventFixtures.Load("run-ended-won.json");
        end.DungeonRunEnded.Participants.RemoveAt(1);
        var winner = start.DungeonRunStarted.Participants[0];
        start.OccurredAt = Timestamp.FromDateTimeOffset(Origin);
        end.OccurredAt = Timestamp.FromDateTimeOffset(Origin.AddMinutes(2));
        var entry = EventFixtures.Load("participant-creator.json");
        entry.ParticipantJoined.Actor = winner.Clone();
        entry.ParticipantJoined.GameSessionId = start.DungeonRunStarted.GameSessionId;
        entry.OccurredAt = Timestamp.FromDateTimeOffset(Origin.AddSeconds(-10));
        var terminal = FromEnvelope(end, Origin.AddMinutes(3));
        await harness.RawEventStore.AppendAsync(
            [
                terminal,
                Redelivery(terminal, Origin.AddMinutes(4)),
                FromEnvelope(start, Origin.AddMinutes(5)),
                FromEnvelope(entry, Origin.AddMinutes(6)),
                XpAwarded(winner.PlayerId, winner.HeroId, 1200, Origin.AddMinutes(7)),
                Unreadable(Origin.AddMinutes(8)),
            ],
            token
        );
        var rebuild = await harness.StartAsync(token);
        await harness.RunAsync(batchSize, token);
        var completed = await harness.GetRebuildAsync(rebuild.Id);
        Assert.Equal(WarehouseRebuildStatus.Completed, completed.Status);
        Assert.Equal(1, completed.DuplicatesIgnored);
        Assert.Equal(1, completed.EventsIgnored);
        await using var db = harness.CreateDbContext();
        async Task<long> Scalar(FormattableString sql) =>
            (await db.Database.SqlQuery<long>(sql).ToListAsync(token)).Single();
        Assert.Equal(5, await Scalar($"SELECT count(*) FROM warehouse_active_facts"));
        Assert.Equal(
            2,
            await Scalar(
                $"""
                SELECT count(*) FROM warehouse_hero_runs WHERE party_size=2 AND initial_floor=1
                AND status='complete' AND run_duration=interval '2 minutes' AND NOT all_won
                """
            )
        );
        Assert.Equal(
            1,
            await Scalar(
                $"""
                SELECT count(*) FROM warehouse_hero_runs WHERE hero_id={winner.HeroId}
                AND player_id={winner.PlayerId} AND personal_outcome='victory'
                """
            )
        );
        Assert.Equal(
            1,
            await Scalar(
                $"SELECT count(*) FROM warehouse_run_statistics WHERE runs_lost=1 AND team_won_without_hero=1 AND best_win_streak=0"
            )
        );
        Assert.Equal(
            1,
            await Scalar(
                $"SELECT count(*) FROM warehouse_run_statistics WHERE party_wins=1 AND best_win_streak=1 AND full_party_wins=0"
            )
        );
        Assert.Equal(
            1,
            await Scalar(
                $"SELECT count(*) FROM warehouse_lobby_runs WHERE hosted_win AND lobby_wait_time=interval '10 seconds'"
            )
        );
        Assert.Equal(
            1,
            await Scalar(
                $"SELECT count(*) FROM warehouse_lobby_statistics WHERE lobbies_created=1 AND lobby_rejoins=0"
            )
        );
        Assert.Equal(
            2,
            await Scalar(
                $"SELECT count(*) FROM warehouse_teammate_statistics WHERE distinct_teammates=1 AND winning_teammates=0"
            )
        );
        Assert.Equal(
            1,
            await Scalar(
                $"SELECT count(*) FROM warehouse_account_statistics WHERE account_won_runs=1 AND account_teammates=1"
            )
        );
        Assert.Equal(
            1,
            await Scalar(
                $"SELECT count(*) FROM warehouse_hero_progress WHERE xp_into_level=200 AND xp_remaining=2000"
            )
        );
        Assert.Equal(
            1250,
            await Scalar($"SELECT sum(points)::bigint FROM warehouse_score_components")
        );
        Assert.Equal(
            2,
            await Scalar($"SELECT count(*) FROM warehouse_score_components WHERE NOT covered")
        );
        Assert.Equal(
            1,
            await Scalar(
                $"SELECT count(*) FROM warehouse_rank_statistics WHERE rank=1 AND points_to_next IS NULL"
            )
        );
        Assert.Equal(
            2,
            await Scalar($"SELECT count(*) FROM warehouse_activity_statistics WHERE active_days=1")
        );
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO warehouse_excluded_heroes (hero_id) VALUES ({winner.HeroId})",
            token
        );
        Assert.Equal(
            0,
            await Scalar(
                $"SELECT count(*) FROM warehouse_active_facts WHERE hero_id={winner.HeroId} AND player_id IS NOT NULL"
            )
        );
    }

    [Theory]
    [InlineData(true, "multiple_terminals")]
    [InlineData(false, "owner_mismatch")]
    public async Task Conflicts_are_visible_but_do_not_create_verified_victories(
        bool duplicate,
        string reason
    )
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var start = EventFixtures.Load("run-started.json");
        var end = EventFixtures.Load("run-ended-won.json");
        if (duplicate)
        {
            var other = end.Clone();
            other.MessageId = Guid.NewGuid().ToString();
            other.DungeonRunEnded.Outcome = Leaderboard.Contracts.Collection.V1.RunOutcome.Lost;
            await harness.RawEventStore.AppendAsync([FromEnvelope(other, Origin)], token);
        }
        else
            end.DungeonRunEnded.Participants[0].PlayerId = Guid.NewGuid().ToString();
        await harness.RawEventStore.AppendAsync(
            [FromEnvelope(start, Origin.AddMinutes(1)), FromEnvelope(end, Origin.AddMinutes(2))],
            token
        );
        await harness.StartAsync(token);
        await harness.RunAsync(1, token);
        await using var db = harness.CreateDbContext();
        var rows = await db
            .Database.SqlQuery<string>(
                $"SELECT reason FROM warehouse_hero_runs WHERE status='incomplete' AND personal_outcome IS NULL"
            )
            .ToListAsync(token);
        Assert.Equal([reason, reason], rows);
    }

    [Fact]
    public async Task A_new_evidence_revision_can_close_a_gap_but_missing_is_never_zero()
    {
        var token = TestContext.Current.CancellationToken;
        await using var postgres = await TestDatabase.CreateAsync(
            $"leaderboard_test_coverage_{Guid.NewGuid():N}"
        );
        await using var connection = new Npgsql.NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync(token);
        await using var cmd = new Npgsql.NpgsqlCommand(
            """
            SELECT warehouse_check_stream('run','00000000-0000-4000-8000-000000000001','hero','effects',
                rev,1,now(),expected,sequences,closed)
            FROM (VALUES (1,0,'{}'::bigint[],false),(2,NULL,'{}',true),(3,3,'{1,1,3}',true),
                         (4,3,'{1,2,3,3}',true),(5,0,NULL,true),(6,0,'{}',true)) r(rev,expected,sequences,closed)
            """,
            connection
        );
        await cmd.ExecuteNonQueryAsync(token);
        await cmd.ExecuteNonQueryAsync(token);
        cmd.CommandText =
            "SELECT string_agg(status,',' ORDER BY revision) FROM warehouse_stream_evidence";
        Assert.Equal(
            "pending,unknown,incomplete,complete,incomplete,complete",
            await cmd.ExecuteScalarAsync(token)
        );
        cmd.CommandText = "SELECT status FROM warehouse_latest_evidence";
        Assert.Equal("complete", await cmd.ExecuteScalarAsync(token));
    }

    [Fact]
    public void Score_coverage_depends_on_the_published_weights()
    {
        static bool Covered(RankingCatalogue c) =>
            c.Statistics.Single(s => s.Key == RankingCatalogue.Score).Covered;
        Assert.False(Covered(RankingCatalogue.Default));
        Assert.True(Covered(RankingCatalogue.Published(null)));
        Assert.True(
            RankingCatalogue
                .Default.Statistics.Single(s => s.Key == HeroCounterDefinition.RunsSolo)
                .Covered
        );
    }
}
