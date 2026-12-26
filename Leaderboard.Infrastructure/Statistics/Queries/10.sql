WITH gaps AS (
    -- Confirm both the published D04/C05 pairs and the fights expected by D14.
    SELECT EXISTS (SELECT FROM warehouse_score_coverage WHERE hero_id=@hero AND confirmed IS NOT TRUE) AS combat_gap,
        count(*) FILTER(WHERE p.effects_ok IS NOT TRUE)>0 AS effects_gap,
        count(*) FILTER(WHERE p.skills_ok IS NOT TRUE)>0 AS skills_gap,
        count(*) FILTER(WHERE p.turns_ok IS NOT TRUE)>0 AS turns_gap
    FROM combat_acceptances a LEFT JOIN warehouse_fight_proof p
        ON p.run_id=a.run_id::text AND p.combat_id=a.combat_id::text AND p.hero_id=@hero
    WHERE a.published AND a.hero_id=CAST(@hero AS uuid)
), readings(metric_key,label,value) AS (
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_offense t
    CROSS JOIN LATERAL (VALUES
        ('damage_dealt', t.damage_dealt::text),
        ('max_hit', t.max_hit::text),
        ('max_action_damage', t.max_action_damage::text),
        ('max_combat_damage', t.max_combat_damage::text),
        ('max_run_damage', t.max_run_damage::text),
        ('boss_damage', t.boss_damage::text),
        ('basic_attack_damage', t.basic_attack_damage::text),
        ('skill_damage', t.skill_damage::text),
        ('hit_attempts', t.hit_attempts::text),
        ('hits_landed', t.hits_landed::text),
        ('accuracy', t.accuracy::text),
        ('critical_hits', t.critical_hits::text),
        ('critical_damage', t.critical_damage::text),
        ('critical_rate', t.critical_rate::text),
        ('best_critical_streak', t.best_critical_streak::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_defense t
    CROSS JOIN LATERAL (VALUES
        ('damage_taken', t.damage_taken::text),
        ('dodges', t.dodges::text),
        ('dodge_rate', t.dodge_rate::text),
        ('best_dodge_streak', t.best_dodge_streak::text),
        ('defended_hits', t.defended_hits::text),
        ('damage_prevented', t.damage_prevented::text),
        ('max_survived_hit', t.max_survived_hit::text),
        ('min_hp_win_ratio', t.min_hp_win_ratio::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_damage_ratios t
    CROSS JOIN LATERAL (VALUES
        ('damage_per_turn', t.damage_per_turn::text),
        ('damage_per_combat', t.damage_per_combat::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'damage_per_mana', NULL::text, t.damage_per_mana::text
    FROM warehouse_skill_statistics t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT metric_key,label,value,(combat_gap OR effects_gap OR (metric_key='damage_per_turn' AND turns_gap) OR (metric_key='damage_per_mana' AND skills_gap)) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT metric_key,label,value,partial FROM assessed
WHERE value IS NOT NULL
ORDER BY 1,2
