WITH gaps AS (
    -- Confirm both the published D04/C05 pairs and the fights expected by D14.
    SELECT EXISTS (SELECT FROM warehouse_score_coverage WHERE hero_id=@hero AND confirmed IS NOT TRUE) AS combat_gap,
        count(*) FILTER(WHERE p.effects_ok IS NOT TRUE)>0 AS effects_gap,
        count(*) FILTER(WHERE p.items_ok IS NOT TRUE)>0 AS items_gap,
        count(*) FILTER(WHERE p.skills_ok IS NOT TRUE)>0 AS skills_gap,
        count(*) FILTER(WHERE p.turns_ok IS NOT TRUE)>0 AS turns_gap,
        count(*) FILTER(WHERE p.combat_id IS NULL OR (p.won AND (p.hp_end IS NULL OR p.hp_max IS NULL)))>0 AS health_gap,
        EXISTS (SELECT FROM warehouse_ranking_fighters WHERE hero_id=@hero AND credited AND hp_end IS NULL) AS end_hp_gap
    FROM combat_acceptances a LEFT JOIN warehouse_fight_proof p
        ON p.run_id=a.run_id::text AND p.combat_id=a.combat_id::text AND p.hero_id=@hero
    WHERE a.published AND a.hero_id=CAST(@hero AS uuid)
), readings(metric_key,label,value) AS (
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_ranking_combat_statistics t
    CROSS JOIN LATERAL (VALUES
        ('combats_fought', t.combats_fought::text),
        ('combats_won', t.combats_won::text),
        ('combats_lost', t.combats_lost::text),
        ('combat_win_rate', t.combat_win_rate::text),
        ('knockouts', t.knockouts::text),
        ('knockout_rate', t.knockout_rate::text),
        ('max_combats_in_run', t.max_combats_in_run::text),
        ('best_combat_streak', t.best_combat_streak::text),
        ('combat_team_only_wins', t.combat_team_only_wins::text),
        ('combat_time', extract(epoch FROM t.combat_time)::text),
        ('avg_combat_time', extract(epoch FROM t.avg_combat_time)::text),
        ('combat_turns', t.combat_turns::text),
        ('avg_turns_to_win', t.avg_turns_to_win::text),
        ('fewest_turns_win', t.fewest_turns_win::text),
        ('one_hp_wins', t.one_hp_wins::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, 'Floor ' || t.floor, v.value
    FROM warehouse_ranking_combat_floors t
    CROSS JOIN LATERAL (VALUES
        ('knockout_floor', t.knockout_floor::text),
        ('combat_wins_by_floor', t.combat_wins_by_floor::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero AND t.floor IS NOT NULL
    UNION ALL
    SELECT 'flawless_combat_wins', NULL::text, t.flawless_combat_wins::text
    FROM warehouse_defense t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_action_statistics t
    CROSS JOIN LATERAL (VALUES
        ('low_hp_wins', t.low_hp_wins::text),
        ('no_item_combat_wins', t.no_item_combat_wins::text),
        ('no_skill_combat_wins', t.no_skill_combat_wins::text),
        ('no_timeout_wins', t.no_timeout_wins::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT metric_key,label,value,(combat_gap OR CASE metric_key
        WHEN 'flawless_combat_wins' THEN effects_gap
        WHEN 'low_hp_wins' THEN health_gap
        WHEN 'one_hp_wins' THEN end_hp_gap
        WHEN 'no_item_combat_wins' THEN items_gap
        WHEN 'no_skill_combat_wins' THEN skills_gap
        WHEN 'no_timeout_wins' THEN turns_gap
        ELSE false END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT metric_key,label,value,partial,false AS not_occurred FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (metric_key IN ('flawless_combat_wins','low_hp_wins','one_hp_wins','no_item_combat_wins','no_skill_combat_wins','no_timeout_wins')))
UNION ALL
SELECT metric_key,NULL,NULL,false,true
FROM warehouse_ranking_combat_statistics CROSS JOIN gaps CROSS JOIN (VALUES ('avg_turns_to_win'),('fewest_turns_win')) absent(metric_key)
WHERE hero_id=@hero AND complete AND NOT combat_gap AND combats_won=0
    AND NOT EXISTS (SELECT FROM warehouse_hero_runs WHERE hero_id=@hero AND status<>'complete')
ORDER BY 1,2
