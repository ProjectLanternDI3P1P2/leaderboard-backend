-- A transition can be a return. Only living arrivals (including the initial
-- floor) discover floors. A departure removes the hero from later D03 rosters.
CREATE VIEW warehouse_floor_statistics AS
WITH runs AS MATERIALIZED (
    SELECT run_id,hero_id,initial_floor FROM warehouse_detail_runs WHERE streams->>'D03'='true'
), arrivals AS (
    SELECT run_id,hero_id,initial_floor AS floor,false AS transition FROM runs
    UNION ALL
    SELECT r.run_id,r.hero_id,CASE WHEN p->>'is_ghost'='false' THEN (d.b->>'to_floor_number')::bigint END,true
    FROM warehouse_details d CROSS JOIN LATERAL jsonb_array_elements(d.b->'participants') p
    JOIN runs r ON r.run_id=d.run_id AND r.hero_id=p->>'hero_id' WHERE d.event='D03'
)
SELECT hero_id,count(*) FILTER(WHERE transition) AS floor_transitions,
       count(DISTINCT (run_id,floor)) FILTER(WHERE floor IS NOT NULL) AS floors_visited,
       max(floor) AS deepest_floor_alive
FROM arrivals GROUP BY hero_id;

-- D06 describes every generated floor, including floors never reached. Check the
-- full denominator against D14 before using any part of it in a percentage.
CREATE VIEW warehouse_layouts AS
WITH plans AS (
    SELECT d.run_id,(d.b->>'floor_number')::bigint AS floor,d.b->>'generator_version' AS generator,
           d.b->'rooms' AS rooms,d.b->'chests' AS chests
    FROM warehouse_details d JOIN warehouse_detail_status s USING(run_id,scope_id)
    WHERE d.event='D06' AND s.streams->>'D06'='true'
), valid AS (
    SELECT p.run_id FROM plans p JOIN warehouse_detail_closures c USING(run_id)
    WHERE c.event='D14' AND c.closed
    GROUP BY p.run_id,c.b
    HAVING min(floor)=1 AND max(floor)=count(*) AND count(*)=(c.b->>'floor_count')::bigint
       AND sum(jsonb_array_length(rooms))=(c.b->>'room_count')::bigint
       AND bool_and(jsonb_array_length(rooms)>0 AND jsonb_array_length(rooms)=(
           SELECT count(DISTINCT x->>'room_key') FROM jsonb_array_elements(rooms) x
           WHERE x->>'accessible' IS NOT NULL AND x->>'type' IS NOT NULL))
)
SELECT p.* FROM plans p JOIN valid USING(run_id);

-- Keep a physical visit even when its D06 classification is still unavailable.
CREATE VIEW warehouse_room_visits AS
WITH visits AS (
    SELECT DISTINCT d.run_id,d.hero_id,(d.b->>'floor_number')::bigint AS floor,d.b->>'room_key' AS room_key
    FROM warehouse_details d JOIN warehouse_detail_runs r USING(run_id,hero_id)
    WHERE d.event='D07' AND d.b->>'is_ghost'='false' AND r.streams->>'D07'='true'
), rooms AS (
    SELECT run_id,floor,x->>'room_key' AS room_key,x->>'type' AS room_type,x->>'template_id' AS template_id,
           x->>'accessible'='true' AS accessible
    FROM warehouse_layouts CROSS JOIN LATERAL jsonb_array_elements(rooms) x
)
SELECT v.*,r.room_type,r.template_id,r.accessible FROM visits v LEFT JOIN rooms r USING(run_id,floor,room_key);

CREATE VIEW warehouse_room_breakdown AS
SELECT hero_id,room_type,count(*) AS rooms_by_type FROM warehouse_room_visits
WHERE room_type IS NOT NULL GROUP BY hero_id,room_type;

