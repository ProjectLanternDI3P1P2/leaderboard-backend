WITH gaps AS (
    -- Confirm both the published D04/C05 pairs and the fights expected by D14.
    SELECT EXISTS (SELECT FROM warehouse_score_coverage WHERE hero_id=@hero AND confirmed IS NOT TRUE) AS combat_gap,
        count(*) FILTER(WHERE p.effects_ok IS NOT TRUE)>0 AS effects_gap,
        count(*) FILTER(WHERE p.skills_ok IS NOT TRUE)>0 AS skills_gap,
        count(*) FILTER(WHERE p.turns_ok IS NOT TRUE)>0 AS turns_gap
    FROM combat_acceptances a LEFT JOIN warehouse_fight_proof p
        ON p.run_id=a.run_id::text AND p.combat_id=a.combat_id::text AND p.hero_id=@hero
    WHERE a.published AND a.hero_id=CAST(@hero AS uuid)
), readings(number,label,value) AS (
    SELECT v.number, NULL::text, v.value
    FROM warehouse_offense t
    CROSS JOIN LATERAL (VALUES
        (187, t.damage_dealt::text),
        (189, t.max_hit::text),
        (190, t.max_action_damage::text),
        (191, t.max_combat_damage::text),
        (192, t.max_run_damage::text),
        (195, t.boss_damage::text),
        (196, t.basic_attack_damage::text),
        (197, t.skill_damage::text),
        (199, t.hit_attempts::text),
        (200, t.hits_landed::text),
        (201, t.accuracy::text),
        (202, t.critical_hits::text),
        (203, t.critical_damage::text),
        (204, t.critical_rate::text),
        (205, t.best_critical_streak::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_defense t
    CROSS JOIN LATERAL (VALUES
        (188, t.damage_taken::text),
        (206, t.dodges::text),
        (207, t.dodge_rate::text),
        (208, t.best_dodge_streak::text),
        (209, t.defended_hits::text),
        (210, t.damage_prevented::text),
        (211, t.max_survived_hit::text),
        (212, t.min_hp_win_ratio::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_damage_ratios t
    CROSS JOIN LATERAL (VALUES
        (193, t.damage_per_turn::text),
        (194, t.damage_per_combat::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 198, NULL::text, t.damage_per_mana::text
    FROM warehouse_skill_statistics t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT number,label,value,(combat_gap OR effects_gap OR (number=193 AND turns_gap) OR (number=198 AND skills_gap)) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT number,label,value,partial FROM assessed
WHERE value IS NOT NULL
ORDER BY 1,2
