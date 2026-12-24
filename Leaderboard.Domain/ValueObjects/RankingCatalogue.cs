using System.Text.Json;

namespace Leaderboard.Domain.ValueObjects;

public sealed record RankingStatistic(
    string Key,
    string Label,
    bool Sortable = false,
    bool Counted = false,
    int Multiplier = 1
)
{
    // Coverage describes the source, independently of whether a player has a positive value.
    public bool Covered { get; init; } =
        Key
            is RankingCatalogue.TotalXp
                or RankingCatalogue.Level
                or RankingCatalogue.WinRate
                or RankingCatalogue.LastActivity
        || HeroCounterDefinition.All.Any(counter => counter.Key == Key);
}

public sealed record ScoreRule(bool? Counted = null, int? Multiplier = null);

/// <summary>One set of scoring rules per publication. Sort and score eligibility are independent.</summary>
public sealed class RankingCatalogue
{
    public const string Score = "score";
    public const string TotalXp = "total-xp";
    public const string Level = "level";
    public const string WinRate = "win-rate";
    public const string LastActivity = "last-activity";

    private static readonly RankingStatistic[] Definitions =
    [
        new(Score, "Score", Sortable: true),
        new(TotalXp, "Total XP", Sortable: true, Counted: true),
        new(Level, "Level", Sortable: true),
        new(WinRate, "Win rate", Sortable: true),
        new(LastActivity, "Last activity", Sortable: true),
        new(HeroCounterDefinition.DungeonsCompleted, "Dungeons won", true, true, 50),
        new(HeroCounterDefinition.BossesKilled, "Bosses killed", Counted: true, Multiplier: 5),
        new(
            HeroCounterDefinition.SecondaryBossesKilled,
            "Secondary bosses killed",
            Counted: true,
            Multiplier: 2
        ),
        new(HeroCounterDefinition.GamesCompleted, "Games completed"),
        new(HeroCounterDefinition.LobbiesJoined, "Lobbies joined"),
        new(HeroCounterDefinition.DungeonsStarted, "Dungeons started"),
        new(HeroCounterDefinition.RunsInParty, "Runs in a group"),
        new(HeroCounterDefinition.RunsSolo, "Runs alone"),
        new("games_played", "Games played"),
        new("rooms_explored", "Rooms explored"),
        new("chests_opened", "Chests opened"),
        new("combats_fought", "Combats fought"),
        new("combats_won", "Combats won"),
        new("actions_performed", "Actions performed"),
        new("consumables_used", "Consumables used"),
        new("rewards_earned", "Rewards earned"),
        new("items_consumed", "Items consumed"),
        new("purchases_made", "Purchases made"),
        new("equipment_changes", "Equipment changes"),
    ];

    public static RankingCatalogue Default { get; } = new();

    // Before the first v5 publication, existing snapshots still rank by XP alone.
    private static readonly RankingCatalogue Legacy = new(
        Definitions
            .Where(item => item.Counted && item.Key != TotalXp)
            .ToDictionary(item => item.Key, _ => new ScoreRule(false))
    );

    public IReadOnlyList<RankingStatistic> Statistics { get; }
    public string Rules { get; }

    public RankingCatalogue(IReadOnlyDictionary<string, ScoreRule>? rules = null)
    {
        var statistics = Definitions.ToDictionary(
            item => item.Key,
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var (key, rule) in rules ?? new Dictionary<string, ScoreRule>())
        {
            if (!statistics.TryGetValue(key, out var item) || !HasProjectedValue(item.Key))
                throw new ArgumentException($"Unsupported score input '{key}'.", nameof(rules));
            if (rule.Multiplier is < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(rules),
                    $"Negative multiplier for '{key}'."
                );
            statistics[key] = item with
            {
                Counted = rule.Counted ?? item.Counted,
                Multiplier = rule.Multiplier ?? item.Multiplier,
            };
        }
        statistics[Score] = statistics[Score] with
        {
            Covered = statistics.Values.All(item =>
                !item.Counted || item.Multiplier == 0 || item.Covered
            ),
        };
        Statistics = statistics.Values.ToArray();
        // Keep only deviations from the v5 definitions in the pointer read with each ranking row.
        Rules = JsonSerializer.Serialize(
            Statistics
                .Where(s => s.Key != Score)
                .Except(Definitions)
                .ToDictionary(s => s.Key, s => new ScoreRule(s.Counted, s.Multiplier))
        );
    }

    public static RankingCatalogue Published(string? rules)
    {
        if (rules is null)
            return Legacy;
        if (rules == Default.Rules)
            return Default;
        return new RankingCatalogue(
            JsonSerializer.Deserialize<Dictionary<string, ScoreRule>>(rules)
        );
    }

    // Display-only and development counters cannot silently contribute zero in the warehouse.
    private static bool HasProjectedValue(string key) =>
        key
            is TotalXp
                or Level
                or HeroCounterDefinition.BossesKilled
                or HeroCounterDefinition.SecondaryBossesKilled
        || HeroCounterDefinition.All.Any(counter => counter.Key == key);

    public static bool IsSortable(string key) => Definitions.Any(s => s.Key == key && s.Sortable);

    public int Weight(string key)
    {
        var item = Statistics.Single(s => s.Key == key);
        return item.Counted ? item.Multiplier : 0;
    }
}
