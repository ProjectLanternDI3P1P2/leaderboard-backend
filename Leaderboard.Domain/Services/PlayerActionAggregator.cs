using Leaderboard.Domain.ValueObjects;

namespace Leaderboard.Domain.Services;

/// <summary>
/// Sum direct counters per batch. Retain roster and outcome facts for reconciliation
/// across batch boundaries before the generation is published.
/// </summary>
public static class PlayerActionAggregator
{
    public static WarehouseDelta Aggregate(
        IEnumerable<PlayerAction> actions,
        int heroStatisticsVersion = HeroCounterDefinition.CurrentVersion
    )
    {
        List<PlayerAction> all = [];
        List<ContextFact> contexts = [];
        foreach (var action in actions)
        {
            if (action.ContextFact is { } fact)
                contexts.Add(fact);
            else
                all.Add(action);
        }
        var playerActions = all.Where(a => !a.IsEvidenceBatch && !a.IsBaseline)
            .DistinctBy(action => (action.MessageId, action.PlayerId, action.ActionType))
            .ToList();

        List<PlayerStatisticsDelta> players =
        [
            .. playerActions
                .GroupBy(action => action.PlayerId, StringComparer.Ordinal)
                .Select(group => new PlayerStatisticsDelta(
                    group.Key,
                    group.LongCount(),
                    group.Max(action => action.OccurredAt)
                )),
        ];

        List<PlayerActionStatisticsDelta> perAction =
        [
            .. playerActions
                .GroupBy(action => (action.PlayerId, action.ActionType))
                .Select(group => new PlayerActionStatisticsDelta(
                    group.Key.PlayerId,
                    group.Key.ActionType,
                    group.LongCount(),
                    group.Sum(action => action.Value)
                )),
        ];

        IEnumerable<HeroCounterDefinition> counters = HeroCounterDefinition.All.Where(counter =>
            counter.IntroducedInVersion <= heroStatisticsVersion
        );
        List<HeroCounterDelta> heroCounters = (
            from action in all
            where action.HeroId is not null
            join counter in counters on action.ActionType equals counter.EventType
            group action by (counter.Key, HeroId: action.HeroId) into hero
            select new HeroCounterDelta(hero.Key.Key, hero.Key.HeroId, hero.LongCount())
        ).ToList();

        if (heroStatisticsVersion >= HeroCounterDefinition.BossVersion)
        {
            AddKills(heroCounters, all, HeroCounterDefinition.BossesKilled, a => a.BossesKilled);
            AddKills(heroCounters, all, HeroCounterDefinition.SecondaryBossesKilled, a =>
                a.SecondaryBossesKilled
            );
        }

        if (heroStatisticsVersion >= HeroCounterDefinition.PartyVersion)
        {
            AddRunSizes(heroCounters, all);
        }

        return new WarehouseDelta(players, perAction)
        {
            Contexts = contexts,
            Facts = heroStatisticsVersion >= HeroCounterDefinition.FactVersion ? all : [],
            HeroCounters = heroCounters,
            Participations =
                heroStatisticsVersion >= HeroCounterDefinition.MatchVersion
                    ? [.. all.Select(action => action.Participation).OfType<RunParticipation>()]
                    : [],
        };
    }

    // A hero that starts a run counts it as a group run when it started with two heroes or more,
    // whoever finished it. A solo run is one that started with one.
    private static void AddRunSizes(List<HeroCounterDelta> counters, List<PlayerAction> actions) =>
        counters.AddRange(
            from action in actions
            where action.HeroId is not null && action.PartySize > 0
            group action by (
                Key: action.PartySize >= 2
                    ? HeroCounterDefinition.RunsInParty
                    : HeroCounterDefinition.RunsSolo,
                action.HeroId
            ) into hero
            select new HeroCounterDelta(hero.Key.Key, hero.Key.HeroId, hero.LongCount())
        );

    private static void AddKills(
        List<HeroCounterDelta> counters,
        List<PlayerAction> actions,
        string key,
        Func<PlayerAction, long> count
    ) =>
        counters.AddRange(
            from action in actions
            where action.HeroId is not null && count(action) > 0
            group action by action.HeroId into hero
            select new HeroCounterDelta(key, hero.Key, hero.Sum(count))
        );
}
