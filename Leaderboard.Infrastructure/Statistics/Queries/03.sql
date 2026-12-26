-- The XP ledger can be ahead of the published generation. Only include combat
-- credits whose award was actually received, including in the run denominators.
WITH hero AS (
    SELECT h.hero_id,h.total_xp FROM warehouse_hero_rankings h
    JOIN warehouse_state s ON h.generation_id=s.active_generation_id
    WHERE h.hero_id=@hero AND h.player_id=@player
), credits AS MATERIALIZED (
    SELECT a.id,a.hero_id::text AS hero_id,a.run_id,a.session_id,a.combat_id,a.amount,a.occurred_at,
        a.previous_level,a.new_level,a.new_level-a.previous_level AS gained
    FROM hero_xp_awards a
    WHERE a.hero_id=CAST(@hero AS uuid) AND a.player_id=CAST(@player AS uuid)
        AND a.combat_id IS NOT NULL AND EXISTS (
            SELECT FROM warehouse_active_facts f WHERE f.hero_id=@hero AND f.player_id=@player
                AND f.award_id=a.id AND f.action_type='progression.xp-awarded'
        )
), awards AS (
    SELECT run_id,session_id,sum(amount) AS run_xp,sum(gained) AS levels
    FROM credits GROUP BY run_id,session_id
), combat AS (
    SELECT (array_agg(amount ORDER BY occurred_at DESC,id DESC))[1] AS last_xp,
        max(amount) AS best_xp,avg(amount) AS average_xp,count(DISTINCT combat_id) AS rewarded,
        sum(gained) AS levels,max(gained) AS highest_gain,count(gained)<count(*) AS missing_levels,
        sum(amount)<(SELECT total_xp FROM hero) AS missing_credits
    FROM credits HAVING count(*)>0
), runs AS MATERIALIZED (
    SELECT r.started_at,r.message_id,r.run_ended_at,r.run_duration,r.personal_outcome,a.run_xp
    FROM warehouse_hero_runs r LEFT JOIN awards a ON r.dungeon_id=a.run_id AND r.game_session_id=a.session_id
    WHERE r.hero_id=@hero AND r.player_id=@player AND r.status='complete'
), completed AS (
    SELECT max(run_xp) AS best_xp,avg(run_xp) AS average_xp,
        sum(run_xp) FILTER (WHERE personal_outcome='defeat') AS on_losses,
        sum(run_xp) FILTER (WHERE personal_outcome='abandoned') AS on_abandonment,
        sum(run_xp) FILTER (WHERE run_duration>interval '0')*3600 /
            nullif(sum(extract(epoch FROM run_duration)) FILTER (WHERE run_xp IS NOT NULL),0) AS per_hour,
        bool_or(run_xp IS NULL) AS missing_credit
    FROM runs
), recent AS (
    SELECT run_xp,to_char(started_at AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI:SS "UTC"')||
            ' · #'||row_number() OVER (ORDER BY started_at,message_id) AS run_label,
        count(*) OVER ()>100 AS truncated
    FROM runs ORDER BY started_at DESC,message_id DESC LIMIT 100
), days AS (
    SELECT (occurred_at AT TIME ZONE 'UTC')::date AS day
    FROM warehouse_active_facts WHERE hero_id=@hero AND player_id=@player AND dungeon_id IS NOT NULL
    UNION
    SELECT (run_ended_at AT TIME ZONE 'UTC')::date FROM runs
    UNION
    SELECT (occurred_at AT TIME ZONE 'UTC')::date FROM credits
), streaks AS (
    SELECT count(*) AS n,max(day) AS last_day
    FROM (SELECT day,day-row_number() OVER (ORDER BY day)::int AS series FROM days) t
    GROUP BY series
), metrics(metric_key,label,value,partial) AS (
    SELECT v.metric_key,NULL::text,v.value,false
    FROM warehouse_hero_progress p
    CROSS JOIN LATERAL (VALUES
        ('xp_into_level',xp_into_level::text),('xp_for_next_level',xp_for_next_level::text),
        ('xp_remaining',xp_remaining::text),('level_progress',level_progress::text)
    ) v(metric_key,value) WHERE hero_id=@hero
    UNION ALL
    SELECT v.metric_key,NULL,v.value,missing_credits OR (
        v.metric_key IN ('levels_gained','max_levels_per_award','max_levels_per_run') AND missing_levels)
    FROM combat CROSS JOIN LATERAL (VALUES
        ('last_combat_xp',last_xp::text),('best_combat_xp',best_xp::text),('avg_combat_xp',average_xp::text),('rewarded_combats',rewarded::text),
        ('best_day_xp',(SELECT max(daily_total)::text FROM (
            SELECT sum(amount) AS daily_total FROM credits GROUP BY (occurred_at AT TIME ZONE 'UTC')::date
        ) by_day)),
        ('levels_gained',levels::text),('max_levels_per_award',highest_gain::text),('max_levels_per_run',(SELECT max(levels)::text FROM awards))
    ) v(metric_key,value)
    UNION ALL
    SELECT 'run_xp',run_label,run_xp::text,truncated OR bool_or(run_xp IS NULL) OVER () FROM recent
    UNION ALL
    SELECT v.metric_key,NULL,v.value,missing_credit FROM completed
    CROSS JOIN LATERAL (VALUES
        ('best_run_xp',best_xp::text),('avg_run_xp',average_xp::text),('xp_on_losses',on_losses::text),
        ('xp_on_abandonment',on_abandonment::text),('xp_per_hour',per_hour::text)
    ) v(metric_key,value)
    UNION ALL
    SELECT 'level_reached_at','Level '||target,
        to_char(min(occurred_at) AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),false
    FROM credits CROSS JOIN LATERAL generate_series(previous_level+1,new_level) target
    GROUP BY target
    UNION ALL
    SELECT 'hero_created_at',NULL,to_char(hero_created_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),false
    FROM warehouse_ranking_hero_progression WHERE hero_id=@hero
    UNION ALL
    SELECT 'time_to_first_win',NULL,extract(epoch FROM time_to_first_win)::text,disputed_runs>0
    FROM warehouse_run_starts WHERE hero_id=@hero
    UNION ALL
    SELECT v.metric_key,NULL,v.value,false
    FROM (
        SELECT sum(n) AS active_days,max(n) AS best_streak,
            coalesce(max(n) FILTER (WHERE last_day>=(now() AT TIME ZONE 'UTC')::date-1),0) AS current_streak
        FROM streaks HAVING count(*)>0
    ) activity
    CROSS JOIN LATERAL (VALUES
        ('active_days',active_days::text),('active_day_streak',current_streak::text),('best_active_day_streak',best_streak::text)
    ) v(metric_key,value)
)
SELECT metric_key,label,value,partial,false AS not_occurred
FROM metrics WHERE value IS NOT NULL AND EXISTS (SELECT FROM hero)
UNION ALL
SELECT absent.metric_key,NULL,NULL,false,true
FROM warehouse_run_starts s JOIN warehouse_run_statistics r USING(hero_id)
CROSS JOIN LATERAL (VALUES ('xp_on_losses',r.runs_lost),('xp_on_abandonment',r.runs_abandoned),('time_to_first_win',r.dungeons_completed)) absent(metric_key,outcomes)
WHERE s.hero_id=@hero AND s.disputed_runs+s.runs_awaiting_result=0 AND absent.outcomes=0
    AND EXISTS (SELECT FROM hero)
ORDER BY metric_key,label DESC;
