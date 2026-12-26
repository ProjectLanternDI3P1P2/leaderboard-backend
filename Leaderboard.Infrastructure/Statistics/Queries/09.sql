WITH gaps AS (
    -- Confirm both the published D04/C05 pairs and the fights expected by D14.
    SELECT EXISTS (SELECT FROM warehouse_score_coverage WHERE hero_id=@hero AND confirmed IS NOT TRUE) AS combat_gap,
        count(*) FILTER(WHERE p.actions_ok IS NOT TRUE)>0 AS actions_gap,
        count(*) FILTER(WHERE p.turns_ok IS NOT TRUE)>0 AS turns_gap,
        count(*) FILTER(WHERE p.skills_ok IS NOT TRUE)>0 AS skills_gap
    FROM combat_acceptances a LEFT JOIN warehouse_fight_proof p
        ON p.run_id=a.run_id::text AND p.combat_id=a.combat_id::text AND p.hero_id=@hero
    WHERE a.published AND a.hero_id=CAST(@hero AS uuid)
), readings(metric_key,label,value) AS (
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_action_statistics t
    CROSS JOIN LATERAL (VALUES
        ('actions_performed', t.actions_performed::text),
        ('hero_turns', t.hero_turns::text),
        ('basic_attacks', t.basic_attacks::text),
        ('defend_actions', t.defend_actions::text),
        ('passes', t.passes::text),
        ('timed_out_turns', t.timed_out_turns::text),
        ('timeout_rate', t.timeout_rate::text),
        ('mana_spent', t.mana_spent::text),
        ('max_mana_per_combat', t.max_mana_per_combat::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_skill_statistics t
    CROSS JOIN LATERAL (VALUES
        ('skills_used', t.skills_used::text),
        ('distinct_skills_used', t.distinct_skills_used::text),
        ('skill_targets_applied', t.skill_targets_applied::text),
        ('skill_targets_dodged', t.skill_targets_dodged::text),
        ('max_skill_targets', t.max_skill_targets::text),
        ('offensive_skills', t.offensive_skills::text),
        ('support_skills', t.support_skills::text),
        ('aoe_casts', t.aoe_casts::text),
        ('max_distinct_skills_run', t.max_distinct_skills_run::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'skill_uses_by_id', coalesce(replace(k.code, '_', ' '),
            'Skill ' || dense_rank() OVER (ORDER BY t.skill_id)), t.skill_uses_by_id::text
    FROM warehouse_skill_breakdown t
    LEFT JOIN (
        SELECT b->>'skill_id' AS skill_id, max(nullif(b->>'skill_code','')) AS code
        FROM warehouse_details WHERE event='C02' AND hero_id=@hero GROUP BY 1
    ) k USING (skill_id)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'turn_response_time', NULL::text, extract(epoch FROM t.turn_response_time)::text
    FROM warehouse_turn_response t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT metric_key,label,value,(combat_gap OR CASE
        WHEN metric_key IN ('hero_turns','timed_out_turns','timeout_rate','turn_response_time') THEN turns_gap
        WHEN metric_key IN ('skills_used','skill_uses_by_id','distinct_skills_used') OR metric_key IN ('skill_targets_applied','skill_targets_dodged','max_skill_targets','offensive_skills','support_skills','aoe_casts','max_distinct_skills_run') THEN skills_gap
        ELSE actions_gap END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT metric_key,label,value,partial FROM assessed
WHERE value IS NOT NULL
ORDER BY 1,2
