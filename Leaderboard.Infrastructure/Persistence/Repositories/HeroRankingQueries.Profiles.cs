using System.Data;
using System.Text.Json;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Domain.Entities;
using Leaderboard.Infrastructure.ExternalServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Leaderboard.Infrastructure.Persistence.Repositories;

public sealed partial class HeroRankingQueries
{
    public async Task<ProfileResult> GetProfileAsync(
        ProfileRequest request,
        CancellationToken cancellationToken
    )
    {
        if (
            environment?.IsDevelopment() == true
            && !await ActiveGeneration().AnyAsync(cancellationToken)
        )
        {
            var demo = await ReadDemoProfileAsync(request, cancellationToken);
            if (demo is not null || useDemoRanking)
                return new(demo);
        }

        if (profiles is null)
            return new(null, true);

        PublicPlayer? player;
        try
        {
            player = await profiles.ReadPublicPlayerAsync(request.PlayerId, cancellationToken);
        }
        catch (Exception ex)
            when (ex is HttpRequestException or JsonException or InvalidDataException
                || ex is OperationCanceledException && !cancellationToken.IsCancellationRequested
            )
        {
            return new(null, true);
        }
        if (player is null)
            return new(null);

        // Only the active roster from Player may be used for profile and history reads.
        var ids = player.Heroes.Select(hero => hero.HeroId.ToString("D")).ToArray();
        if (request.HeroId is not null && !ids.Contains(request.HeroId))
            return new(null);

        await using var snapshot = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            cancellationToken
        );
        var stats = await ReadProfileStatsAsync(ids, cancellationToken);
        var heroes = player
            .Heroes.Select(hero =>
            {
                string id = hero.HeroId.ToString("D");
                var row = stats.GetValueOrDefault(id);
                return new ProfileHero(
                    id,
                    hero.Name,
                    hero.ClassName,
                    hero.Level,
                    row?.TotalXp ?? 0,
                    row?.Rank,
                    row?.Runs ?? 0,
                    row?.Victories ?? 0,
                    row?.BossesDefeated ?? 0
                );
            })
            .ToArray();
        var history = await ReadRunsAsync(
            request.HeroId is null ? ids : [request.HeroId],
            request.Outcome,
            request.Party,
            request.Page,
            ProfileRequest.PageSize,
            cancellationToken
        );
        bool covered = await HasBossCoverageAsync(cancellationToken);
        await snapshot.CommitAsync(cancellationToken);