CREATE VIEW warehouse_exploration AS
WITH visits AS MATERIALIZED (SELECT * FROM warehouse_room_visits), floors AS (
    SELECT run_id,floor,count(*) FILTER(WHERE x->>'accessible'='true' AND x->>'type'<>'secret') AS ordinary
    FROM warehouse_layouts CROSS JOIN LATERAL jsonb_array_elements(rooms) x GROUP BY run_id,floor
), reached AS (
    SELECT run_id,hero_id,floor,count(*) AS rooms,
        count(*) FILTER(WHERE accessible AND room_type<>'secret') AS ordinary_seen,
        count(*) FILTER(WHERE room_type='treasure') AS treasures,
        count(*) FILTER(WHERE room_type='secret') AS secrets
    FROM visits GROUP BY run_id,hero_id,floor
), runs AS (
    SELECT r.run_id,r.hero_id,r.ended AND r.won AS won,(r.summary->>'floor_count')::bigint AS expected,
        sum(v.rooms) AS rooms,sum(v.treasures) FILTER(WHERE f.floor IS NOT NULL) AS treasures,
        sum(v.secrets) FILTER(WHERE f.floor IS NOT NULL) AS secrets,
        sum(v.ordinary_seen) FILTER(WHERE f.floor IS NOT NULL) AS seen,sum(f.ordinary) AS available,
        count(*) FILTER(WHERE f.ordinary>0 AND f.ordinary=v.ordinary_seen) AS full_floors
    FROM reached v JOIN warehouse_detail_runs r USING(run_id,hero_id)
    LEFT JOIN floors f USING(run_id,floor)
    GROUP BY r.run_id,r.hero_id,r.ended,r.won,r.summary
), variants AS (
    SELECT hero_id,count(DISTINCT template_id) FILTER(WHERE room_type='secret') AS n
    FROM visits WHERE room_type IS NOT NULL GROUP BY hero_id
)
-- Compare ordinary rooms on floors reached alive. Secrets are a separate bonus.
SELECT hero_id,sum(rooms) AS rooms_explored,max(rooms) AS max_rooms_run,
       sum(treasures) AS treasure_rooms,sum(secrets) AS secret_rooms,max(n) AS secret_variants,
       sum(seen)/nullif(sum(available),0) AS exploration_rate,
       sum(full_floors) FILTER(WHERE available>0) AS full_floors,
       count(*) FILTER(WHERE won AND expected>0 AND full_floors=expected) AS full_exploration_wins
FROM runs LEFT JOIN variants USING(hero_id) GROUP BY hero_id;

-- D14 counts D08 chunks. Check the sequence *inside* the chunks per hero too.
-- A position of departure is already known when stepping back onto it. Only
-- actual arrivals count towards steps and unique destination tiles.
CREATE VIEW warehouse_movement_runs AS
WITH runs AS MATERIALIZED (
    SELECT run_id,hero_id,party_size=1 AND ended AND won AS solo_win
    FROM warehouse_detail_runs WHERE streams->>'D08'='true'
), moves AS MATERIALIZED (
    SELECT d.run_id,d.hero_id,d.b->>'floor_number' AS floor,(x->>'seq')::bigint AS step,
           CASE WHEN x->>'from_x' ~ '^-?[0-9]{1,10}$' THEN (x->>'from_x')::bigint END AS from_x,
           CASE WHEN x->>'from_y' ~ '^-?[0-9]{1,10}$' THEN (x->>'from_y')::bigint END AS from_y,
           CASE WHEN x->>'x' ~ '^-?[0-9]{1,10}$' THEN (x->>'x')::bigint END AS x,
           CASE WHEN x->>'y' ~ '^-?[0-9]{1,10}$' THEN (x->>'y')::bigint END AS y,
           x->>'is_ghost'='false' AND x->>'kind' IN ('walk','gate') AS physical
    FROM warehouse_details d JOIN runs USING(run_id,hero_id)
    LEFT JOIN LATERAL jsonb_array_elements(d.b->'steps') x ON true WHERE d.event='D08'
), valid AS (
    SELECT r.run_id,r.hero_id,r.solo_win FROM runs r LEFT JOIN moves m USING(run_id,hero_id)
    GROUP BY r.run_id,r.hero_id,r.solo_win
    HAVING count(m.run_id)=0 OR (min(step)=1 AND max(step)=count(*) AND count(DISTINCT step)=count(*)
        AND count(physical)=count(*) AND count(from_x)=count(*) AND count(from_y)=count(*)
        AND count(x)=count(*) AND count(y)=count(*)
        AND bool_and(NOT physical OR abs(x-from_x)+abs(y-from_y)=1))
), positions AS (
    SELECT run_id,hero_id,floor,step,from_x AS x,from_y AS y,false AS arrival FROM moves WHERE physical
    UNION ALL
    SELECT run_id,hero_id,floor,step,x,y,true FROM moves WHERE physical
), ranked AS (
    SELECT *,row_number() OVER(PARTITION BY run_id,hero_id,floor,x,y ORDER BY step,arrival) AS visit
    FROM positions
)
SELECT v.run_id,v.hero_id,v.solo_win,count(p.step) AS steps,
       count(DISTINCT (p.floor,p.x,p.y)) FILTER(WHERE p.step IS NOT NULL) AS tiles,
       count(*) FILTER(WHERE p.visit>1) AS backtracks
FROM valid v LEFT JOIN ranked p ON p.run_id=v.run_id AND p.hero_id=v.hero_id AND p.arrival
GROUP BY v.run_id,v.hero_id,v.solo_win;

CREATE VIEW warehouse_movement_statistics AS
SELECT hero_id,sum(steps) AS steps,sum(tiles) AS unique_tiles,sum(backtracks)/nullif(sum(steps),0) AS backtrack_rate
FROM warehouse_movement_runs GROUP BY hero_id;

