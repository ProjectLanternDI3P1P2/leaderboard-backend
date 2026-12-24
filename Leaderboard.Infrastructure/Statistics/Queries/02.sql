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
), metrics(number,label,value,partial) AS (
    SELECT v.number,NULL::text,v.value,v.partial FROM results
    CROSS JOIN LATERAL (VALUES
        (27,dungeons_started::text,disputed),
        (28,games_completed::text,disputed),
        (29,dungeons_completed::text,disputed),
        (30,runs_lost::text,disputed),
        (31,runs_abandoned::text,disputed),
        (33,deepest_floor::text,disputed),
        (35,to_char(last_run_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),disputed),
        (36,loss_rate::text,disputed),
        (37,abandonment_rate::text,disputed),
        (38,decided_win_rate::text,disputed),
        (39,runs_awaiting_result::text,disputed),
        (40,to_char(first_run_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),disputed),
        (41,to_char(last_win_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),disputed),
        (42,to_char(first_win_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),disputed),
        (43,attempts_to_first_win::text,gaps),
        (44,current_win_streak::text,gaps),
        (45,best_win_streak::text,gaps),
        (46,recovery_wins::text,gaps),
        (47,last_ten_win_rate::text,gaps),
        (48,wins_per_day_best::text,disputed),
        (51,extract(epoch FROM total_run_time)::text,disputed),
        (52,extract(epoch FROM median_win_time)::text,disputed),
        (54,extract(epoch FROM longest_run)::text,disputed)
    ) v(number,value,partial)
    UNION ALL
    SELECT v.number,run_label||v.suffix,v.value,
        truncated OR bool_or(v.value IS NULL) OVER (PARTITION BY v.number)
    FROM recent r LEFT JOIN warehouse_activity_runs a ON a.run_id=r.dungeon_id::text AND a.hero_id=r.hero_id
    CROSS JOIN LATERAL (VALUES
        (32,'',final_floor::text),
        (34,'',to_char(run_ended_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"')),
        (50,'',extract(epoch FROM run_duration)::text),
        (55,' · v'||a.policy_version,extract(epoch FROM a.active_run_time)::text)
    ) v(number,suffix,value)
    UNION ALL
    SELECT 49,CASE personal_outcome
        WHEN 'victory' THEN CASE WHEN @locale='fr' THEN 'Victoire' ELSE 'Victory' END
        WHEN 'defeat' THEN CASE WHEN @locale='fr' THEN 'Défaite' ELSE 'Defeat' END
        WHEN 'abandoned' THEN CASE WHEN @locale='fr' THEN 'Abandon' ELSE 'Abandoned' END
        ELSE CASE WHEN @locale='fr' THEN 'Toutes les issues' ELSE 'All outcomes' END
    END,avg(final_floor)::text,count(final_floor)<count(*)
    FROM runs WHERE status='complete' GROUP BY GROUPING SETS ((),(personal_outcome))
    UNION ALL
    SELECT 53,CASE WHEN grouping(difficulty)=1 THEN
        CASE WHEN @locale='fr' THEN 'Toutes les victoires' ELSE 'All wins' END
        ELSE CASE WHEN @locale='fr' THEN 'Difficulté ' ELSE 'Difficulty ' END||difficulty||
             CASE WHEN @locale='fr' THEN ' · Groupe de ' ELSE ' · Party of ' END||party_size||
             CASE WHEN @locale='fr' THEN ' · Générateur v' ELSE ' · Generator v' END||generator END,
        extract(epoch FROM min(run_duration))::text,false
    FROM runs WHERE personal_outcome='victory'
    GROUP BY GROUPING SETS ((),(difficulty,party_size,generator))
    HAVING grouping(difficulty)=1 OR (difficulty ~ '^[0-9]+$' AND party_size>0 AND generator ~ '^[0-9]+$')
)
SELECT number,label,value,partial FROM metrics WHERE value IS NOT NULL
ORDER BY number,label DESC;
