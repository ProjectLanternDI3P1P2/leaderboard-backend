WITH history AS MATERIALIZED (
    SELECT dungeon_id::text AS run_id,personal_outcome='victory' AS won
    FROM warehouse_hero_runs WHERE hero_id=@hero AND status IN ('complete','incomplete')
), inventory AS (
    -- Changes made outside a run have no R13 to wait for.
    SELECT run_id FROM history
    UNION
    SELECT run_id FROM warehouse_details WHERE hero_id=@hero AND run_id IS NOT NULL AND event IN ('R06','R07','R13')
), victories AS MATERIALIZED (
    -- An absent proof does not establish a win without damage, healing or items.
    SELECT p.damage,p.healing,p.consumed FROM history h
    LEFT JOIN warehouse_run_proofs p ON p.run_id=h.run_id AND p.hero_id=@hero
    WHERE h.won
), worn AS (
    -- Older equipment changes can be valid even when their catalogue is missing.
    SELECT d.b->>'catalog_version' AS version,slot->>'definition_id' AS item_id
    FROM warehouse_details d CROSS JOIN LATERAL jsonb_array_elements(d.b->'slots') slot
    WHERE d.hero_id=@hero AND d.event='R08' AND d.b->>'complete'='true' AND slot ? 'instance_id'
    UNION
    SELECT b->>'catalog_version',b->>'item_id'
    FROM warehouse_details WHERE hero_id=@hero AND event='R06' AND b->>'change'='equipped'
), gaps AS (
    SELECT count(*) FILTER(WHERE g.run_id IS NULL OR i.streams->>'R06' IS DISTINCT FROM 'true')>0 AS equipment,
        count(*) FILTER(WHERE h.won AND (g.run_id IS NULL OR d.run_id IS NULL))>0 AS initial_weapon,
        count(*) FILTER(WHERE h.won AND (g.run_id IS NULL OR d.run_id IS NULL
            OR i.streams->>'R06' IS DISTINCT FROM 'true'))>0 AS unarmed,
        count(*) FILTER(WHERE i.uses_verified IS NOT TRUE)>0 AS debits,
        EXISTS (SELECT FROM worn w LEFT JOIN warehouse_item_definitions i USING(version,item_id)
            WHERE i.rarity_order IS NULL) AS catalogue,
        (SELECT sum(quantity) FROM warehouse_debits WHERE hero_id=@hero AND context='combat') AS combat_uses,
        EXISTS (SELECT FROM victories WHERE consumed IS NULL) AS items,
        EXISTS (SELECT FROM victories WHERE healing IS NULL) AS healing,
        EXISTS (SELECT FROM victories WHERE damage IS NULL) AS damage
    FROM inventory r LEFT JOIN history h USING(run_id)
    LEFT JOIN warehouse_inventory_runs i ON i.run_id=r.run_id AND i.hero_id=@hero
    LEFT JOIN warehouse_initial_gear g ON g.run_id=r.run_id AND g.hero_id=@hero
    LEFT JOIN warehouse_detail_runs d ON d.run_id=r.run_id AND d.hero_id=@hero
), readings(number,label,value) AS (
    SELECT v.number, NULL::text, v.value
    FROM warehouse_gear_statistics t
    CROSS JOIN LATERAL (VALUES
        (269, t.equipment_changes::text),
        (270, t.equipment_replacements::text),
        (271, t.slots_used::text),
        (272, t.items_unequipped::text),
        (273, t.distinct_equipped_items::text),
        (274, t.full_loadout::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 275, NULL::text, t.best_gear_rarity::text
    FROM warehouse_gear_rarity t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 276, 'Weapon ' || dense_rank() OVER (ORDER BY t.weapon), t.wins_by_weapon::text
    FROM warehouse_weapon_wins t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 277, NULL::text, t.unarmed_wins::text
    FROM warehouse_unarmed t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 278, NULL::text, t.consumables_used::text
    FROM warehouse_applied_items t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_use_statistics t
    CROSS JOIN LATERAL (VALUES
        (279, t.items_consumed::text),
        (280, t.exploration_consumables::text),
        (281, t.healing_potions::text),
        (282, t.mana_potions::text),
        (283, t.buff_potions::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 284, 'Item ' || dense_rank() OVER (ORDER BY t.item_id)
            || ' · ' || t.context, t.consumables_by_item::text
    FROM warehouse_consumable_breakdown t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM (
        SELECT sum((NOT consumed)::int) AS no_consumable_wins,
            sum((healing=0)::int) AS no_heal_wins,sum((damage=0)::int) AS no_damage_wins
        FROM victories
    ) t
    CROSS JOIN LATERAL (VALUES
        (285, t.no_consumable_wins::text),
        (286, t.no_heal_wins::text),
        (287, t.no_damage_wins::text)
    ) v(number,value)
), assessed AS (
    SELECT number,label,value,(CASE
        WHEN number<=274 THEN equipment
        WHEN number=275 THEN equipment OR catalogue
        WHEN number=276 THEN initial_weapon
        WHEN number=277 THEN unarmed
        WHEN number=278 THEN debits OR combat_uses IS DISTINCT FROM value::numeric
        WHEN number<=284 THEN debits
        WHEN number=285 THEN items
        WHEN number=286 THEN healing
        WHEN number=287 THEN damage
    END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT number,label,value,partial,false AS not_occurred FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value='0' AND number IN (269,270,271,272,273,274,285,286,287))
UNION ALL
SELECT number,NULL,NULL,false,true
FROM warehouse_run_starts s JOIN warehouse_run_statistics r USING(hero_id)
CROSS JOIN (VALUES (276),(277),(285),(286),(287)) absent(number)
WHERE s.hero_id=@hero AND s.disputed_runs+s.runs_awaiting_result=0 AND r.dungeons_completed=0
ORDER BY 1,2
