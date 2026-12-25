CREATE OR REPLACE VIEW warehouse_initial_gear AS
SELECT i.run_id,i.hero_id,i.streams,d.b->'slots' AS slots
FROM warehouse_inventory_runs i JOIN warehouse_details d USING(run_id,hero_id)
WHERE d.event='R08' AND d.b->>'snapshot_id'=i.initial_snapshot_id AND d.b->>'complete'='true'
    AND (SELECT count(*) FROM warehouse_details x WHERE x.run_id=d.run_id AND x.hero_id=d.hero_id AND x.event='R08')=1
    AND EXISTS (SELECT FROM warehouse_detail_closures c WHERE c.run_id=d.run_id AND c.hero_id=d.hero_id
        AND c.event='R13' AND c.closed AND (c.b->>'started_at')::timestamptz=(d.b->>'effective_at')::timestamptz)
    AND jsonb_array_length(d.b->'allowed_slots')>0
    AND jsonb_array_length(d.b->'allowed_slots')=jsonb_array_length(d.b->'slots')
    AND jsonb_array_length(d.b->'allowed_slots')=(
        SELECT count(DISTINCT slot->>'slot') FROM jsonb_array_elements(d.b->'slots') slot
        WHERE (d.b->'allowed_slots') ? (slot->>'slot'));

CREATE OR REPLACE VIEW warehouse_gear_statistics AS
WITH operations AS (
    SELECT *,sum(delta) OVER(PARTITION BY run_id,hero_id ORDER BY seq) AS occupied FROM warehouse_gear_operations
), changes AS (
    SELECT hero_id,run_id,seq,change,item_id,replaced,occupied FROM operations
    UNION ALL
    SELECT hero_id,run_id,seq,b->>'change',b->>'item_id',
        EXISTS (SELECT FROM jsonb_array_elements(b->'slots') a WHERE a ? 'before_id' AND a ? 'after_id'),NULL
    FROM (SELECT DISTINCT ON (hero_id,b->>'change_id') * FROM warehouse_details
          WHERE event='R06' AND run_id IS NULL ORDER BY hero_id,b->>'change_id',message_id) d
), worn AS (
    SELECT d.hero_id,slot->>'code' AS slot,d.b->>'item_id' AS item_id
    FROM warehouse_details d JOIN changes o ON o.hero_id=d.hero_id AND o.run_id IS NOT DISTINCT FROM d.run_id AND o.seq=d.seq
    CROSS JOIN LATERAL jsonb_array_elements(d.b->'slots') slot
    WHERE d.event='R06' AND slot ? 'after_id'
    UNION ALL
    SELECT hero_id,slot->>'slot',slot->>'definition_id' FROM warehouse_initial_gear
    CROSS JOIN LATERAL jsonb_array_elements(slots) slot WHERE slot ? 'instance_id'
), totals AS (
    SELECT hero_id,count(DISTINCT slot) AS slots_used,count(DISTINCT item_id) AS items FROM worn GROUP BY hero_id
)
SELECT hero_id,count(*) FILTER(WHERE change='equipped') AS equipment_changes,
    count(*) FILTER(WHERE replaced AND change='equipped') AS equipment_replacements,
    count(*) FILTER(WHERE change='unequipped') AS items_unequipped,max(slots_used) AS slots_used,
    coalesce(max(items),0) AS distinct_equipped_items,max(occupied) AS full_loadout
FROM changes LEFT JOIN totals USING(hero_id) GROUP BY hero_id;

-- One D11 is a resource change. R07 is the debit and never a second heal.
CREATE VIEW warehouse_resource_statistics AS
WITH exploration AS (
    SELECT d.hero_id,sum(greatest(0,(b->>'hp_after')::int-(b->>'hp_before')::int)) AS hp,
        sum(greatest(0,(b->>'mana_after')::int-(b->>'mana_before')::int)) AS mana
    FROM warehouse_details d JOIN warehouse_detail_runs r USING(run_id,hero_id)
    WHERE d.event='D11' AND r.streams->>'D11'='true' AND d.b ? 'use_id'
    GROUP BY d.hero_id
)
SELECT hero_id,coalesce(o.self_healing,0)+coalesce(e.hp,0) AS self_healing,
    coalesce(o.healing_done,0)+coalesce(e.hp,0) AS healing_done,
    coalesce(d.healing_received,0)+coalesce(e.hp,0) AS healing_received,
    coalesce(d.mana_restored,0)+coalesce(e.mana,0) AS mana_restored
FROM warehouse_offense o FULL JOIN warehouse_defense d USING(hero_id) FULL JOIN exploration e USING(hero_id);
