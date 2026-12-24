using System.Text.Json;

namespace Leaderboard.Contracts.Collection.V1;

/// <summary>Validate the typed core before JSON reaches PostgreSQL. Cross-message
/// checks (missing sequences, contradictory closures) require the whole history.</summary>
internal static class EvidenceContract
{
    private const string Revision = "revision";
    private const string Complete = "complete";
    private const string ActionSequence = "action_seq";
    private const string FighterId = "actor_fighter_id";
    private const string Quantity = "quantity";
    private const string HeroId = "hero_id";
    private const string Floor = "floor_number";

    private static readonly string[] Command = [ActionSequence, FighterId, "command_id"];
    private static readonly string[] Resources =
    [
        "hp_before",
        "hp_after",
        "mana_before",
        "mana_after",
    ];
    private static readonly string[] Closure = [Revision, Complete];

    private static readonly Dictionary<string, string[]> Required = new()
    {
        ["C01"] = ["fighters", "encounter_id", "room_id", "room_key", Floor],
        ["C02"] = [.. Command, "skill_id", "targets", "mana_spent", "category", "target_mode"],
        ["C04"] = [.. Command, "use_id", Quantity],
        ["C07"] = [.. Command, "turn_seq", "kind", "origin", "applied", "mana_spent"],
        ["C08"] =
        [
            "effect_seq",
            ActionSequence,
            "source_fighter_id",
            "target_fighter_id",
            "kind",
            "source_kind",
            "resolution",
            .. Resources,
            "hp_max",
            "critical",
            "defending",
            "caused_ko",
        ],
        ["C09"] = ["turn_seq", FighterId, ActionSequence, "started_at", "ended_at", "resolution"],
        ["C10"] =
        [
            .. Closure,
            "fighter_count",
            "start_count",
            "action_count",
            "effect_count",
            "skill_count",
            "item_use_count",
            "turn_count",
        ],
        ["D03"] =
        [
            "from_floor_number",
            "to_floor_number",
            "participants",
            "transition_id",
            "transition_seq",
        ],
        ["D05"] = ["opener_hero_id", "chest_id", Floor, "room_key"],
        ["D06"] = [Floor, "rooms", "chests"],
        ["D07"] = [HeroId, Floor, "room_key", "is_ghost", "movement_seq"],
        ["D08"] = [HeroId, Floor, "steps"],
        ["D09"] = ["encounter_id", Floor, "initiator_hero_id", "guardian_role", "mobs"],
        ["D11"] = [HeroId, "effect_id", "seq", "source_kind", .. Resources],
        ["D10"] = ["transition_id", HeroId, Floor, "gate_seq", "is_ghost", "party_size"],
        ["D13"] = [HeroId, "interval_seq", "started_at", "ended_at", "state", "policy_version"],
        ["D14"] = [.. Closure, "expected_combat_ids", "streams"],
        ["R02"] =
        [
            "grant_line_id",
            "reward_id",
            "item_id",
            Quantity,
            "grant_seq",
            "acquisition_kind",
            "rarity",
        ],
        ["R03"] = ["chest_id", "reward_id"],
        ["R04"] = ["claim_id", "reward_id", "chest_id", "status", Revision, "transferred_line_ids"],
        ["R06"] = ["change_id", "equipment_seq", "slots"],
        ["R07"] = ["use_id", "item_id", "context", Quantity, "use_seq", "effect_codes", "is_flask"],
        ["R08"] = ["snapshot_id", .. Closure, "allowed_slots", "slots"],
        ["R13"] =
        [
            .. Closure,
            "use_count",
            "refill_count",
            "combat_use_count",
            "exploration_use_count",
            "gear_change_count",
            "grant_line_count",
            "last_use_seq",
            "last_gear_seq",
            "last_grant_seq",
        ],
        ["R15"] = ["refill_id", "stacks"],
    };

    internal static bool IsValid(TypedEvidenceBatch batch, ProducerSquad squad)
    {
        if ((squad == ProducerSquad.Combat) != batch.HasCombatId || batch.Records.Count == 0)
            return false;
        try
        {
            foreach (var record in batch.Records)
            {
                using var doc = JsonDocument.Parse(CollectionRecords.WriteEvidence(record));
                if (
                    !ValidRow(
                        doc.RootElement,
                        batch.RunId,
                        batch.HeroId,
                        batch.PlayerId,
                        batch.CombatId,
                        squad
                    )
                )
                    return false;
            }
            return true;
        }
        catch (Exception e)
            when (e
                    is JsonException
                        or InvalidOperationException
                        or FormatException
                        or ArgumentException
            )
        {
            return false;
        }
    }

