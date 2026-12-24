using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Google.Protobuf;
using Leaderboard.Contracts.Collection.V1;

namespace Leaderboard.Test.Collection;

public sealed class ItemEffectPrecisionTests
{
    [Theory]
    [InlineData("9999999999999999.99", 999_999_999_999_999_999L)]
    [InlineData("-9999999999999999.99", -999_999_999_999_999_999L)]
    [InlineData("90071992547409.93", 9_007_199_254_740_993L)]
    [InlineData("0.010", 1L)]
    [InlineData("1e-2", 1L)]
    [InlineData("-12.50", -1250L)]
    [InlineData("0", 0L)]
    public void Debit_and_catalogue_keep_exact_hundredths_through_binary_and_storage(
        string value,
        long expected
    )
    {
        var debit = CollectionRecords.ReadEvidence(Debit(value));
        var catalogue = CollectionRecords.ReadContext(Catalogue(value));
        debit = EvidenceRecord.Parser.ParseFrom(debit.ToByteArray());
        catalogue = TypedContext.Parser.ParseFrom(catalogue.ToByteArray());

        var effects = catalogue.R09.Items[1].Effects;
        Assert.Empty(catalogue.R09.Items[0].Effects);
        Assert.True(debit.R07.Effects[0].HasValueHundredths);
        Assert.Equal(expected, debit.R07.Effects[0].ValueHundredths);
        Assert.Equal(expected, effects[1].ValueHundredths);
        Assert.Equal(125L, effects[0].ValueHundredths);
        Assert.Equal("percent", effects[1].ValueType);
        Assert.Equal("regen_hp", effects[1].EffectCode);
        Assert.Equal(3u, effects[1].DurationTurns);

        var storedDebit = CollectionRecords.WriteEvidence(debit);
        var storedCatalogue = CollectionRecords.WriteContext(catalogue);
        Assert.DoesNotContain("hundredths", storedDebit);
        Assert.DoesNotContain("hundredths", storedCatalogue);
        var actualDebit = JsonNode.Parse(storedDebit)!["effects"]![0]!["value"]!;
        var actualCatalogue = JsonNode.Parse(storedCatalogue)!["items"]![1]!["effects"]![1]![
            "value"
        ]!;
        var amount = decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
        Assert.Equal(amount, actualDebit.GetValue<decimal>());
        Assert.Equal(amount, actualCatalogue.GetValue<decimal>());
        Assert.Equal(debit, CollectionRecords.ReadEvidence(storedDebit));
        Assert.Equal(catalogue, CollectionRecords.ReadContext(storedCatalogue));
    }

    [Theory]
    [InlineData("0.001")]
    [InlineData("-12.345")]
    [InlineData("1.000000000000000000000000000000001")]
    [InlineData("1e-100")]
    [InlineData("10000000000000000.00")]
    [InlineData("-10000000000000000.00")]
    [InlineData("1e100")]
    [InlineData("null")]
    [InlineData("false")]
    [InlineData("\"1.25\"")]
    [InlineData("1.25,\"value_hundredths\":125")]
    [InlineData("1.25,\"valueHundredths\":125")]
    public void Storage_rejects_invalid_magnitudes_in_both_shapes(string value)
    {
        Assert.Throws<JsonException>(() => CollectionRecords.ReadEvidence(Debit(value)));
        Assert.Throws<JsonException>(() => CollectionRecords.ReadContext(Catalogue(value)));
    }

    [Theory]
    [InlineData(1_000_000_000_000_000_000L)]
    [InlineData(-1_000_000_000_000_000_000L)]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void Wire_magnitudes_must_fit_the_storage_column(long hundredths)
    {
        var debit = CollectionRecords.ReadEvidence(Debit("1"));
        var catalogue = CollectionRecords.ReadContext(Catalogue("1"));
        debit.R07.Effects[0].ValueHundredths = hundredths;
        catalogue.R09.Items[1].Effects[1].ValueHundredths = hundredths;
        Assert.Throws<InvalidOperationException>(() => CollectionRecords.WriteEvidence(debit));
        Assert.Throws<InvalidOperationException>(() => CollectionRecords.WriteContext(catalogue));
    }

    [Fact]
    public void Missing_magnitude_stays_distinct_from_zero()
    {
        var debit = CollectionRecords.ReadEvidence(
            """{"event":"R07","effects":[{},{"value":0}]}"""
        );
        Assert.False(debit.R07.Effects[0].HasValueHundredths);
        Assert.True(debit.R07.Effects[1].HasValueHundredths);
        var effects = JsonNode.Parse(CollectionRecords.WriteEvidence(debit))!["effects"]!;
        Assert.Null(effects[0]!["value"]);
        Assert.Equal(0m, effects[1]!["value"]!.GetValue<decimal>());
    }

    private static string Debit(string value) => $$"""
        {"event":"R07","effects":[{"value":{{value}},"value_type":"flat"}]}
        """;

    private static string Catalogue(string value) => $$"""
        {"event":"R09","items":[{"effects":[]},{"effects":[
          {"value":1.25},{"value":{{value}},"value_type":"percent","effect_code":"regen_hp","duration_turns":3}
        ]}]}
        """;
}
