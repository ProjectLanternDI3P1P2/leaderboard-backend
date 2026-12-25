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
), readings(number,label,value) AS (
    SELECT v.number, NULL::text, v.value
    FROM warehouse_ranking_combat_statistics t
    CROSS JOIN LATERAL (VALUES
        (125, t.combats_fought::text),
        (126, t.combats_won::text),
        (127, t.combats_lost::text),
        (128, t.combat_win_rate::text),
        (129, t.knockouts::text),
        (131, t.knockout_rate::text),
        (133, t.max_combats_in_run::text),
        (134, t.best_combat_streak::text),
        (135, t.combat_team_only_wins::text),
        (136, extract(epoch FROM t.combat_time)::text),
        (137, extract(epoch FROM t.avg_combat_time)::text),
        (138, t.combat_turns::text),
        (139, t.avg_turns_to_win::text),
        (140, t.fewest_turns_win::text),
        (143, t.one_hp_wins::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, 'Floor ' || t.floor, v.value
    FROM warehouse_ranking_combat_floors t
    CROSS JOIN LATERAL (VALUES
        (130, t.knockout_floor::text),
        (132, t.combat_wins_by_floor::text)
    ) v(number,value)
    WHERE t.hero_id=@hero AND t.floor IS NOT NULL
    UNION ALL
    SELECT 141, NULL::text, t.flawless_combat_wins::text
    FROM warehouse_defense t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_action_statistics t
    CROSS JOIN LATERAL (VALUES
        (142, t.low_hp_wins::text),
        (144, t.no_item_combat_wins::text),
        (145, t.no_skill_combat_wins::text),
        (146, t.no_timeout_wins::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT number,label,value,(combat_gap OR CASE number
        WHEN 141 THEN effects_gap
        WHEN 142 THEN health_gap
        WHEN 143 THEN end_hp_gap
        WHEN 144 THEN items_gap
        WHEN 145 THEN skills_gap
        WHEN 146 THEN turns_gap
        ELSE false END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT number,label,value,partial,false AS not_occurred FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (number BETWEEN 141 AND 146))
UNION ALL
SELECT number,NULL,NULL,false,true
FROM warehouse_ranking_combat_statistics CROSS JOIN gaps CROSS JOIN (VALUES (139),(140)) absent(number)
WHERE hero_id=@hero AND complete AND NOT combat_gap AND combats_won=0
    AND NOT EXISTS (SELECT FROM warehouse_hero_runs WHERE hero_id=@hero AND status<>'complete')
ORDER BY 1,2
