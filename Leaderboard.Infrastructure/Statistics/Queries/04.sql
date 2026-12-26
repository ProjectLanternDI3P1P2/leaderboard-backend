-- The dungeon difficulty fixed at launch is distinct from the hero's own
-- progression in Player. Missing historical levels do not imply level one.
WITH runs AS MATERIALIZED (
    SELECT r.* FROM warehouse_ranking_run_context r
    WHERE r.hero_id=@hero AND r.player_id=@player
), statistics AS (
    SELECT max(run_difficulty) FILTER (WHERE win) AS highest_win,max(run_difficulty) AS highest_played,
        count(*) FILTER (WHERE win AND run_difficulty>level_at_start) AS above_level,
        max(run_difficulty-level_at_start) FILTER (WHERE win AND run_difficulty>level_at_start) AS largest_gap,
        count(*) FILTER (WHERE win AND attempt=1 AND run_difficulty IS NOT NULL) AS first_try,
        bool_or(run_difficulty IS NULL) AS missing_difficulty,
        bool_or(status='incomplete' OR run_difficulty IS NULL) AS gaps,
        bool_or(win AND level_at_start IS NULL) AS missing_personal,
        count(*) FILTER (WHERE win AND run_difficulty IS NOT NULL AND level_at_start IS NOT NULL) AS comparable,
        count(*) FILTER (WHERE status='complete' AND run_difficulty IS NOT NULL) AS known_results,
        count(*) FILTER (WHERE win) AS wins,
        bool_and(status='complete') AS outcomes_complete
    FROM runs HAVING count(*)>0
), recent AS (
    SELECT to_char(started_at AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI:SS "UTC"')||
            ' · #'||row_number() OVER (ORDER BY started_at,message_id) AS run_label,
        run_difficulty,count(*) OVER ()>100 AS truncated
    FROM runs ORDER BY started_at DESC,message_id DESC LIMIT 100
), metrics(metric_key,label,value,partial) AS (
    SELECT v.metric_key,NULL::text,v.value,false
    FROM warehouse_ranking_hero_progression
    CROSS JOIN LATERAL (VALUES ('dungeon_level',dungeon_level::text),('difficulty_levels_gained',difficulty_levels_gained::text)) v(metric_key,value)
    WHERE hero_id=@hero
    UNION ALL
    SELECT 'run_difficulty',run_label,run_difficulty::text,truncated OR bool_or(run_difficulty IS NULL) OVER () FROM recent
    UNION ALL
    SELECT v.metric_key,NULL,v.value,v.partial
    FROM statistics CROSS JOIN LATERAL (VALUES
        ('highest_difficulty_won',highest_win::text,gaps),
        ('highest_difficulty_played',highest_played::text,missing_difficulty),
        ('above_level_wins',CASE WHEN comparable>0 OR (known_results>0 AND wins=0) THEN above_level::text END,
            gaps OR coalesce(missing_personal,false)),
        ('max_difficulty_gap_won',largest_gap::text,gaps OR coalesce(missing_personal,false)),
        ('first_try_difficulties',CASE WHEN known_results>0 THEN first_try::text END,gaps)
    ) v(metric_key,value,partial)
    UNION ALL
    SELECT v.metric_key,'Difficulty '||d.run_difficulty,
        v.value,s.gaps
    FROM (
        SELECT run_difficulty,count(*) FILTER (WHERE win) AS wins,avg(win::int) AS win_rate
        FROM runs WHERE status='complete' AND run_difficulty IS NOT NULL GROUP BY run_difficulty
    ) d CROSS JOIN statistics s
    CROSS JOIN LATERAL (VALUES ('difficulty_wins',d.wins::text),('difficulty_win_rate',d.win_rate::text)) v(metric_key,value)
), readings AS (
    SELECT metric_key,label,value,partial,false AS not_occurred FROM metrics WHERE value IS NOT NULL
    UNION ALL
    SELECT metric_key,NULL,NULL,false,true
    FROM statistics CROSS JOIN (VALUES ('highest_difficulty_won'),('max_difficulty_gap_won')) absent(metric_key)
    WHERE outcomes_complete AND wins=0
)
SELECT metric_key,label,value,partial,not_occurred FROM readings WHERE EXISTS (
    SELECT FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id=s.active_generation_id
    WHERE h.hero_id=@hero AND h.player_id=@player
)
ORDER BY metric_key,label DESC;
