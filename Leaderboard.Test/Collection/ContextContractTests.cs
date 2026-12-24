using System.Text.Json.Nodes;
using Leaderboard.Contracts.Collection.V1;

namespace Leaderboard.Test.Collection;

public sealed class ContextContractTests
{
    private const string Lobby = "player-lobby-closed";
    private const string Search = "player-matchmaking-entry-resolved";
    private const string Selection = "player-lobby-hero-changed";
    private const string Bestiary = "combat-bestiary-published";
    private const string Catalogue = "rewards-item-catalog-published";
    private const string Wallet = "rewards-wallet-entry-posted";

    [Theory]
    [InlineData(Lobby, "P08", Search)]
    [InlineData(Search, "P11", Selection)]
    [InlineData(Selection, "P15", Lobby)]
    [InlineData(Bestiary, "C11", Catalogue)]
    [InlineData(Catalogue, "R09", Wallet)]
    [InlineData(Wallet, "R11", Catalogue)]
    public void The_record_code_and_route_must_match(string fixture, string code, string other)
    {
        var message = Load(fixture);
        Assert.Equal(code, Row(message)["event"]!.GetValue<string>());
        Assert.Empty(GameEventContract.Validate(message));
        var wrongRoute = Load(other);
        wrongRoute.ContextRecord = message.ContextRecord.Clone();
        Invalid(wrongRoute);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[{}]")]
    [InlineData("{}")]
    [InlineData("{")]
    [InlineData("""{"event":false}""")]
    [InlineData("""{"event":"P99"}""")]
    [InlineData("""{"event":null}""")]
    public void Invalid_json_or_unknown_code_is_reported_without_throwing(string json)
    {
        var message = Load(Lobby);
        message.ContextRecord.RecordJson = json;
        Invalid(message);
    }

    [Fact]
    public void A_duplicate_field_is_invalid_even_when_both_values_agree()
    {
        var message = Load(Lobby);
        var json = message.ContextRecord.RecordJson;
        message.ContextRecord.RecordJson = json.Insert(json.IndexOf('{') + 1, "\"event\":\"P08\",");
        Invalid(message);
    }

    [Theory]
    [InlineData(Lobby, "game_session_id closed_at outcome run_id transition_seq participants")]
    [InlineData(
        Search,
        "player_id hero_id queue_entry_id entered_at resolved_at outcome group_id game_session_id"
    )]
    [InlineData(
        Selection,
        "player_id hero_id game_session_id previous_hero_id transition_seq changed_at"
    )]
    [InlineData(Bestiary, "version valid_from monsters")]
    [InlineData(Catalogue, "version valid_from items")]
    [InlineData(
        Wallet,
        "wallet_id owner_id owner_kind transaction_id ledger_seq currency scale kind status delta_minor balance_after_minor held_after_minor transaction_source"
    )]
    public void Missing_or_null_required_fields_are_not_defaults(string fixture, string fields)
    {
        var message = Load(fixture);
        var row = Row(message);
        CheckRequired(message, row, row, fields);
    }

    [Theory]
    [InlineData(Lobby, "participants", "player_id hero_id")]
    [InlineData(Bestiary, "monsters", "monster_type_id rank eligibility accessible")]
    [InlineData(
        Catalogue,
        "items",
        "item_definition_id class_codes rarity rarity_order category effect_codes accessible"
    )]
    public void Every_entry_needs_its_own_identity_and_attributes(
        string fixture,
        string collection,
        string fields
    )
    {
        var message = Load(fixture);
        var row = Row(message);
        CheckRequired(message, row, row[collection]![0]!.AsObject(), fields);
    }

    [Theory]
    [InlineData(Lobby, "transition_seq", "0")]
    [InlineData(Lobby, "transition_seq", "1.5")]
    [InlineData(Lobby, "outcome", "\"pending\"")]
    [InlineData(Lobby, "run_id", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData(Lobby, "closed_at", "\"2026-02-29T10:00:00Z\"")]
    [InlineData(Lobby, "participants", "[]")]
    [InlineData(Lobby, "participants", "[1]")]
    [InlineData(Search, "entered_at", "\"2026-10-19T13:00:00Z\"")]
    [InlineData(Search, "resolved_at", "\"2026-10-19T12:01:01+02:00\"")]
    [InlineData(Search, "group_id", "12")]
    [InlineData(Search, "outcome", "\"waiting\"")]
    [InlineData(Search, "rank_at_entry", "-1")]
    [InlineData(Search, "rank_at_entry", "2147483648")]
    [InlineData(Search, "rank_at_entry", "\"1\"")]
    [InlineData(Selection, "transition_seq", "0")]
    [InlineData(Selection, "changed_at", "\"2026-10-19T12:01:01\"")]
    [InlineData(Selection, "player_id", "\"A1111111-1111-1111-1111-111111111111\"")]
    [InlineData(Bestiary, "valid_to", "\"2026-10-19T13:00:00\"")]
    [InlineData(Catalogue, "valid_from", "\"2026-10-19T12:01:01+02:00\"")]
    [InlineData(Bestiary, "valid_from", "\"2026-02-31T12:01:01Z\"")]
    [InlineData(Bestiary, "valid_to", "\"2026-10-19T12:01:01Z\"")]
    [InlineData(Catalogue, "valid_to", "\"2026-10-19T12:01:00Z\"")]
    [InlineData(Catalogue, "version", "\" \"")]
    [InlineData(Catalogue, "items", "{}")]
    [InlineData(Wallet, "owner_kind", "\"clan\"")]
    [InlineData(Wallet, "ledger_seq", "0")]
    [InlineData(Wallet, "currency", "\" \"")]
    [InlineData(Wallet, "transaction_source", "\"bad\\u0000source\"")]
    [InlineData(Wallet, "scale", "-1")]
    [InlineData(Wallet, "scale", "19")]
    [InlineData(Wallet, "delta_minor", "0.1")]
    [InlineData(Wallet, "balance_after_minor", "9223372036854775808")]
    [InlineData(Wallet, "held_after_minor", "1001")]
    [InlineData(Wallet, "held_after_minor", "-1")]
    [InlineData(Wallet, "kind", "\"reversal\"")]
    [InlineData(Wallet, "kind", "\"unknown\"")]
    public void Rejects_bad_types_ranges_and_inconsistent_values(
        string fixture,
        string field,
        string json
    )
    {
        var message = Load(fixture);
        var row = Row(message);
        row[field] = JsonNode.Parse(json);
        Invalid(message, row);
    }

    [Theory]
    [InlineData("class_codes", "[\"\"]")]
    [InlineData("class_codes", "[false]")]
    [InlineData("effect_codes", "[null]")]
    [InlineData("effect_codes", "[\"  \"]")]
    [InlineData("rarity_order", "-1")]
    [InlineData("category", "\" \"")]
    [InlineData("accessible", "1")]
    public void Rejects_incomplete_item_definitions(string field, string json)
    {
        var message = Load(Catalogue);
        var row = Row(message);
        row["items"]![0]![field] = JsonNode.Parse(json);
        Invalid(message, row);
    }

    [Theory]
    [InlineData(Lobby, "participants", "hero_id")]
    [InlineData(Lobby, "participants", "player_id")]
    [InlineData(Bestiary, "monsters", "rank")]
    [InlineData(Catalogue, "items", "category")]
    public void Duplicate_identities_are_rejected_even_when_other_fields_differ(
        string fixture,
        string collection,
        string changed
    )
    {
        var message = Load(fixture);
        var row = Row(message);
        var entries = row[collection]!.AsArray();
        var copy = entries[0]!.DeepClone();
        copy[changed] = fixture == Lobby ? Guid.NewGuid().ToString("D") : "other";
        entries.Add(copy);
        Invalid(message, row);
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("expired")]
    public void Unsuccessful_lobbies_and_searches_do_not_require_a_run_or_group(string outcome)
    {
        var lobby = Load(Lobby);
        var row = Row(lobby);
        row["outcome"] = outcome;
        Invalid(lobby, row);
        row.Remove("run_id");
        row["participants"] = new JsonArray();
        Valid(lobby, row);

        var search = Load(Search);
        row = Row(search);
        row["outcome"] = outcome;
        row["rank_at_entry"] = 0;
        var group = row["group_id"]!.DeepClone();
        row.Remove("group_id");
        Invalid(search, row);
        row.Remove("game_session_id");
        row["group_id"] = group;
        Invalid(search, row);
        row.Remove("group_id");
        Valid(search, row);
    }

    [Fact]
    public void A_selection_requires_a_different_hero()
    {
        var message = Load(Selection);
        var row = Row(message);
        row["previous_hero_id"] = row["hero_id"]!.DeepClone();
        Invalid(message, row);
    }

    [Theory]
    [InlineData(Catalogue, "items")]
    [InlineData(Bestiary, "monsters")]
    public void A_published_empty_version_differs_from_a_missing_collection(
        string fixture,
        string field
    )
    {
        var message = Load(fixture);
        var row = Row(message);
        row[field] = new JsonArray();
        Valid(message, row);
    }

    [Fact]
    public void A_version_can_include_inaccessible_items_and_items_shared_by_all_classes()
    {
        var message = Load(Catalogue);
        var row = Row(message);
        row["valid_to"] = "2026-11-01T00:00:00Z";
        var entries = row["items"]!.AsArray();
        entries[0]!["class_codes"] = new JsonArray();
        var excluded = entries[0]!.DeepClone();
        excluded["accessible"] = false;
        excluded["item_definition_id"] = Guid.NewGuid().ToString("D");
        entries.Add(excluded);
        Valid(message, row);
    }

    [Theory]
    [InlineData("credit", 100)]
    [InlineData("debit", -100)]
    [InlineData("opening", 0)]
    [InlineData("hold", 0)]
    [InlineData("release", 0)]
    [InlineData("reversal", -100)]
    public void Wallet_deltas_must_agree_with_the_operation(string kind, long amount)
    {
        var message = Load(Wallet);
        var row = Row(message);
        row["owner_kind"] = "hero";
        row["kind"] = kind;
        row["delta_minor"] = amount;
        if (kind != "opening")
        {
            row["ledger_seq"] = 2;
            row["transaction_source"] = "gameplay";
        }
        if (kind == "reversal")
            row["reversal_of"] = Guid.NewGuid().ToString("D");
        if (kind == "hold")
            row["held_after_minor"] = 100;
        Valid(message, row);

        if (kind == "reversal")
            row["reversal_of"] = "invalid";
        else
            row["delta_minor"] = amount == 0 ? 1 : -amount;
        Invalid(message, row);
    }

    private static void CheckRequired(
        GameEventEnvelope message,
        JsonObject row,
        JsonObject target,
        string fields
    )
    {
        foreach (var name in fields.Split(' '))
        {
            var original = target[name]!.DeepClone();
            Assert.True(target.Remove(name));
            Invalid(message, row);
            target[name] = null;
            Invalid(message, row);
            target[name] = original;
        }
    }

    private static GameEventEnvelope Load(string fixture) => EventFixtures.Load(fixture + ".json");

    private static JsonObject Row(GameEventEnvelope message) =>
        JsonNode.Parse(message.ContextRecord.RecordJson)!.AsObject();

    private static void Invalid(GameEventEnvelope message, JsonObject? row = null)
    {
        if (row is not null)
            message.ContextRecord.RecordJson = row.ToJsonString();
        Assert.Contains(GameEventContract.Validate(message), error =>
            error.Contains("event.context_record", StringComparison.Ordinal)
        );
    }

    private static void Valid(GameEventEnvelope message, JsonObject row)
    {
        message.ContextRecord.RecordJson = row.ToJsonString();
        Assert.Empty(GameEventContract.Validate(message));
    }
}
