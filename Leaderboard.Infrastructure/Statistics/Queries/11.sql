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
), readings(number,label,value) AS (
    SELECT v.number, NULL::text, v.value
    FROM warehouse_resource_statistics t
    CROSS JOIN LATERAL (VALUES
        (213, t.healing_done::text),
        (215, t.self_healing::text),
        (216, t.healing_received::text),
        (221, t.mana_restored::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_offense t
    CROSS JOIN LATERAL (VALUES
        (214, t.ally_healing::text),
        (217, t.max_heal::text),
        (218, t.max_ally_healing_combat::text),
        (219, t.allies_healed::text),
        (220, t.emergency_heals::text),
        (223, t.support_wins::text),
        (224, t.overhealing::text),
        (225, t.buffs_applied::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 222, NULL::text, t.healing_per_mana::text
    FROM warehouse_skill_statistics t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT number,label,value,(combat_gap OR effects_gap OR (number=222 AND skills_gap)
        OR (number IN (213,215,216,221) AND exploration_gap)) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT number,label,value,partial FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (number IN (213,215,216,221)))
ORDER BY 1,2
