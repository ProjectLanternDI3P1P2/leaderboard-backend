-- The starting roster fixes the party size even if members later leave.
-- Do not expose teammate identities, even in a label.
WITH runs AS MATERIALIZED (
    SELECT r.*,CASE WHEN r.party_size>1 AND r.win THEN EXISTS (
        SELECT FROM warehouse_action_facts f JOIN warehouse_state s ON f.generation_id=s.history_generation_id
        WHERE f.message_id::text=r.end_message_id AND f.action_type='dungeon.dungeon-run-ended'
            AND f.evidence->>'complete'='true' AND jsonb_array_length(f.evidence->'evidence')=r.party_size
            AND NOT EXISTS (SELECT FROM jsonb_array_elements(f.evidence->'evidence') e
                WHERE coalesce(e->>'finalState','unknown') NOT IN ('standing','ko','left'))
    ) END AS states_known
    FROM warehouse_ranking_run_context r
    WHERE r.hero_id=@hero AND r.player_id=@player
), totals AS (
    SELECT count(*) FILTER (WHERE party_size=1) AS solo,count(*) FILTER (WHERE party_size>1) AS parties,
        bool_or(status='incomplete') AS disputed,bool_or(status<>'complete') AS gaps,
        count(*) FILTER (WHERE last_survivor AND states_known) AS survivor_wins,
        count(*) FILTER (WHERE win AND party_size>1 AND classes=3 AND classes_known) AS mixed_wins,
        count(*) FILTER (WHERE win AND party_size>1 AND classes=1 AND classes_known) AS same_wins,
        count(*) FILTER (WHERE win AND party_size>1 AND classes_known IS NOT TRUE) AS missing_classes,
        count(*) FILTER (WHERE states_known=false) AS missing_states,
        bool_and(party_size IS NOT NULL AND party_size>0) AS party_sizes_known
    FROM runs HAVING count(*)>0
), recent AS (
    SELECT to_char(started_at AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI:SS "UTC"')||
            ' · #'||row_number() OVER (ORDER BY started_at,message_id) AS run_label,
        party_size,count(*) OVER ()>100 AS truncated
    FROM runs ORDER BY started_at DESC,message_id DESC LIMIT 100
), credits AS (
    SELECT a.run_id,a.session_id,sum(a.amount) AS amount
    FROM hero_xp_awards a
    WHERE a.hero_id=CAST(@hero AS uuid) AND a.player_id=CAST(@player AS uuid)
        AND a.combat_id IS NOT NULL AND EXISTS (
            SELECT FROM warehouse_active_facts f WHERE f.hero_id=@hero AND f.player_id=@player
                AND f.award_id=a.id AND f.action_type='progression.xp-awarded'
        )
    GROUP BY a.run_id,a.session_id
), metrics(metric_key,label,value,partial) AS (
    SELECT v.metric_key,NULL::text,v.value,v.partial
    FROM totals t LEFT JOIN warehouse_run_statistics g ON g.hero_id=@hero
    LEFT JOIN warehouse_teammate_statistics p ON p.hero_id=@hero
    LEFT JOIN warehouse_host_statistics h ON h.hero_id=@hero
    CROSS JOIN LATERAL (VALUES
        ('runs_solo',solo::text,disputed),
        ('runs_in_party',parties::text,disputed),
        ('solo_completed',solo_completed::text,disputed),
        ('party_completed',party_completed::text,disputed),
        ('solo_wins',solo_wins::text,disputed),
        ('party_wins',party_wins::text,disputed),
        ('solo_win_rate',solo_win_rate::text,disputed),
        ('party_win_rate',party_win_rate::text,disputed),
        ('distinct_teammates',distinct_teammates::text,disputed),
        ('winning_teammates',winning_teammates::text,disputed),
        ('wins_with_same_teammate',wins_with_same_teammate::text,disputed),
        ('full_party_wins',full_party_wins::text,disputed),
        ('last_survivor_wins',CASE WHEN missing_states=0 AND games_completed>0 THEN survivor_wins::text END,disputed),
        ('team_won_without_hero',team_won_without_hero::text,disputed),
        ('mixed_class_wins',CASE WHEN games_completed>0 AND (missing_classes=0 OR missing_classes<party_wins) THEN mixed_wins::text END,
            disputed OR missing_classes>0),
        ('same_class_wins',CASE WHEN games_completed>0 AND (missing_classes=0 OR missing_classes<party_wins) THEN same_wins::text END,
            disputed OR missing_classes>0),
        ('best_solo_streak',best_solo_streak::text,gaps),
        ('best_party_streak',best_party_streak::text,gaps),
        ('hosted_wins',hosted_wins::text,disputed)
    ) v(metric_key,value,partial)
    UNION ALL
    SELECT 'party_size',run_label,party_size::text,truncated FROM recent
    UNION ALL
    SELECT 'wins_by_party_size',format(
        coalesce(@labels->'partySizes'->>party_size::text,@labels->'partySizes'->>'default'),
        party_size),
        (count(*) FILTER(WHERE win))::text,false
    FROM runs WHERE status='complete' AND party_size>0 GROUP BY party_size
    UNION ALL
    SELECT CASE WHEN party_size=1 THEN 'solo_xp' ELSE 'party_xp' END,NULL,sum(amount)::text,
        bool_or(amount IS NULL OR status<>'complete')
    FROM runs r LEFT JOIN credits c ON c.run_id=r.dungeon_id AND c.session_id=r.game_session_id
    WHERE party_size>0 GROUP BY party_size=1
), readings AS (
    SELECT metric_key,label,value,partial,false AS not_occurred FROM metrics WHERE value IS NOT NULL
    UNION ALL
    SELECT metric_key,NULL,NULL,false,true
    FROM totals CROSS JOIN (VALUES
        ('solo_win_rate',true),('solo_xp',true),('best_solo_streak',true),
        ('party_win_rate',false),('party_xp',false),('distinct_teammates',false),('winning_teammates',false),('wins_with_same_teammate',false),('best_party_streak',false)
    ) absent(metric_key,solo_metric)
    WHERE party_sizes_known AND NOT disputed AND CASE WHEN solo_metric THEN solo=0 ELSE parties=0 END
)
SELECT metric_key,label,value,partial,not_occurred FROM readings WHERE EXISTS (
    SELECT FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id=s.active_generation_id
    WHERE h.hero_id=@hero AND h.player_id=@player
)
ORDER BY metric_key,label DESC;
