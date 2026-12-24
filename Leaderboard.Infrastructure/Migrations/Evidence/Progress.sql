-- Count actual losses and gains independently. A later heal never erases a hit.
CREATE VIEW warehouse_run_proofs AS
WITH outside AS (
    SELECT run_id,hero_id,
        sum(greatest(0,(b->>'hp_before')::bigint-(b->>'hp_after')::bigint)) AS damage,
        sum(greatest(0,(b->>'hp_after')::bigint-(b->>'hp_before')::bigint)) AS healing,
        bool_or(b ? 'use_id' OR b->>'source_kind'='consumable') AS consumed
    FROM warehouse_details WHERE event='D11' GROUP BY run_id,hero_id
), battles AS (
    SELECT p.run_id,p.hero_id,count(*) FILTER(WHERE p.effects_ok) AS verified_effects,
        count(*) FILTER(WHERE p.items_ok) AS verified_items,sum(i.damage_taken) AS damage,sum(i.healing_received) AS healing
    FROM warehouse_fight_proof p LEFT JOIN warehouse_incoming i USING(run_id,combat_id,hero_id)
    GROUP BY p.run_id,p.hero_id
), winning AS (
    SELECT r.*,jsonb_array_length(summary->'expected_combat_ids') AS fights
    FROM warehouse_detail_runs r WHERE ended AND won AND all_combats AND r.streams->>'D11'='true'
    AND NOT EXISTS (SELECT FROM warehouse_detail_closures c WHERE c.run_id=r.run_id
        AND c.event='C10' AND NOT (r.summary->'expected_combat_ids' ? c.scope_id))
)
SELECT w.run_id,w.hero_id,
    CASE WHEN coalesce(b.verified_effects,0)=w.fights THEN coalesce(b.damage,0)+coalesce(o.damage,0) END AS damage,
    CASE WHEN coalesce(b.verified_effects,0)=w.fights THEN coalesce(b.healing,0)+coalesce(o.healing,0) END AS healing,
    CASE WHEN i.uses_verified AND coalesce(b.verified_items,0)=w.fights THEN
         i.uses>0 OR coalesce(o.consumed,false) OR EXISTS (
             SELECT FROM warehouse_detail_actions a WHERE a.run_id=w.run_id AND a.hero_id=w.hero_id AND a.kind='item'
         ) END AS consumed
FROM winning w LEFT JOIN outside o USING(run_id,hero_id)
LEFT JOIN battles b USING(run_id,hero_id) LEFT JOIN warehouse_inventory_runs i USING(run_id,hero_id);

CREATE VIEW warehouse_clean_runs AS
SELECT hero_id,sum((damage=0)::int) AS no_damage_wins,sum((healing=0)::int) AS no_heal_wins,
    sum((NOT consumed)::int) AS no_consumable_wins
FROM warehouse_run_proofs GROUP BY hero_id;

-- These are the only advanced values needed at every publication. The other
-- metrics remain queryable from PostgreSQL without reopening the raw archive.
CREATE TABLE warehouse_advanced_progress (
    hero_id text PRIMARY KEY,flawless_combat_wins bigint,no_damage_wins bigint,no_consumable_wins bigint,
    max_kills_one_action bigint,critical_hits bigint,best_dodge_streak bigint,emergency_heals bigint,ally_healing bigint,
    secret_rooms bigint,full_floors bigint,chests_opened bigint,legendary_items bigint,distinct_items bigint
);
CREATE FUNCTION warehouse_refresh_evidence() RETURNS void LANGUAGE plpgsql SET jit=off AS $$
BEGIN
    DELETE FROM warehouse_advanced_progress;
    DELETE FROM warehouse_detail_status;
    DELETE FROM warehouse_fight_proof;
    IF NOT EXISTS (SELECT FROM warehouse_details) THEN RETURN; END IF;
    INSERT INTO warehouse_detail_status
        SELECT run_id,scope_id,jsonb_object_agg(event,complete)
        FROM warehouse_detail_checks GROUP BY run_id,scope_id;
    PERFORM warehouse_verify_fights();
    INSERT INTO warehouse_advanced_progress
    WITH defense AS MATERIALIZED (SELECT * FROM warehouse_defense),
         clean AS MATERIALIZED (SELECT * FROM warehouse_clean_runs),
         offense AS MATERIALIZED (SELECT * FROM warehouse_offense),
         rooms AS MATERIALIZED (SELECT * FROM warehouse_exploration),
         chests AS MATERIALIZED (SELECT * FROM warehouse_chest_statistics),
         loot AS MATERIALIZED (SELECT * FROM warehouse_loot_statistics)
    SELECT hero_id,flawless_combat_wins,no_damage_wins,no_consumable_wins,
           max_kills_one_action,critical_hits,best_dodge_streak,emergency_heals,ally_healing,
           secret_rooms,full_floors,chests_opened,legendary_items,distinct_items
    FROM defense FULL JOIN clean USING(hero_id) FULL JOIN offense USING(hero_id)
        FULL JOIN rooms USING(hero_id) FULL JOIN chests USING(hero_id) FULL JOIN loot USING(hero_id)
    WHERE hero_id IS NOT NULL;
END $$;

INSERT INTO warehouse_ranking_rules(achievement_id,version,label,stat_key,target,required_streams,unit)
SELECT key,1,label,key,target,string_to_array(streams,','),CASE WHEN key='ally_healing' THEN 'hp' ELSE 'count' END
FROM (VALUES
    ('flawless_combat_wins','Intouchable',1,'C01,C05,C07,C08,C10,D04'),
    ('no_damage_wins','Sans une égratignure',1,'D01,D02,D04,D11,D14,C01,C05,C07,C08,C10'),
    ('no_consumable_wins','Sans provision',1,'D01,D02,D04,D11,D14,C01,C04,C05,C07,C10,R07,R13'),
    ('max_kills_one_action','Maître de zone',3,'C01,C05,C07,C08,C10,D04'),
    ('critical_hits','Œil de lynx',100,'C01,C05,C07,C08,C10,D04'),
    ('best_dodge_streak','Insaisissable',3,'C01,C05,C07,C08,C10,D04'),
    ('emergency_heals','Secouriste',5,'C01,C05,C07,C08,C10,D04'),
    ('ally_healing','Guérisseur',1000,'C01,C05,C07,C08,C10,D04'),
    ('secret_rooms','Curiosité récompensée',1,'D06,D07,D14'),
    ('full_floors','Cartographe',1,'D06,D07,D14'),
    ('chests_opened','Chasseur de trésors',50,'D05,D14'),
    ('legendary_items','Trouvaille légendaire',1,'R02'),
    ('distinct_items','Collectionneur',20,'R02')
) AS catalogue(key,label,target,streams);
