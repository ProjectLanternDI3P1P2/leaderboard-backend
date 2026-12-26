-- The combat contract contains monster type IDs but no display names.
-- Use a shared local index across the two breakdowns, never the underlying UUID.
WITH monsters AS MATERIALIZED (
    SELECT monster_type, format(@labels->'creatureKinds'->>coalesce(boss,false)::text,
        row_number() OVER (ORDER BY monster_type)) AS name
    FROM warehouse_ranking_bestiary WHERE hero_id=@hero
),
gaps AS (
    -- Confirm both the published D04/C05 pairs and the fights expected by D14.
    SELECT EXISTS (SELECT FROM warehouse_score_coverage WHERE hero_id=@hero AND confirmed IS NOT TRUE) AS combat_gap,
        count(*) FILTER(WHERE p.effects_ok IS NOT TRUE)>0 AS effects_gap,
        EXISTS (
            SELECT FROM warehouse_hero_runs r LEFT JOIN warehouse_detail_status s
                ON s.run_id=r.dungeon_id::text AND s.scope_id=s.run_id
            WHERE r.hero_id=@hero AND r.status='complete' AND s.streams->>'D09' IS DISTINCT FROM 'true'
        ) AS encounter_gap,
        EXISTS (
            SELECT FROM warehouse_ranking_fighters f WHERE f.hero_id=@hero
                AND (f.monsters IS NULL OR jsonb_array_length(f.monsters)=0)
        ) AS monsters_gap
    FROM combat_acceptances a LEFT JOIN warehouse_fight_proof p
        ON p.run_id=a.run_id::text AND p.combat_id=a.combat_id::text AND p.hero_id=@hero
    WHERE a.published AND a.hero_id=CAST(@hero AS uuid)
), readings(metric_key,label,value) AS (
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_ranking_combat_statistics t
    CROSS JOIN LATERAL (VALUES
        ('bosses_killed', t.bosses_killed::text),
        ('secondary_bosses_killed', t.secondary_bosses_killed::text),
        ('monsters_defeated', t.monsters_defeated::text),
        ('normal_monsters_defeated', t.normal_monsters_defeated::text),
        ('largest_pack_defeated', t.largest_pack_defeated::text),
        ('boss_fights', t.boss_fights::text),
        ('boss_win_rate', t.boss_win_rate::text),
        ('max_bosses_per_run', t.max_bosses_per_run::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_ranking_monster_statistics t
    CROSS JOIN LATERAL (VALUES
        ('monster_types_defeated', t.monster_types_defeated::text),
        ('highest_monster_level', t.highest_monster_level::text),
        ('distinct_bosses', t.distinct_bosses::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'monster_kills_by_type', m.name, t.monster_kills_by_type::text
    FROM warehouse_ranking_bestiary t
    JOIN monsters m USING (monster_type)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'fastest_boss', m.name || ' · Difficulty '
            || t.run_difficulty || ' · Party ' || t.party_size, extract(epoch FROM t.fastest_boss)::text
    FROM warehouse_ranking_fastest_boss t
    JOIN monsters m USING (monster_type)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_encounter_statistics t
    CROSS JOIN LATERAL (VALUES
        ('final_boss_wins', t.final_boss_wins::text),
        ('floor_guardians_defeated', t.floor_guardians_defeated::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_offense t
    CROSS JOIN LATERAL (VALUES
        ('killing_blows', t.killing_blows::text),
        ('boss_killing_blows', t.boss_killing_blows::text),
        ('assists', t.assists::text),
        ('max_kills_one_action', t.max_kills_one_action::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'bestiary_completion', format('v%s · %s/%s', t.version, t.defeated, t.available), t.bestiary_completion::text
    FROM warehouse_bestiary_collection t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT metric_key,label,value,(combat_gap OR CASE
        WHEN metric_key IN ('final_boss_wins','floor_guardians_defeated') THEN encounter_gap
        WHEN metric_key IN ('killing_blows','boss_killing_blows','assists','max_kills_one_action') THEN effects_gap
        ELSE monsters_gap END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT metric_key,label,value,partial FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (metric_key IN ('boss_fights','final_boss_wins','floor_guardians_defeated','bestiary_completion')))
ORDER BY 1,2
