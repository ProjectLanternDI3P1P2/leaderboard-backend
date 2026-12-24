using System.Text.Json.Nodes;
using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;

namespace Leaderboard.Test.Collection;

public class EvidenceContractTests
{
    private const string OtherId = "342bb60f-31ea-4dcf-aa25-6499fefa3bba";

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("[")]
    [InlineData("[null]")]
    [InlineData("[{}]")]
    [InlineData("""[{"event":null}]""")]
    [InlineData("""[{"event":42}]""")]
    [InlineData("""[{"event":"C99"}]""")]
    public void RejectsUnreadableOrUnknownEvidenceWithoutThrowing(string json)
    {
        var message = Load("combat");
        message.EvidenceBatch.RecordsJson = json;
        AssertInvalidEvidence(message);
    }

    [Fact]
    public void RejectsDuplicateFieldsEvenWhenTheirValuesAgree()
    {
        var message = Load("combat");
        var batch = message.EvidenceBatch;
        batch.RecordsJson = batch.RecordsJson.Insert(
            batch.RecordsJson.IndexOf('{') + 1,
            "\"applied\":true,"
        );
        AssertInvalidEvidence(message);
    }

    [Theory]
    [InlineData("combat", "run_id")]
    [InlineData("combat", "combat_id")]
    [InlineData("combat", "stream_seq")]
    [InlineData("combat", "mana_spent")]
    [InlineData("combat", "command_id")]
    [InlineData("dungeon", "movement_seq")]
    [InlineData("dungeon", "is_ghost")]
    [InlineData("rewards", "hero_id")]
    [InlineData("rewards", "allowed_slots")]
    [InlineData("rewards", "slots")]
    public void MissingAndNullValuesCannotReplaceAnExplicitZeroFalseOrEmptyList(
        string squad,
        string field
    )
    {
        var message = Load(squad);
        var row = Row(message);
        row.Remove(field).Should().BeTrue();
        SetRecords(message, row);
        AssertInvalidEvidence(message);

        row[field] = null;
        SetRecords(message, row);
        AssertInvalidEvidence(message);
    }

    [Theory]
    [InlineData("combat", "stream_seq", "0")]
    [InlineData("combat", "action_seq", "-1")]
    [InlineData("combat", "occurred_at", "\"2026-01-02T03:04:05\"")]
    [InlineData("combat", "mana_spent", "0.5")]
    [InlineData("combat", "turn_seq", "9223372036854775808")]
    [InlineData("combat", "applied", "false")]
    [InlineData("combat", "applied", "\"true\"")]
    [InlineData("combat", "kind", "\"attack\\u0000\"")]
    [InlineData("combat", "occurred_at", "\"2026-01-02T03:04:05+02:00\"")]
    [InlineData("combat", "occurred_at", "\"2026-02-31T12:00:00Z\"")]
    [InlineData("dungeon", "occurred_at", "1710000000")]
    [InlineData("dungeon", "stream_seq", "\"1\"")]
    [InlineData("dungeon", "is_ghost", "0")]
    [InlineData("rewards", "allowed_slots", "\"head\"")]
    [InlineData("rewards", "allowed_slots", """["head",null]""")]
    [InlineData("rewards", "slots", "{}")]
    [InlineData("rewards", "slots", "[{},42]")]
    [InlineData("rewards", "slots", """[{"slot":"head","is_weapon":1}]""")]
    [InlineData("rewards", "slots", """[{"effects":[{"amount":-1}]}]""")]
    [InlineData("rewards", "slots", """[{"stats":{"amount":-1}}]""")]
    [InlineData("rewards", "slots", """[{"bonus":1e999}]""")]
    [InlineData("rewards", "slots", """[{"stats":{"a":{"b":{"c":{"d":{"e":{"f":{"g":{}}}}}}}}}]""")]
    public void RejectsInvalidValuesIncludingNestedFields(string squad, string field, string json)
    {
        var message = Load(squad);
        var row = Row(message);
        row[field] = JsonNode.Parse(json);
        SetRecords(message, row);
        AssertInvalidEvidence(message);
    }

    [Theory]
    [InlineData("combat", "combat_id")]
    [InlineData("combat", "run_id")]
    [InlineData("dungeon", "run_id")]
    [InlineData("rewards", "run_id")]
    [InlineData("rewards", "player_id")]
    [InlineData("rewards", "hero_id")]
    public void InvalidScopeInSecondRowRejectsWholeBatch(string squad, string field)
    {
        var message = Load(squad);
        var first = Row(message);
        var second = Row(message);
        if (second.ContainsKey("stream_seq"))
            second["stream_seq"] = 2;
        second[field] = OtherId;
        SetRecords(message, first, second);
        AssertInvalidEvidence(message);
    }

    [Theory]
    [InlineData("combat")]
    [InlineData("dungeon")]
    [InlineData("rewards")]
    public void OnlyCombatRequiresABatchCombatId(string squad)
    {
        var message = Load(squad);
        if (squad == "combat")
            message.EvidenceBatch.ClearCombatId();
        else
            message.EvidenceBatch.CombatId = OtherId;
        AssertInvalidEvidence(message);
    }

    [Theory]
    [InlineData("combat", "dungeon")]
    [InlineData("dungeon", "combat")]
    [InlineData("rewards", "dungeon")]
    public void AProducerCannotClaimAnotherSquadsRowEvenWithMatchingIdentifiers(
        string squad,
        string foreignSquad
    )
    {
        var message = Load(squad);
        var foreign = Row(Load(foreignSquad));
        foreign["run_id"] = message.EvidenceBatch.RunId;
        foreign["hero_id"] = message.EvidenceBatch.HeroId;
        if (message.EvidenceBatch.HasCombatId)
            foreign["combat_id"] = message.EvidenceBatch.CombatId;
        SetRecords(message, foreign);
        AssertInvalidEvidence(message);
    }

    [Fact]
    public void SquadMustMatchTheRouteEvenWhenPayloadTypeIsShared()
    {
        var message = Load("dungeon");
        message.EventType = "combat.evidence-batch";
        GameEventContract
            .Validate(message)
            .Should()
            .Contain(error => error.Contains("producer_squad"));
    }

    [Theory]
    [InlineData("combat")]
    [InlineData("dungeon")]
    public void TeamEvidenceCanAttributeActionsToHeroesOtherThanTheIndexHero(string squad)
    {
        var message = Load(squad);
        var row = Row(message);
        row["hero_id"] = OtherId;
        row["occurred_at"] = "2026-10-19T12:01:01.1234567+00:00";
        row["optional_field"] = null;
        row["details"] = new JsonObject { ["modifier"] = -0.5m };
        SetRecords(message, row);

        GameEventContract.Validate(message).Should().BeEmpty();
    }

    [Theory]
    [InlineData("complete", "0")]
    [InlineData("expected_combat_ids", "[43]")]
    [InlineData("streams", """[{"kind":"D03","count":-1}]""")]
    [InlineData("streams", """[{"kind":"D03","last_seq":"0"}]""")]
    [InlineData("room_count", "-1")]
    public void IncompleteDungeonMayReportAnEmptyStreamButNotInvalidClosureValues(
        string field,
        string json
    )
    {
        var message = Load("dungeon");
        var closure = new JsonObject
        {
            ["event"] = "D14",
            ["run_id"] = message.EvidenceBatch.RunId,
            ["occurred_at"] = "2026-10-19T12:01:01Z",
            ["stream_seq"] = 1,
            ["revision"] = 1,
            ["complete"] = false,
            ["room_count"] = 0,
            ["expected_combat_ids"] = new JsonArray(),
            ["streams"] = JsonNode.Parse(
                """[{"kind":"D03","count":0,"last_seq":0,"revision":1}]"""
            ),
        };
        SetRecords(message, closure);
        GameEventContract.Validate(message).Should().BeEmpty();

        closure[field] = JsonNode.Parse(json);
        SetRecords(message, closure);
        AssertInvalidEvidence(message);
    }

    [Theory]
    [InlineData("C04")]
    [InlineData("R02")]
    [InlineData("R07")]
    public void OnlyPositiveQuantitiesCanBeAppliedOrGranted(string code)
    {
        var message = Load(code == "C04" ? "combat" : "rewards");
        var row = new JsonObject
        {
            ["event"] = code,
            ["quantity"] = 1,
            ["run_id"] = message.EvidenceBatch.RunId,
            ["hero_id"] = message.EvidenceBatch.HeroId,
            ["player_id"] = message.EvidenceBatch.PlayerId,
            ["occurred_at"] = "2026-10-19T12:01:01Z",
        };
        switch (code)
        {
            case "C04":
                row["combat_id"] = message.EvidenceBatch.CombatId;
                row["stream_seq"] = 1;
                row["action_seq"] = 1;
                row["actor_fighter_id"] = Guid.NewGuid().ToString();
                row["command_id"] = OtherId;
                row["use_id"] = OtherId;
                break;
            case "R02":
                row["grant_line_id"] = OtherId;
                row["grant_seq"] = 1;
                row["item_id"] = Guid.NewGuid().ToString();
                row["reward_id"] = Guid.NewGuid().ToString();
                row["rarity"] = "common";
                row["acquisition_kind"] = "loot";
                break;
            case "R07":
                row["use_id"] = OtherId;
                row["use_seq"] = 1;
                row["item_id"] = Guid.NewGuid().ToString();
                row["context"] = "exploration";
                row["effect_codes"] = new JsonArray("restore_hp");
                row["is_flask"] = true;
                break;
        }
        SetRecords(message, row);
        GameEventContract.Validate(message).Should().BeEmpty();

        row["quantity"] = 0;
        SetRecords(message, row);
        AssertInvalidEvidence(message);
    }

    private static GameEventEnvelope Load(string squad) =>
        EventFixtures.Load($"{squad}-evidence-batch.json");

    private static JsonObject Row(GameEventEnvelope message) =>
        JsonNode.Parse(message.EvidenceBatch.RecordsJson)![0]!.AsObject();

    private static void SetRecords(GameEventEnvelope message, params JsonObject[] rows) =>
        message.EvidenceBatch.RecordsJson = System.Text.Json.JsonSerializer.Serialize(rows);

    private static void AssertInvalidEvidence(GameEventEnvelope message) =>
        GameEventContract
            .Validate(message)
            .Should()
            .Contain(error => error.Contains("evidence_batch"));
}
