WITH gaps AS (
    -- Confirm both the published D04/C05 pairs and the fights expected by D14.
    SELECT EXISTS (SELECT FROM warehouse_score_coverage WHERE hero_id=@hero AND confirmed IS NOT TRUE) AS combat_gap,
        count(*) FILTER(WHERE p.actions_ok IS NOT TRUE)>0 AS actions_gap,
        count(*) FILTER(WHERE p.turns_ok IS NOT TRUE)>0 AS turns_gap,
        count(*) FILTER(WHERE p.skills_ok IS NOT TRUE)>0 AS skills_gap
    FROM combat_acceptances a LEFT JOIN warehouse_fight_proof p
        ON p.run_id=a.run_id::text AND p.combat_id=a.combat_id::text AND p.hero_id=@hero
    WHERE a.published AND a.hero_id=CAST(@hero AS uuid)
), readings(number,label,value) AS (
    SELECT v.number, NULL::text, v.value
    FROM warehouse_action_statistics t
    CROSS JOIN LATERAL (VALUES
        (167, t.actions_performed::text),
        (168, t.hero_turns::text),
        (169, t.basic_attacks::text),
        (170, t.defend_actions::text),
        (171, t.passes::text),
        (172, t.timed_out_turns::text),
        (173, t.timeout_rate::text),
        (177, t.mana_spent::text),
        (178, t.max_mana_per_combat::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_skill_statistics t
    CROSS JOIN LATERAL (VALUES
        (174, t.skills_used::text),
        (176, t.distinct_skills_used::text),
        (179, t.skill_targets_applied::text),
        (180, t.skill_targets_dodged::text),
        (181, t.max_skill_targets::text),
        (182, t.offensive_skills::text),
        (183, t.support_skills::text),
        (184, t.aoe_casts::text),
        (185, t.max_distinct_skills_run::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 175, coalesce(replace(k.code, '_', ' '),
            (CASE WHEN @locale='fr' THEN 'Compétence ' ELSE 'Skill ' END) || dense_rank() OVER (ORDER BY t.skill_id)), t.skill_uses_by_id::text
    FROM warehouse_skill_breakdown t
    LEFT JOIN (
        SELECT b->>'skill_id' AS skill_id, max(nullif(b->>'skill_code','')) AS code
        FROM warehouse_details WHERE event='C02' AND hero_id=@hero GROUP BY 1
    ) k USING (skill_id)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 186, NULL::text, extract(epoch FROM t.turn_response_time)::text
    FROM warehouse_turn_response t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT number,label,value,(combat_gap OR CASE
        WHEN number IN (168,172,173,186) THEN turns_gap
        WHEN number BETWEEN 174 AND 176 OR number BETWEEN 179 AND 185 THEN skills_gap
        ELSE actions_gap END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT number,label,value,partial FROM assessed
WHERE value IS NOT NULL
ORDER BY 1,2
