-- Only a matched D01/D02 pair contributes a result. D13 has a separate proof.
WITH runs AS MATERIALIZED (
    SELECT r.*,f.evidence->>'dungeonLevel' AS difficulty,f.evidence->>'generatorVersion' AS generator
    FROM warehouse_hero_runs r
    JOIN warehouse_state s ON s.active_generation_id IS NOT NULL
    JOIN warehouse_action_facts f ON f.generation_id=s.history_generation_id
        AND f.message_id=r.message_id AND f.hero_id=r.hero_id
    WHERE r.hero_id=@hero AND r.player_id=@player
), recent AS (
    SELECT r.*,
        to_char(started_at AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI:SS "UTC"')||
            ' · #'||row_number() OVER (ORDER BY started_at,message_id) AS run_label,
        count(*) OVER ()>100 AS truncated
    FROM runs r WHERE status='complete'
    ORDER BY started_at DESC,message_id DESC LIMIT 100
), results AS (
    SELECT g.*,a.dungeons_started,a.runs_awaiting_result,a.first_run_at,
        (a.disputed_runs>0) AS disputed,(a.disputed_runs+a.runs_awaiting_result>0) AS gaps
    FROM warehouse_run_starts a LEFT JOIN warehouse_run_statistics g USING(hero_id)
    WHERE a.hero_id=@hero AND EXISTS (SELECT FROM runs)
), metrics(metric_key,label,value,partial) AS (
    SELECT v.metric_key,NULL::text,v.value,v.partial FROM results
    CROSS JOIN LATERAL (VALUES
        ('dungeons_started',dungeons_started::text,disputed),
        ('games_completed',games_completed::text,disputed),
        ('dungeons_completed',dungeons_completed::text,disputed),
        ('runs_lost',runs_lost::text,disputed),
        ('runs_abandoned',runs_abandoned::text,disputed),
        ('deepest_floor',deepest_floor::text,disputed),
        ('last_run_at',to_char(last_run_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),disputed),
        ('loss_rate',loss_rate::text,disputed),
        ('abandonment_rate',abandonment_rate::text,disputed),
        ('decided_win_rate',decided_win_rate::text,disputed),
        ('runs_awaiting_result',runs_awaiting_result::text,disputed),
        ('first_run_at',to_char(first_run_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),disputed),
        ('last_win_at',to_char(last_win_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),disputed),
        ('first_win_at',to_char(first_win_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),disputed),
        ('attempts_to_first_win',attempts_to_first_win::text,gaps),
        ('current_win_streak',current_win_streak::text,gaps),
        ('best_win_streak',best_win_streak::text,gaps),
        ('recovery_wins',recovery_wins::text,gaps),
        ('last_ten_win_rate',last_ten_win_rate::text,gaps),
        ('wins_per_day_best',wins_per_day_best::text,disputed),
        ('total_run_time',extract(epoch FROM total_run_time)::text,disputed),
        ('median_win_time',extract(epoch FROM median_win_time)::text,disputed),
        ('longest_run',extract(epoch FROM longest_run)::text,disputed)
    ) v(metric_key,value,partial)
    UNION ALL
    SELECT v.metric_key,run_label||v.suffix,v.value,
        truncated OR bool_or(v.value IS NULL) OVER (PARTITION BY v.metric_key)
    FROM recent r LEFT JOIN warehouse_activity_runs a ON a.run_id=r.dungeon_id::text AND a.hero_id=r.hero_id
    CROSS JOIN LATERAL (VALUES
        ('final_floor','',final_floor::text),
        ('run_ended_at','',to_char(run_ended_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"')),
        ('run_duration','',extract(epoch FROM run_duration)::text),
        ('active_run_time',' · v'||a.policy_version,extract(epoch FROM a.active_run_time)::text)
    ) v(metric_key,suffix,value)
    UNION ALL
    SELECT 'avg_final_floor',coalesce(@labels->'outcomes'->>personal_outcome,@labels->'outcomes'->>'default'),
        avg(final_floor)::text,count(final_floor)<count(*)
    FROM runs WHERE status='complete' GROUP BY GROUPING SETS ((),(personal_outcome))
    UNION ALL
    SELECT 'fastest_win',format(@labels->'winGroups'->>grouping(difficulty)::text,difficulty,party_size,generator),
        extract(epoch FROM min(run_duration))::text,false
    FROM runs WHERE personal_outcome='victory'
    GROUP BY GROUPING SETS ((),(difficulty,party_size,generator))
    HAVING grouping(difficulty)=1 OR (difficulty ~ '^[0-9]+$' AND party_size>0 AND generator ~ '^[0-9]+$')
)
SELECT metric_key,label,value,partial,false AS not_occurred FROM metrics WHERE value IS NOT NULL
UNION ALL
SELECT metric_key,NULL,NULL,false,true
FROM results CROSS JOIN (VALUES ('last_win_at'),('first_win_at'),('attempts_to_first_win'),('median_win_time'),('fastest_win')) absent(metric_key)
WHERE NOT gaps AND dungeons_completed=0
ORDER BY metric_key,label DESC;
