using System.Globalization;
using System.Text.Json;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.ValueObjects;

namespace Leaderboard.Infrastructure.Statistics;

internal sealed record Observation(int Number, string? Label, string? Value, bool Partial = false);

internal static class ExplorerCatalogue
{
    private sealed record Section(
        int Category,
        string Fr,
        string En,
        string Scope,
        Metric[] Metrics
    );

    private sealed record Metric(int Number, string Key, string Fr, string En, string Unit);

    private static readonly Section[] Categories = JsonSerializer.Deserialize<Section[]>(
        Read("Catalogue.json"),
        JsonSerializerOptions.Web
    )!;
    private static readonly Dictionary<int, string> Queries = Categories.ToDictionary(
        section => section.Category,
        section => Read($"Queries.{section.Category:D2}.sql")
    );

    private static string Read(string resource)
    {
        using var stream = typeof(ExplorerCatalogue).Assembly.GetManifestResourceStream(
            $"Leaderboard.Infrastructure.Statistics.{resource}"
        ) ?? throw new InvalidDataException($"Missing statistics resource {resource}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static string Query(int category) => Queries[category];

    public static Dictionary<string, int> MissingCounters(int category, List<Observation> rows) =>
        Categories
            .Single(section => section.Category == category)
            .Metrics.Where(metric =>
                HeroCounterDefinition.All.Any(counter => counter.Key == metric.Key)
                && !rows.Exists(row => row.Number == metric.Number && row.Value != null)
            )
            .ToDictionary(metric => metric.Key, metric => metric.Number);

    public static StatisticsExplorer Build(
        StatisticsRequest request,
        DateTimeOffset? asOf,
        IEnumerable<Observation> rows
    )
    {
        var readings = rows.ToLookup(row => row.Number);
        bool french = request.Locale == "fr";
        var items =
            from section in Categories
            from metric in section.Metrics
            let observations = readings[metric.Number]
            let values = observations
                .Where(row => row.Value != null)
                .Select(row => new StatisticReading(row.Label, Format(metric.Unit, row.Value!)))
                .ToArray()
            select new ExplorerStatistic(
                metric.Number,
                metric.Key,
                french ? metric.Fr : metric.En,
                section.Category,
                french ? section.Fr : section.En,
                section.Scope,
                metric.Unit,
                Status(section.Category == request.Category, values.Length, observations),
                values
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
