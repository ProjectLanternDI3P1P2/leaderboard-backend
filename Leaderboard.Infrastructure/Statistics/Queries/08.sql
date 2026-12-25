-- The combat contract contains monster type IDs but no display names.
-- Use a shared local index across the two breakdowns, never the underlying UUID.
WITH monsters AS MATERIALIZED (
    SELECT monster_type, (CASE WHEN boss THEN 'Boss '
        WHEN @locale='fr' THEN 'Monstre ' ELSE 'Monster ' END)
        || row_number() OVER (ORDER BY monster_type) AS name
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
), readings(number,label,value) AS (
    SELECT v.number, NULL::text, v.value
    FROM warehouse_ranking_combat_statistics t
    CROSS JOIN LATERAL (VALUES
        (147, t.bosses_killed::text),
        (148, t.secondary_bosses_killed::text),
        (149, t.monsters_defeated::text),
        (150, t.normal_monsters_defeated::text),
        (154, t.largest_pack_defeated::text),
        (155, t.boss_fights::text),
        (156, t.boss_win_rate::text),
        (159, t.max_bosses_per_run::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_ranking_monster_statistics t
    CROSS JOIN LATERAL (VALUES
        (151, t.monster_types_defeated::text),
        (153, t.highest_monster_level::text),
        (157, t.distinct_bosses::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 152, m.name, t.monster_kills_by_type::text
    FROM warehouse_ranking_bestiary t
    JOIN monsters m USING (monster_type)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 158, m.name || (CASE WHEN @locale='fr' THEN ' · Difficulté ' ELSE ' · Difficulty ' END)
            || t.run_difficulty || (CASE WHEN @locale='fr' THEN ' · Groupe ' ELSE ' · Party ' END) || t.party_size, extract(epoch FROM t.fastest_boss)::text
    FROM warehouse_ranking_fastest_boss t
    JOIN monsters m USING (monster_type)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_encounter_statistics t
    CROSS JOIN LATERAL (VALUES
        (160, t.final_boss_wins::text),
        (161, t.floor_guardians_defeated::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_offense t
    CROSS JOIN LATERAL (VALUES
        (162, t.killing_blows::text),
        (163, t.boss_killing_blows::text),
        (164, t.assists::text),
        (165, t.max_kills_one_action::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 166, format('v%s · %s/%s', t.version, t.defeated, t.available), t.bestiary_completion::text
    FROM warehouse_bestiary_collection t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT number,label,value,(combat_gap OR CASE
        WHEN number IN (160,161) THEN encounter_gap
        WHEN number BETWEEN 162 AND 165 THEN effects_gap
        ELSE monsters_gap END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT number,label,value,partial FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (number IN (155,160,161,166)))
ORDER BY 1,2