        return new(
            new PlayerProfile(
                player.DisplayName,
                player.PublicHandle,
                player.NewGamePlusLevel,
                player.Counters.CompletedSessionCount,
                heroes,
                history.Runs,
                history.TotalCount,
                request.Page,
                ProfileRequest.PageSize,
                false,
                player.PublicHandle
            )
            {
                BossesCovered = covered,
            }
        );
    }

    private sealed record RankRow(long? Rank, long RankedHeroes);

    public async Task<HeroRankPosition> GetRankPositionAsync(
        string heroId,
        CancellationToken cancellationToken
    )
    {
        // The same order as the profile and the public table: score, else experience, then hero id.
        RankRow row = await dbContext
            .Database.SqlQuery<RankRow>(
                $"""
                WITH ranked AS (
                    SELECT h.hero_id, row_number() OVER (
                        ORDER BY coalesce(h.score, h.total_xp) DESC, h.hero_id COLLATE "C"
                    ) AS rank
                    FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id = s.active_generation_id
                    WHERE h.total_xp > 0 OR h.score > 0
                )
                SELECT (SELECT rank FROM ranked WHERE hero_id = {heroId}) AS "Rank",
                       (SELECT count(*) FROM ranked) AS "RankedHeroes"
                """
            )
            .SingleAsync(cancellationToken);
        return new HeroRankPosition(row.Rank, row.RankedHeroes);
    }

    private sealed record ProfileStats(
        string HeroId,
        long TotalXp,
        long? Rank,
        long Runs,
        long Victories,
        long BossesDefeated
    );

    // Rank before narrowing to this roster. Include active heroes with no score or no XP yet.
    private Task<Dictionary<string, ProfileStats>> ReadProfileStatsAsync(
        string[] ids,
        CancellationToken token
    ) =>
        dbContext
            .Database.SqlQuery<ProfileStats>(
                $"""
                WITH ranked AS (
                    SELECT h.hero_id, h.total_xp, row_number() OVER (
                        ORDER BY coalesce(h.score, h.total_xp) DESC, h.hero_id COLLATE "C"
                    ) AS rank
                    FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id = s.active_generation_id
                    WHERE h.total_xp > 0 OR h.score > 0
                )
                SELECT ids.hero_id AS "HeroId", coalesce(r.total_xp, 0) AS "TotalXp", r.rank AS "Rank",
                       coalesce(d.games_completed, 0) AS "Runs", coalesce(d.dungeons_completed, 0) AS "Victories",
                       coalesce(d.bosses_killed, 0) AS "BossesDefeated"
                FROM unnest({ids}) ids(hero_id) CROSS JOIN warehouse_state s
                LEFT JOIN ranked r ON r.hero_id = ids.hero_id
                LEFT JOIN warehouse_hero_dungeon_statistics d ON d.generation_id = s.active_generation_id
                    AND d.hero_id = ids.hero_id
                """
            )
            .ToDictionaryAsync(row => row.HeroId, token);

    private sealed record RunPage(IReadOnlyList<HeroRun> Runs, long TotalCount, long DeepestFloor);

    private sealed record HistoryRow(
        string? HeroId,
        string? Outcome,
        long? FinalFloor,
        DateTimeOffset? EndedAt,
        long Xp,
        long TotalCount,
        long DeepestFloor,
        long PartySize,
        string? Teammates
    );

    private sealed record TeammateRow(string HeroId, string HeroName, string PublicHandle);

    // Match the warehouse counter semantics. A starting hero absent from a winning
    // roster played the run but did not win. Only fetch XP for the requested page.
    private async Task<RunPage> ReadRunsAsync(
        string[] ids,
        string? outcome,
        string? party,
        int page,
        int size,
        CancellationToken token
    )
    {
        var rows = await dbContext
            .Database.SqlQuery<HistoryRow>(
                $"""
                WITH matches AS (
                    SELECT p.hero_id, e.message_id, e.dungeon_id, e.game_session_id, e.ended_at, e.final_floor,
                           CASE WHEN e.abandoned THEN 'abandoned'
                                WHEN bool_or(e.won AND e.hero_id = p.hero_id) THEN 'victory'
                                ELSE 'defeat' END AS outcome
                    FROM warehouse_state s
                    JOIN warehouse_run_participants p ON p.generation_id = s.history_generation_id
                    JOIN warehouse_run_participants e ON e.generation_id = p.generation_id
                        AND e.dungeon_id = p.dungeon_id AND e.game_session_id = p.game_session_id
                        AND (p.won IS NULL OR p.message_id = e.message_id)
                    WHERE p.hero_id = ANY({ids}) AND e.ended_at IS NOT NULL
                    GROUP BY p.hero_id, e.message_id, e.dungeon_id, e.game_session_id, e.ended_at, e.final_floor, e.abandoned
                ), sized AS (
                    -- How many heroes the run started with: the starting roster, not who finished.
                    SELECT m.*, (
                        SELECT count(DISTINCT st.hero_id) FROM warehouse_state hs
                        JOIN warehouse_run_participants st ON st.generation_id = hs.history_generation_id
                        WHERE st.dungeon_id = m.dungeon_id AND st.game_session_id = m.game_session_id
                          AND st.won IS NULL
                    ) AS party_size
                    FROM matches m
                ), filtered AS (
                    SELECT * FROM sized WHERE outcome = coalesce({outcome}::text, outcome)
                      AND ({party}::text IS NULL
                           OR ({party}::text = 'solo' AND party_size <= 1)
                           OR ({party}::text = 'group' AND party_size >= 2))
                ), page AS (
                    SELECT * FROM filtered ORDER BY ended_at DESC, message_id, hero_id
                    LIMIT {size} OFFSET {((long)page - 1) * size}
                )
                SELECT p.hero_id AS "HeroId", p.outcome AS "Outcome", p.final_floor AS "FinalFloor",
                       p.ended_at AS "EndedAt", totals.count AS "TotalCount", totals.deepest AS "DeepestFloor",
                       greatest(p.party_size, 1)::bigint AS "PartySize",
                       -- The other heroes of the run: only those whose player has a public handle.
                       (SELECT json_agg(json_build_object(
                                   'heroId', t.hero_id, 'heroName', r.hero_name, 'publicHandle', r.public_handle
                               ) ORDER BY t.hero_id)::text
                        FROM warehouse_state hs
                        JOIN warehouse_run_participants t ON t.generation_id = hs.history_generation_id
                        JOIN warehouse_hero_rankings r ON r.generation_id = hs.active_generation_id AND r.hero_id = t.hero_id
                        WHERE t.dungeon_id = p.dungeon_id AND t.game_session_id = p.game_session_id
                          AND t.won IS NULL AND t.hero_id <> p.hero_id
                          AND r.public_handle IS NOT NULL) AS "Teammates",
                       coalesce((SELECT sum(a.amount)::bigint FROM hero_xp_awards a
                           WHERE a.run_id = p.dungeon_id AND a.session_id = p.game_session_id
                             AND a.hero_id::text = p.hero_id AND a.combat_id IS NOT NULL), 0) AS "Xp"
                FROM (SELECT count(*) AS count, coalesce(max(final_floor), 0) AS deepest FROM filtered) totals
                LEFT JOIN page p ON true ORDER BY p.ended_at DESC, p.message_id, p.hero_id
                """
            )
            .ToListAsync(token);
        var runs = rows.Where(row => row.HeroId is not null)
            .Select(row => new HeroRun(
                row.Outcome!,
                row.HeroId!,
                row.FinalFloor!.Value,
                row.Xp,
                row.EndedAt!.Value,
                (int)row.PartySize,
                ReadTeammates(row.Teammates)
            ))
            .ToArray();
        return new(runs, rows[0].TotalCount, rows[0].DeepestFloor);
    }

    private static IReadOnlyList<RunTeammate> ReadTeammates(string? json) =>
        json is null
            ? []
            :
            [
                .. (
                    JsonSerializer.Deserialize<TeammateRow[]>(
                        json,
                        new JsonSerializerOptions(JsonSerializerDefaults.Web)
                    ) ?? []
                ).Select(row => new RunTeammate(row.HeroId, row.HeroName, row.PublicHandle)),
            ];

    private async Task<PlayerProfile?> ReadDemoProfileAsync(
        ProfileRequest request,
        CancellationToken token
    )
    {
        var data = await ReadRankingAsync("all-time", token);
        if (data.IsEventProjection)
            return null;
        var roster = data
            .Heroes.Where(row => row.Hero.PlayerId == request.PlayerId)
            .Select(row => row.Hero)
            .ToArray();
        var selected = roster
            .Where(hero => request.HeroId is null || hero.HeroId == request.HeroId)
            .ToArray();
        if (selected.Length == 0)
            return null;
        var ranks = Rank(data.Heroes, null, "score").ToDictionary(row => row.HeroId);
        var heroes = roster
            .Select(hero =>
            {
                long wins = (long)Math.Floor(hero.Runs * hero.WinRate);
                return new ProfileHero(
                    hero.HeroId,
                    hero.HeroName,
                    hero.HeroClass,
                    hero.Level,
                    hero.AllTimeXp,
                    ranks[hero.HeroId].Rank,
                    hero.Runs,
                    wins,
                    wins
                );
            })
            .ToArray();
        var history = PageDemoRuns(
            selected,
            request.Outcome,
            request.Page,
            ProfileRequest.PageSize
        );
        return new PlayerProfile(
            roster[0].PlayerName ?? "Demo player",
            null,
            roster.Max(h => h.Level) / 30,
            roster.Sum(h => h.Runs),
            heroes,
            history.Runs,
            history.TotalCount,
            request.Page,
            ProfileRequest.PageSize,
            true,
            request.PlayerId
        );
    }

    private static RunPage PageDemoRuns(HeroRanking[] heroes, string? outcome, int page, int size)
    {
        var runs = heroes
            .SelectMany(hero =>
                Enumerable
                    .Range(0, hero.Runs)
                    .Select(index =>
                    {
                        bool won = index < (int)Math.Floor(hero.Runs * hero.WinRate);
                        bool abandoned = !won && index % 3 == 0;
                        return new HeroRun(
                            won ? "victory"
                                : abandoned ? "abandoned"
                                : "defeat",
                            hero.HeroId,
                            won ? 4
                                : abandoned ? 1
                                : 2,
                            won ? 1200
                                : abandoned ? 0
                                : 400,
                            (hero.LastActivityAt ?? hero.SeededAt).AddHours(-4 * index)
                        );
                    })
            )
            .Where(run => outcome is null || run.Outcome == outcome)
            .OrderByDescending(run => run.EndedAt)
            .ThenBy(run => run.HeroId, StringComparer.Ordinal)
            .ToArray();
        return new(
            runs.Skip((int)Math.Min(int.MaxValue, (long)(page - 1) * size)).Take(size).ToArray(),
            runs.Length,
            runs.Length == 0 ? 0 : runs.Max(run => run.FinalFloor)
        );
    }
}
