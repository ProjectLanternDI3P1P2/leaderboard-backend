using System.Text.Json;

namespace Leaderboard.Contracts.Collection.V1;

/// <summary>One route per kind. Keep invalid originals in the raw archive but
/// never let a malformed record interrupt a PostgreSQL publication.</summary>
internal static class ContextContract
{
    private const string Hero = "hero_id";
    private const string Player = "player_id";
    private const string Session = "game_session_id";
    private const string Outcome = "outcome";
    private const string Transition = "transition_seq";

    internal static bool IsValid(TypedContext context, string eventType)
    {
        try
        {
            return IsValid(CollectionRecords.WriteContext(context), eventType);
        }
        catch (Exception ex)
            when (ex is InvalidOperationException or ArgumentException or FormatException)
        {
            return false;
        }
    }

    internal static bool IsValid(ContextRecord record, string route) =>
        IsValid(record.RecordJson, route);

    private static bool IsValid(string jsonText, string route)
    {
        try
        {
            using var json = JsonDocument.Parse(
                jsonText,
                new JsonDocumentOptions { MaxDepth = 10, AllowDuplicateProperties = false }
            );
            var row = json.RootElement;
            return row.ValueKind == JsonValueKind.Object
                && EvidenceContract.ValidValues(row)
                && Matches(row, route, row.GetProperty("event").GetString());
        }
        catch (Exception ex)
            when (ex
                    is JsonException
                        or KeyNotFoundException
                        or InvalidOperationException
                        or FormatException
            )
        {
            return false;
        }
    }

    private static bool Matches(JsonElement r, string route, string? code) =>
        (route, code) switch
        {
            ("player.lobby-closed", "P08") => Lobby(r),
            ("player.matchmaking-entry-resolved", "P11") => Matchmaking(r),
            ("player.lobby-hero-changed", "P15") => Ids(
                r,
                Session,
                Hero,
                Player,
                "previous_hero_id"
            )
                && r.GetProperty(Hero).GetString() != r.GetProperty("previous_hero_id").GetString()
                && r.GetProperty(Transition).GetInt64() > 0
                && Text(r, "changed_at"),
            ("combat.bestiary-published", "C11") => Catalogue(
                r,
                "monsters",
                "monster_type_id",
                item => Text(item, "rank", "eligibility")
            ),
            ("rewards.item-catalog-published", "R09") => Catalogue(
                r,
                "items",
                "item_definition_id",
                Item
            ),
            ("rewards.wallet-entry-posted", "R11") => Wallet(r),
            _ => false,
        };

    private static bool Lobby(JsonElement r)
    {
        var roster = r.GetProperty("participants").EnumerateArray().ToArray();
        if (
            !Ids(r, Session)
            || !Text(r, "closed_at")
            || r.GetProperty(Transition).GetInt64() < 1
            || !roster.All(p => Ids(p, Player, Hero))
            || !Unique(roster, Player)
            || !Unique(roster, Hero)
        )
            return false;
        return r.GetProperty(Outcome).GetString() switch
        {
            "started" => roster.Length > 0 && Ids(r, "run_id"),
            "cancelled" or "expired" => !r.TryGetProperty("run_id", out _),
            _ => false,
        };
    }

    private static bool Matchmaking(JsonElement r) =>
        Ids(r, "queue_entry_id", Player, Hero)
        && r.GetProperty("resolved_at").GetDateTimeOffset()
            >= r.GetProperty("entered_at").GetDateTimeOffset()
        && r.GetProperty("rank_at_entry").TryGetInt32(out var rank)
        && rank >= 0
        && r.GetProperty(Outcome).GetString() switch
        {
            "matched" => Ids(r, "group_id", Session),
            "expired" or "cancelled" => !r.TryGetProperty("group_id", out _)
                && !r.TryGetProperty(Session, out _),
            _ => false,
        };

    private static bool Catalogue(
        JsonElement r,
        string list,
        string id,
        Func<JsonElement, bool> validate
    )
    {
        var from = r.GetProperty("valid_from").GetDateTimeOffset();
        if (
            r.TryGetProperty("valid_to", out var until)
            && until.ValueKind != JsonValueKind.Null
            && until.GetDateTimeOffset() <= from
        )
            return false;
        var entries = r.GetProperty(list).EnumerateArray().ToArray();
        return Text(r, "version")
            && entries.All(e =>
                Ids(e, id)
                && e.GetProperty("accessible").ValueKind
                    is JsonValueKind.True
                        or JsonValueKind.False
                && validate(e)
            )
            && Unique(entries, id);
    }

    private static bool Item(JsonElement item) =>
        Text(item, "rarity", "category")
        && item.GetProperty("rarity_order").GetInt32() >= 0
        && item.GetProperty("class_codes")
            .EnumerateArray()
            .All(c => !string.IsNullOrWhiteSpace(c.GetString()))
        && item.GetProperty("effect_codes")
            .EnumerateArray()
            .All(c => !string.IsNullOrWhiteSpace(c.GetString()));

    private static bool Wallet(JsonElement r)
    {
        if (
            !Ids(r, "wallet_id", "owner_id", "transaction_id")
            || !Text(r, "currency", "status", "transaction_source")
            || r.GetProperty("owner_kind").GetString() is not ("player" or "hero")
            || r.GetProperty("scale").GetInt32() is < 0 or > 18
            || r.GetProperty("ledger_seq").GetInt64() < 1
        )
            return false;
        var balance = r.GetProperty("balance_after_minor").GetInt64();
        var held = r.GetProperty("held_after_minor").GetInt64();
        var delta = r.GetProperty("delta_minor").GetInt64();
        return held >= 0
            && balance >= held
            && r.GetProperty("kind").GetString() switch
            {
                "opening" or "hold" or "release" => delta == 0,
                "credit" => delta > 0,
                "debit" => delta < 0,
                "reversal" => Ids(r, "reversal_of"),
                _ => false,
            };
    }

    private static bool Ids(JsonElement row, params string[] names) =>
        names.All(n => row.GetProperty(n).GetString() is { } id && GameEventContract.IsGuid(id));

    private static bool Text(JsonElement row, params string[] names) =>
        names.All(n => !string.IsNullOrWhiteSpace(row.GetProperty(n).GetString()));

    private static bool Unique(JsonElement[] items, string key) =>
        items.Select(x => x.GetProperty(key).GetString()).Distinct().Count() == items.Length;
}
