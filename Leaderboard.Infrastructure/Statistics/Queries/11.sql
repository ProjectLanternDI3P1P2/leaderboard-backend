WITH gaps AS (
    -- Confirm both the published D04/C05 pairs and the fights expected by D14.
    SELECT EXISTS (SELECT FROM warehouse_score_coverage WHERE hero_id=@hero AND confirmed IS NOT TRUE) AS combat_gap,
        count(*) FILTER(WHERE p.effects_ok IS NOT TRUE)>0 AS effects_gap,
        count(*) FILTER(WHERE p.skills_ok IS NOT TRUE)>0 AS skills_gap,
        EXISTS (
            SELECT FROM warehouse_hero_runs r LEFT JOIN warehouse_detail_status s
                ON s.run_id=r.dungeon_id::text AND s.scope_id=s.run_id
            WHERE r.hero_id=@hero AND r.status='complete' AND s.streams->>'D11' IS DISTINCT FROM 'true'
        ) AS exploration_gap
    FROM combat_acceptances a LEFT JOIN warehouse_fight_proof p
        ON p.run_id=a.run_id::text AND p.combat_id=a.combat_id::text AND p.hero_id=@hero
    WHERE a.published AND a.hero_id=CAST(@hero AS uuid)
), readings(metric_key,label,value) AS (
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_resource_statistics t
    CROSS JOIN LATERAL (VALUES
        ('healing_done', t.healing_done::text),
        ('self_healing', t.self_healing::text),
        ('healing_received', t.healing_received::text),
        ('mana_restored', t.mana_restored::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_offense t
    CROSS JOIN LATERAL (VALUES
        ('ally_healing', t.ally_healing::text),
        ('max_heal', t.max_heal::text),
        ('max_ally_healing_combat', t.max_ally_healing_combat::text),
        ('allies_healed', t.allies_healed::text),
        ('emergency_heals', t.emergency_heals::text),
        ('support_wins', t.support_wins::text),
        ('overhealing', t.overhealing::text),
        ('buffs_applied', t.buffs_applied::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'healing_per_mana', NULL::text, t.healing_per_mana::text
    FROM warehouse_skill_statistics t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT metric_key,label,value,(combat_gap OR effects_gap OR (metric_key='healing_per_mana' AND skills_gap)
        OR (metric_key IN ('healing_done','self_healing','healing_received','mana_restored') AND exploration_gap)) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT metric_key,label,value,partial FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (metric_key IN ('healing_done','self_healing','healing_received','mana_restored')))
ORDER BY 1,2