    internal static bool IsValid(EvidenceBatch batch, ProducerSquad squad)
    {
        if ((squad == ProducerSquad.Combat) != batch.HasCombatId)
            return false;
        try
        {
            using var document = JsonDocument.Parse(
                batch.RecordsJson,
                new JsonDocumentOptions { MaxDepth = 10, AllowDuplicateProperties = false }
            );
            var rows = document.RootElement;
            return rows.ValueKind == JsonValueKind.Array
                && rows.GetArrayLength() > 0
                && rows.EnumerateArray()
                    .All(row =>
                        ValidRow(
                            row,
                            batch.RunId,
                            batch.HeroId,
                            batch.PlayerId,
                            batch.CombatId,
                            squad
                        )
                    );
        }
        catch (Exception e)
            when (e is JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    private static bool ValidRow(
        JsonElement row,
        string runId,
        string heroId,
        string playerId,
        string combatId,
        ProducerSquad squad
    )
    {
        if (
            row.ValueKind != JsonValueKind.Object
            || !row.TryGetProperty("event", out var code)
            || code.GetString() is not { } kind
            || !Required.TryGetValue(kind, out var fields)
        )
            return false;
        if (
            !fields.All(name =>
                row.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            )
            || (
                row.TryGetProperty("run_id", out var run)
                    ? run.GetString() != runId
                    : kind != "R06" || runId.Length != 0
            )
            || !row.TryGetProperty("occurred_at", out var time)
            || time.ValueKind != JsonValueKind.String
            || !ValidValues(row)
        )
            return false;
        if (kind == "C07" && !row.GetProperty("applied").GetBoolean())
            return false;
        if (kind is "C04" or "R02" or "R07" && row.GetProperty(Quantity).GetInt64() < 1)
            return false;
        return MatchesScope(row, heroId, playerId, combatId, squad, kind[0]);
    }

    private static bool MatchesScope(
        JsonElement row,
        string heroId,
        string playerId,
        string combatId,
        ProducerSquad squad,
        char group
    )
    {
        if (squad == ProducerSquad.Rewards)
            return group == 'R'
                && row.TryGetProperty(HeroId, out var hero)
                && hero.GetString() == heroId
                && (
                    !row.TryGetProperty("player_id", out var owner) || owner.GetString() == playerId
                );
        if (!row.TryGetProperty("stream_seq", out var seq) || seq.GetInt64() < 1)
            return false;
        if (squad == ProducerSquad.Dungeon)
            return group == 'D';
        return group == 'C'
            && row.TryGetProperty("combat_id", out var combat)
            && combat.GetString() == combatId;
    }

    internal static bool ValidValues(JsonElement obj)
    {
        foreach (var field in obj.EnumerateObject())
        {
            if (field.Name.Contains('\0'))
                return false;
            if (field.Value.ValueKind == JsonValueKind.Null)
                continue;
            if (!ValidValue(field.Name, field.Value))
                return false;
        }
        return true;
    }

    private static bool ValidValue(string name, JsonElement value)
    {
        if (
            name
            is "effects"
                or "steps"
                or "fighters"
                or "targets"
                or "rooms"
                or "participants"
                or "chests"
                or "mobs"
                or "streams"
                or "slots"
                or "stacks"
        )
            return value.ValueKind == JsonValueKind.Array
                && value
                    .EnumerateArray()
                    .All(v => v.ValueKind == JsonValueKind.Object && ValidValues(v));
        if (
            name
            is "effect_codes"
                or "allowed_slots"
                or "transferred_line_ids"
                or "expected_combat_ids"
        )
            return value.ValueKind == JsonValueKind.Array
                && value
                    .EnumerateArray()
                    .All(v => v.ValueKind == JsonValueKind.String && ValidValue("", v));
        if (
            name
            is Complete
                or "is_simulated"
                or "rank_known"
                or "effects_verified"
                or "applied"
                or "caused_ko"
                or "critical"
                or "crit_eligible"
                or "dodge_eligible"
                or "defending"
                or "accessible"
                or "is_ghost"
                or "is_weapon"
                or "is_flask"
        )
            return value.ValueKind is JsonValueKind.True or JsonValueKind.False;
        if (name is "valid_from" or "valid_to" || name.EndsWith("_at", StringComparison.Ordinal))
            return IsUtc(value);
        return ValidScalar(name, value);
    }

    private static bool IsUtc(JsonElement value) =>
        value.ValueKind == JsonValueKind.String
        && value.TryGetDateTimeOffset(out var at)
        && at.Offset == TimeSpan.Zero
        && (
            value.GetString()!.EndsWith('Z')
            || value.GetString()!.EndsWith("+00:00", StringComparison.Ordinal)
        );

    private static bool ValidScalar(string name, JsonElement value)
    {
        if (
            name.EndsWith("_seq", StringComparison.Ordinal)
            || name.EndsWith("_count", StringComparison.Ordinal)
            || name
                is "hp_before"
                    or "hp_after"
                    or "hp_max"
                    or "hp_start"
                    or "mana_before"
                    or "mana_after"
                    or "mana_spent"
                    or "party_size"
                    or "amount"
                    or Quantity
                    or Revision
                    or "count"
                    or "seq"
                    or "heal_potential"
                    or "raw_amount"
                    or "before_guard"
                    or "after_defense"
                    or Floor
                    or "from_floor_number"
                    or "to_floor_number"
        )
            return value.ValueKind == JsonValueKind.Number
                && value.TryGetInt64(out long n)
                && n >= 0;
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetDecimal(out _),
            JsonValueKind.String => !value.GetString()!.Contains('\0'),
            JsonValueKind.Object => ValidValues(value),
            JsonValueKind.Array => value.EnumerateArray().All(v => ValidValue("", v)),
            _ => true,
        };
    }
}
