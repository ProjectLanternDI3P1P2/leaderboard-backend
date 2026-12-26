using System.Globalization;
using System.Text.Json;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.ValueObjects;

namespace Leaderboard.Infrastructure.Statistics;

internal sealed record Observation(
    string Key,
    string? Label,
    string? Value,
    bool Partial = false,
    bool NotOccurred = false
);

internal sealed record ExplorerQuery(string Sql, string? Labels);

internal static class ExplorerCatalogue
{
    private sealed record Section(
        int Category,
        string Label,
        string Scope,
        Metric[] Metrics,
        Dictionary<string, Dictionary<string, string>>? BreakdownLabels
    );

    private sealed record Metric(int Number, string Key, string Label, string Unit);

    private static readonly Section[] Categories = JsonSerializer.Deserialize<Section[]>(
        Read("Catalogue.json"),
        JsonSerializerOptions.Web
    )!;
    private static readonly Dictionary<int, ExplorerQuery> Queries = Categories.ToDictionary(
        section => section.Category,
        CreateQuery
    );

    private static ExplorerQuery CreateQuery(Section section)
    {
        var labels = section.BreakdownLabels;
        if (section.Category == StatisticsRequest.RankingCategory)
        {
            labels = labels == null ? [] : new(labels);
            labels["scoreComponents"] = RankingCatalogue.Default.Statistics.ToDictionary(
                statistic => statistic.Key,
                statistic => statistic.Label
            );
        }

        return new(
            Read($"Queries.{section.Category:D2}.sql"),
            labels == null ? null : JsonSerializer.Serialize(labels)
        );
    }

    private static string Read(string resource)
    {
        using var stream = typeof(ExplorerCatalogue).Assembly.GetManifestResourceStream(
            $"Leaderboard.Infrastructure.Statistics.{resource}"
        ) ?? throw new InvalidDataException($"Missing statistics resource {resource}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static ExplorerQuery Query(int category) => Queries[category];

    public static HashSet<string> MissingCounters(int category, List<Observation> rows) =>
        Categories
            .Single(section => section.Category == category)
            .Metrics.Where(metric =>
                HeroCounterDefinition.All.Any(counter => counter.Key == metric.Key)
                && !rows.Exists(row => row.Key == metric.Key && row.Value != null)
            )
            .Select(metric => metric.Key)
            .ToHashSet(StringComparer.Ordinal);

    public static StatisticsExplorer Build(
        StatisticsRequest request,
        DateTimeOffset? asOf,
        IEnumerable<Observation> rows
    )
    {
        var readings = rows.ToLookup(row => row.Key, StringComparer.Ordinal);
        var items =
            from section in Categories
            from metric in section.Metrics
            let requested = section.Category == request.Category
            let observations = readings[metric.Key]
            let values = observations
                .Where(row => row.Value != null)
                .Select(row => new StatisticReading(row.Label, Format(metric.Unit, row.Value!)))
                .ToArray()
            select new ExplorerStatistic(
                metric.Number,
                metric.Key,
                metric.Label,
                section.Category,
                section.Label,
                section.Scope,
                metric.Unit,
                Status(requested, values.Length, observations),
                values,
                requested && values.Length == 0 && observations.Any(row => row.NotOccurred)
            );
        return new(request.HeroId, asOf, request.Category, items.ToArray());
    }

    private static string Status(bool requested, int count, IEnumerable<Observation> rows)
    {
        if (!requested)
            return "notRequested";
        if (count == 0)
            return "unavailable";
        return rows.Any(row => row.Partial) ? "partial" : "available";
    }

    private static string Format(string unit, string value) =>
        unit == "date"
            ? DateTimeOffset
                .Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal)
                .ToString("O", CultureInfo.InvariantCulture)
            : value;
}