CREATE VIEW warehouse_step_records AS
WITH maps AS (
    SELECT run_id,min(generator) AS generator_version,count(*) AS floor_count,sum(jsonb_array_length(rooms)) AS room_count
    FROM warehouse_layouts GROUP BY run_id HAVING count(generator)=count(*) AND min(generator)=max(generator)
)
SELECT m.hero_id,r.run_difficulty,g.generator_version,g.floor_count,g.room_count,min(m.steps) AS fewest_steps_win
FROM warehouse_movement_runs m JOIN maps g USING(run_id)
JOIN warehouse_ranking_run_context r ON r.dungeon_id::text=m.run_id AND r.hero_id=m.hero_id
WHERE m.solo_win AND r.run_difficulty IS NOT NULL
GROUP BY m.hero_id,r.run_difficulty,g.generator_version,g.floor_count,g.room_count;

-- Collision and guardian engagement belong to the initiator. Guardian victory
-- belongs to each eligible fighter confirmed on the same D04 encounter.
CREATE VIEW warehouse_encounters AS
SELECT r.run_id,r.hero_id,d.b->>'encounter_id' AS encounter_id,d.b->>'guardian_role' AS guardian_role,
       d.b->>'initiator_hero_id'=r.hero_id AS initiated,d.b->'mobs' AS mobs,
       EXISTS (
           SELECT FROM warehouse_ranking_fighters f JOIN combat_acceptances a
               ON a.combat_id=f.combat_id AND a.hero_id::text=f.hero_id
           WHERE f.hero_id=r.hero_id AND f.run_id::text=r.run_id AND f.session_id::text=r.session_id
               AND a.encounter_id=d.b->>'encounter_id' AND f.floor=(d.b->>'floor_number')::bigint
               AND f.credited AND f.personal_win AND f.confirmed AND r.summary->'expected_combat_ids' ? f.combat_id::text
       ) AS defeated
FROM warehouse_detail_runs r JOIN warehouse_details d USING(run_id)
WHERE d.event='D09' AND r.streams->>'D09'='true';

CREATE VIEW warehouse_mob_breakdown AS
SELECT hero_id,m->>'kind' AS kind,count(DISTINCT (run_id,encounter_id,m->>'element_id')) AS mob_encounters_by_kind
FROM warehouse_encounters CROSS JOIN LATERAL jsonb_array_elements(mobs) m
WHERE initiated AND m->>'kind' IN ('zombie','mage','goblin','bat') AND m->>'element_id' IS NOT NULL
GROUP BY hero_id,m->>'kind';

CREATE VIEW warehouse_encounter_statistics AS
SELECT hero_id,count(*) FILTER(WHERE initiated) AS encounters_triggered,
       count(*) FILTER(WHERE defeated AND guardian_role='floor') AS floor_guardians_defeated,
       count(*) FILTER(WHERE defeated AND guardian_role='final') AS final_boss_wins
FROM warehouse_encounters GROUP BY hero_id;

-- An opening is not a loot grant. For an all/none challenge require a complete,
-- nonempty accessible set and check identities, not merely equal totals.
CREATE VIEW warehouse_chest_statistics AS
WITH opened AS MATERIALIZED (
    SELECT run_id,b->>'opener_hero_id' AS hero_id,(b->>'floor_number')::bigint AS floor,
           b->>'chest_id' AS chest_id,b->>'room_key' AS room_key
    FROM warehouse_details WHERE event='D05'
), eligible AS (
    SELECT run_id,floor,x->>'chest_id' AS chest_id,x->>'room_key' AS room_key
    FROM warehouse_layouts CROSS JOIN LATERAL jsonb_array_elements(chests) x WHERE x->>'accessible'='true'
), runs AS (
    SELECT r.run_id,r.hero_id,r.ended AND r.won AND r.party_size=1 AS solo_win,
           count(o.chest_id) AS n
    FROM warehouse_detail_runs r LEFT JOIN opened o USING(run_id,hero_id)
    WHERE r.streams->>'D05'='true'
    GROUP BY r.run_id,r.hero_id,r.ended,r.won,r.party_size
), challenges AS (
    SELECT r.run_id,r.hero_id,count(*)=count(o.chest_id) AS all_opened
    FROM runs r JOIN eligible e USING(run_id)
    LEFT JOIN opened o USING(run_id,hero_id,floor,chest_id,room_key)
    WHERE r.solo_win AND NOT EXISTS (SELECT FROM opened z WHERE z.run_id=r.run_id AND z.hero_id<>r.hero_id)
    GROUP BY r.run_id,r.hero_id HAVING count(*)=count(DISTINCT e.chest_id)
)
SELECT hero_id,sum(n) AS chests_opened,max(n) AS max_chests_run,
       count(*) FILTER(WHERE c.all_opened) AS all_chests_wins,
       count(*) FILTER(WHERE c.run_id IS NOT NULL AND n=0) AS chests_skipped_wins
FROM runs LEFT JOIN challenges c USING(run_id,hero_id) GROUP BY hero_id;
