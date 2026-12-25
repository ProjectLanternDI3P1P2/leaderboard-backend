-- Count missing closures too. A gap in one D14 stream does not invalidate
-- independent activity, such as a chest opening without a usable map.
WITH history AS MATERIALIZED (
    SELECT r.dungeon_id::text AS run_id,r.party_size,r.personal_outcome='victory' AS win,s.streams
    FROM warehouse_hero_runs r LEFT JOIN warehouse_detail_status s
        ON s.run_id=r.dungeon_id::text AND s.scope_id=s.run_id
    WHERE r.hero_id=@hero AND r.status IN ('complete','incomplete')
), layouts AS (
    SELECT run_id,bool_or(EXISTS (
        SELECT FROM jsonb_array_elements(chests) c WHERE c->>'accessible'='true'
    )) AS accessible_chest
    FROM warehouse_layouts GROUP BY run_id
), gaps AS (
    SELECT count(*) FILTER(WHERE streams->>'D03' IS DISTINCT FROM 'true')>0 AS floors,
        count(*) FILTER(WHERE streams->>'D05' IS DISTINCT FROM 'true')>0 AS chests,
        count(*) FILTER(WHERE l.run_id IS NULL)>0 AS maps,
        count(*) FILTER(WHERE streams->>'D07' IS DISTINCT FROM 'true')>0 AS visits,
        count(*) FILTER(WHERE m.run_id IS NULL)>0 AS steps,
        count(*) FILTER(WHERE streams->>'D09' IS DISTINCT FROM 'true')>0 AS encounters,
        count(*) FILTER(WHERE party_size>1 AND (
            streams->>'D03' IS DISTINCT FROM 'true' OR gate.complete IS NOT TRUE OR
            EXISTS (SELECT FROM warehouse_details x WHERE x.run_id=h.run_id
                AND x.event='D10' AND x.b->>'living_party_size' IS NULL)
        ))>0 AS gates,
        count(*) FILTER(WHERE win AND party_size=1 AND
            (streams->>'D05' IS DISTINCT FROM 'true' OR l.run_id IS NULL))>0 AS solo_chests,
        count(*) FILTER(WHERE win AND party_size=1 AND streams->>'D05'='true' AND l.accessible_chest)>0 AS eligible,
        EXISTS (
            SELECT FROM warehouse_details d JOIN history USING(run_id)
            WHERE d.event='D09' AND d.b->>'guardian_role'='none' AND d.b->>'contact_hero_id' IS NULL
        ) AS missing_contact
    FROM history h LEFT JOIN layouts l USING(run_id)
    LEFT JOIN warehouse_movement_runs m ON m.run_id=h.run_id AND m.hero_id=@hero
    LEFT JOIN warehouse_context_streams gate ON gate.run_id=h.run_id AND gate.event='D10'
), readings(number,label,value) AS (
    SELECT v.number, NULL::text, v.value
    FROM warehouse_floor_statistics t
    CROSS JOIN LATERAL (VALUES
        (227, t.floor_transitions::text),
        (228, t.floors_visited::text),
        (229, t.deepest_floor_alive::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_exploration t
    CROSS JOIN LATERAL (VALUES
        (230, t.rooms_explored::text),
        (232, t.treasure_rooms::text),
        (233, t.secret_rooms::text),
        (234, t.secret_variants::text),
        (235, t.max_rooms_run::text),
        (236, t.exploration_rate::text),
        (237, t.full_floors::text),
        (238, t.full_exploration_wins::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 231, replace(t.room_type, '_', ' '), t.rooms_by_type::text
    FROM warehouse_room_breakdown t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_movement_statistics t
    CROSS JOIN LATERAL (VALUES
        (239, t.steps::text),
        (240, t.unique_tiles::text),
        (241, t.backtrack_rate::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 242, format('Difficulty %s · %s floors · %s rooms · %s', t.run_difficulty, t.floor_count, t.room_count, t.generator_version), t.fewest_steps_win::text
    FROM warehouse_step_records t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 243, NULL::text, t.encounters_triggered::text
    FROM warehouse_encounter_statistics t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 244, t.kind, t.mob_encounters_by_kind::text
    FROM warehouse_mob_breakdown t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_chest_statistics t
    CROSS JOIN LATERAL (VALUES
        (245, t.chests_opened::text),
        (246, t.max_chests_run::text),
        (247, t.all_chests_wins::text),
        (248, t.chests_skipped_wins::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 249, NULL::text, t.gate_first::text
    FROM warehouse_gate_statistics t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT number,label,value,(CASE
        WHEN number<=229 THEN floors
        WHEN number IN (230,235) THEN visits
        WHEN number BETWEEN 231 AND 238 THEN visits OR maps
        WHEN number BETWEEN 239 AND 241 THEN steps
        WHEN number=242 THEN steps OR maps
        WHEN number=243 THEN encounters
        WHEN number=244 THEN encounters OR missing_contact
        WHEN number IN (245,246) THEN chests
        WHEN number IN (247,248) THEN solo_chests
        WHEN number=249 THEN gates
    END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT number,label,value,partial,false AS not_occurred FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (number IN (238,247,248,249)))
    AND (number NOT IN (247,248) OR (SELECT eligible FROM gaps))
UNION ALL
SELECT absent.number,NULL,NULL,false,true
FROM warehouse_run_starts s JOIN warehouse_run_statistics r USING(hero_id)
CROSS JOIN LATERAL (VALUES (238,r.dungeons_completed),(242,r.dungeons_completed),
    (247,r.solo_wins),(248,r.solo_wins)) absent(number,wins)
WHERE s.hero_id=@hero AND s.disputed_runs+s.runs_awaiting_result=0 AND absent.wins=0
ORDER BY 1,2
