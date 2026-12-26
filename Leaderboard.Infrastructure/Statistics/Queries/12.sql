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
), readings(metric_key,label,value) AS (
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_floor_statistics t
    CROSS JOIN LATERAL (VALUES
        ('floor_transitions', t.floor_transitions::text),
        ('floors_visited', t.floors_visited::text),
        ('deepest_floor_alive', t.deepest_floor_alive::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_exploration t
    CROSS JOIN LATERAL (VALUES
        ('rooms_explored', t.rooms_explored::text),
        ('treasure_rooms', t.treasure_rooms::text),
        ('secret_rooms', t.secret_rooms::text),
        ('secret_variants', t.secret_variants::text),
        ('max_rooms_run', t.max_rooms_run::text),
        ('exploration_rate', t.exploration_rate::text),
        ('full_floors', t.full_floors::text),
        ('full_exploration_wins', t.full_exploration_wins::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'rooms_by_type', replace(t.room_type, '_', ' '), t.rooms_by_type::text
    FROM warehouse_room_breakdown t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_movement_statistics t
    CROSS JOIN LATERAL (VALUES
        ('steps', t.steps::text),
        ('unique_tiles', t.unique_tiles::text),
        ('backtrack_rate', t.backtrack_rate::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'fewest_steps_win', format('Difficulty %s · %s floors · %s rooms · %s', t.run_difficulty, t.floor_count, t.room_count, t.generator_version), t.fewest_steps_win::text
    FROM warehouse_step_records t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'encounters_triggered', NULL::text, t.encounters_triggered::text
    FROM warehouse_encounter_statistics t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'mob_encounters_by_kind', t.kind, t.mob_encounters_by_kind::text
    FROM warehouse_mob_breakdown t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_chest_statistics t
    CROSS JOIN LATERAL (VALUES
        ('chests_opened', t.chests_opened::text),
        ('max_chests_run', t.max_chests_run::text),
        ('all_chests_wins', t.all_chests_wins::text),
        ('chests_skipped_wins', t.chests_skipped_wins::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'gate_first', NULL::text, t.gate_first::text
    FROM warehouse_gate_statistics t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT metric_key,label,value,(CASE
        WHEN metric_key IN ('floor_transitions','floors_visited','deepest_floor_alive') THEN floors
        WHEN metric_key IN ('rooms_explored','max_rooms_run') THEN visits
        WHEN metric_key IN ('rooms_by_type','treasure_rooms','secret_rooms','secret_variants',
            'exploration_rate','full_floors','full_exploration_wins') THEN visits OR maps
        WHEN metric_key IN ('steps','unique_tiles','backtrack_rate') THEN steps
        WHEN metric_key='fewest_steps_win' THEN steps OR maps
        WHEN metric_key='encounters_triggered' THEN encounters
        WHEN metric_key='mob_encounters_by_kind' THEN encounters OR missing_contact
        WHEN metric_key IN ('chests_opened','max_chests_run') THEN chests
        WHEN metric_key IN ('all_chests_wins','chests_skipped_wins') THEN solo_chests
        WHEN metric_key='gate_first' THEN gates
    END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT metric_key,label,value,partial,false AS not_occurred FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (metric_key IN ('full_exploration_wins','all_chests_wins','chests_skipped_wins','gate_first')))
    AND (metric_key NOT IN ('all_chests_wins','chests_skipped_wins') OR (SELECT eligible FROM gaps))
UNION ALL
SELECT absent.metric_key,NULL,NULL,false,true
FROM warehouse_run_starts s JOIN warehouse_run_statistics r USING(hero_id)
CROSS JOIN LATERAL (VALUES ('full_exploration_wins',r.dungeons_completed),('fewest_steps_win',r.dungeons_completed),
    ('all_chests_wins',r.solo_wins),('chests_skipped_wins',r.solo_wins)) absent(metric_key,wins)
WHERE s.hero_id=@hero AND s.disputed_runs+s.runs_awaiting_result=0 AND absent.wins=0
ORDER BY 1,2
