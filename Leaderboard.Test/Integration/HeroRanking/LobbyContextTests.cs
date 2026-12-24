using System.Text.Json.Nodes;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
using Leaderboard.Domain.Entities;
using Leaderboard.Test.Collection;
using Leaderboard.Test.Integration.Warehouse;
using Microsoft.EntityFrameworkCore;
using static Leaderboard.Test.Warehouse.RawEventBuilder;

namespace Leaderboard.Test.Integration.HeroRanking;

public sealed class LobbyContextTests
{
    [Fact]
    public async Task Only_closed_sessions_enter_the_rate_and_only_the_final_hero_gets_the_start()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var started = EventFixtures.Load("player-lobby-closed.json");
        var launch = Record(started);
        launch["transition_seq"] = 3;
        var launched = Context(started, launch);

        var selection = EventFixtures.Load("player-lobby-hero-changed.json");
        var change = Record(selection);
        var previous = change["previous_hero_id"]!.GetValue<string>();
        var current = change["hero_id"]!.GetValue<string>();
        var selectedAt = started.OccurredAt.ToDateTimeOffset().AddMinutes(-1);
        selection.OccurredAt = Timestamp.FromDateTimeOffset(selectedAt);
        change["changed_at"] = selectedAt;
        change["transition_seq"] = 2;

        var cancelled = EventFixtures.Load("player-lobby-closed.json");
        cancelled.CorrelationId = Guid.NewGuid().ToString();
        var empty = Record(cancelled);
        empty["game_session_id"] = cancelled.CorrelationId;
        empty["outcome"] = "cancelled";
        empty.Remove("run_id");
        empty["participants"] = new JsonArray();
        empty["transition_seq"] = 2;

        await AdvancedEvidenceTests.PublishAsync(
            harness,
            Join(started.CorrelationId, previous),
            Context(selection, change),
            launched,
            Redelivery(launched, Origin.AddMinutes(1)),
            Join(cancelled.CorrelationId, current),
            Context(cancelled, empty),
            Join(Guid.NewGuid().ToString(), current)
        );
        await using var db = harness.CreateDbContext();
        Assert.True(
            await db
                .Database.SqlQuery<bool>(
                    $"""
                    SELECT closed_sessions=2 AND lobby_start_rate=0.5 AS "Value"
                    FROM warehouse_lobby_start_rates WHERE hero_id={current}
                    """
                )
                .SingleAsync(token)
        );
        Assert.False(
            await db
                .Database.SqlQuery<bool>(
                    $"""
                    SELECT started AS "Value" FROM warehouse_closed_lobbies WHERE hero_id={previous}
                    """
                )
                .SingleAsync(token)
        );
        Assert.Equal(
            3,
            await db
                .Database.SqlQueryRaw<int>(
                    """
                    SELECT count(*)::int AS "Value" FROM warehouse_lobby_entries
                    """
                )
                .SingleAsync(token)
        );
    }

    [Fact]
    public async Task Queue_wait_averages_only_matches_and_counts_each_terminal_decision_once()
    {
        var token = TestContext.Current.CancellationToken;
        await using var harness = await WarehouseTestHarness.CreateAsync(token);
        var first = Resolve("matched", 10);
        await AdvancedEvidenceTests.PublishAsync(
            harness,
            first,
            Resolve("matched", 30),
            Resolve("expired", 300),
            Resolve("cancelled", 120),
            Redelivery(first, Origin.AddMinutes(1))
        );
        await using var db = harness.CreateDbContext();
        Assert.True(
            await db
                .Database.SqlQueryRaw<bool>(
                    """
                    SELECT matchmaking_wait=interval '20 seconds' AND matched=2 AND expired=1 AND cancelled=1 AS "Value"
                    FROM warehouse_matchmaking_statistics
                    """
                )
                .SingleAsync(token)
        );
    }

    private static RawEvent Join(string sessionId, string heroId)
    {
        var message = EventFixtures.Load("participant-creator.json");
        message.MessageId = Guid.NewGuid().ToString();
        message.TransactionId = Guid.NewGuid().ToString();
        message.CorrelationId = sessionId;
        message.ParticipantJoined.GameSessionId = sessionId;
        message.ParticipantJoined.Actor.HeroId = heroId;
        Assert.Empty(GameEventContract.Validate(message));
        return FromEnvelope(message, Origin);
    }

    private static RawEvent Resolve(string outcome, int seconds)
    {
        var message = EventFixtures.Load("player-matchmaking-entry-resolved.json");
        var row = Record(message);
        var ticket = Guid.NewGuid().ToString();
        row["queue_entry_id"] = ticket;
        row["outcome"] = outcome;
        row["entered_at"] = message.OccurredAt.ToDateTimeOffset().AddSeconds(-seconds);
        if (outcome == "matched")
        {
            message.CorrelationId = Guid.NewGuid().ToString();
            row["game_session_id"] = message.CorrelationId;
            row["group_id"] = Guid.NewGuid().ToString();
        }
        else
        {
            message.CorrelationId = ticket;
            row.Remove("game_session_id");
            row.Remove("group_id");
        }
        return Context(message, row);
    }

    private static JsonObject Record(GameEventEnvelope message) =>
        JsonNode.Parse(message.ContextRecord.RecordJson)!.AsObject();

    private static RawEvent Context(GameEventEnvelope message, JsonObject row)
    {
        message.MessageId = Guid.NewGuid().ToString();
        message.TransactionId = Guid.NewGuid().ToString();
        message.ContextRecord.RecordJson = row.ToJsonString();
        Assert.Empty(GameEventContract.Validate(message));
        return FromEnvelope(message, Origin);
    }
}
