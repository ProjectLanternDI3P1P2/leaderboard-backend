using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace Leaderboard.Contracts.Collection.V1;

/// <summary>Storage boundary for existing outbox rows and warehouse JSONB.
/// Only generated protobuf messages are published. Unknown outbox fields fail parsing.</summary>
public static class CollectionRecords
{
    // Reward stores both consumable and catalogue magnitudes as numeric(18,2).
    private const long MaxHundredths = 999_999_999_999_999_999L;

    private static readonly JsonFormatter Storage = new(
        new JsonFormatter.Settings(formatDefaultValues: true).WithPreserveProtoFieldNames(true)
    );

    public static EvidenceRecord ReadEvidence(string json) => Read<EvidenceRecord>(json);

    public static TypedContext ReadContext(string json) => Read<TypedContext>(json);

    public static string WriteEvidence(EvidenceRecord record) => Write(record);

    public static string WriteContext(TypedContext record) => Write(record);

    private static T Read<T>(string json)
        where T : IMessage<T>, new()
    {
        var row = JsonNode
            .Parse(
                json,
                documentOptions: new JsonDocumentOptions
                {
                    AllowDuplicateProperties = false,
                    MaxDepth = 10,
                }
            )
            ?.AsObject()
            ?? throw new JsonException("Missing stored record.");
        if (
            !row.Remove("event", out var value)
            || value?.GetValue<string>() is not { Length: 3 } code
        )
            throw new JsonException("Missing event code.");
        foreach (var effect in ItemEffects(code.ToUpperInvariant(), row))
            EncodeMagnitude(effect);
        var payload = new JsonObject { [code.ToLowerInvariant()] = row };
        return JsonParser.Default.Parse<T>(payload.ToJsonString());
    }

    private static string Write(IMessage record)
    {
        var field = record.Descriptor.Oneofs[0].Accessor.GetCaseFieldDescriptor(record)
            ?? throw new InvalidOperationException("A record payload is required.");
        var message = (IMessage)field.Accessor.GetValue(record);
        var row = JsonNode.Parse(Storage.Format(message))!.AsObject();
        // ProtoJSON quotes 64-bit integers. Preserve the warehouse's exact numeric
        // representation, in particular negative deltas and large account balances.
        foreach (var column in message.Descriptor.Fields.InFieldNumberOrder())
        {
            if (row[column.Name] is not { } node)
                continue;
            if (column.FieldType == FieldType.Int64)
                row[column.Name] = long.Parse(
                    node.GetValue<string>(),
                    CultureInfo.InvariantCulture
                );
            if (column.FieldType == FieldType.UInt64)
                row[column.Name] = ulong.Parse(
                    node.GetValue<string>(),
                    CultureInfo.InvariantCulture
                );
        }
        var code = field.Name.ToUpperInvariant();
        foreach (var effect in ItemEffects(code, row))
            DecodeMagnitude(effect);
        row["event"] = code;
        return row.ToJsonString();
    }

    private static IEnumerable<JsonObject> ItemEffects(string code, JsonObject row)
    {
        static IEnumerable<JsonObject> Effects(JsonObject item) =>
            item["effects"] is JsonArray effects ? effects.OfType<JsonObject>() : [];

        return code switch
        {
            "R07" => Effects(row),
            "R09" when row["items"] is JsonArray items => items
                .OfType<JsonObject>()
                .SelectMany(Effects),
            _ => [],
        };
    }

    private static void EncodeMagnitude(JsonObject effect)
    {
        // Accept only the storage spelling. A wire alias would bypass the scale check.
        if (effect.ContainsKey("value_hundredths") || effect.ContainsKey("valueHundredths"))
            throw new JsonException("Stored item effects require a decimal value.");
        if (!effect.Remove("value", out var node))
            return;

        // Decimal parsing alone can silently round an over-precise JSON number.
        // Compare with the original numeric token before scaling, including exponents.
        if (
            node is not JsonValue number
            || !number.TryGetValue<decimal>(out var value)
            || value is < -MaxHundredths / 100m or > MaxHundredths / 100m
            || decimal.Round(value, 2) != value
            || !JsonElement.DeepEquals(
                number.GetValue<JsonElement>(),
                JsonSerializer.SerializeToElement(value)
            )
        )
            throw new JsonException("Item effect value must fit numeric(18,2) without rounding.");
        effect["value_hundredths"] = ((long)(value * 100m)).ToString(CultureInfo.InvariantCulture);
    }

    private static void DecodeMagnitude(JsonObject effect)
    {
        if (!effect.Remove("value_hundredths", out var node))
            return;
        var amount = long.Parse(node!.GetValue<string>(), CultureInfo.InvariantCulture);
        if (amount is < -MaxHundredths or > MaxHundredths)
            throw new InvalidOperationException("Item effect value is outside numeric(18,2).");
        effect["value"] = amount / 100m;
    }
}
