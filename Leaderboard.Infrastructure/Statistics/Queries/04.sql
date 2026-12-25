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
), metrics(number,label,value,partial) AS (
    SELECT v.number,NULL::text,v.value,false
    FROM warehouse_ranking_hero_progression
    CROSS JOIN LATERAL (VALUES (80,dungeon_level::text),(89,difficulty_levels_gained::text)) v(number,value)
    WHERE hero_id=@hero
    UNION ALL
    SELECT 81,run_label,run_difficulty::text,truncated OR bool_or(run_difficulty IS NULL) OVER () FROM recent
    UNION ALL
    SELECT v.number,NULL,v.value,v.partial
    FROM statistics CROSS JOIN LATERAL (VALUES
        (82,highest_win::text,gaps),
        (83,highest_played::text,missing_difficulty),
        (86,CASE WHEN comparable>0 OR (known_results>0 AND wins=0) THEN above_level::text END,
            gaps OR coalesce(missing_personal,false)),
        (87,largest_gap::text,gaps OR coalesce(missing_personal,false)),
        (88,CASE WHEN known_results>0 THEN first_try::text END,gaps)
    ) v(number,value,partial)
    UNION ALL
    SELECT v.number,'Difficulty '||d.run_difficulty,
        v.value,s.gaps
    FROM (
        SELECT run_difficulty,count(*) FILTER (WHERE win) AS wins,avg(win::int) AS win_rate
        FROM runs WHERE status='complete' AND run_difficulty IS NOT NULL GROUP BY run_difficulty
    ) d CROSS JOIN statistics s
    CROSS JOIN LATERAL (VALUES (84,d.wins::text),(85,d.win_rate::text)) v(number,value)
), readings AS (
    SELECT number,label,value,partial,false AS not_occurred FROM metrics WHERE value IS NOT NULL
    UNION ALL
    SELECT number,NULL,NULL,false,true
    FROM statistics CROSS JOIN (VALUES (82),(87)) absent(number)
    WHERE outcomes_complete AND wins=0
)
SELECT number,label,value,partial,not_occurred FROM readings WHERE EXISTS (
    SELECT FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id=s.active_generation_id
    WHERE h.hero_id=@hero AND h.player_id=@player
)
ORDER BY number,label DESC;
