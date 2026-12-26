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
), readings(metric_key,label,value) AS (
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_gear_statistics t
    CROSS JOIN LATERAL (VALUES
        ('equipment_changes', t.equipment_changes::text),
        ('equipment_replacements', t.equipment_replacements::text),
        ('slots_used', t.slots_used::text),
        ('items_unequipped', t.items_unequipped::text),
        ('distinct_equipped_items', t.distinct_equipped_items::text),
        ('full_loadout', t.full_loadout::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'best_gear_rarity', NULL::text, t.best_gear_rarity::text
    FROM warehouse_gear_rarity t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'wins_by_weapon', 'Weapon ' || dense_rank() OVER (ORDER BY t.weapon), t.wins_by_weapon::text
    FROM warehouse_weapon_wins t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'unarmed_wins', NULL::text, t.unarmed_wins::text
    FROM warehouse_unarmed t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'consumables_used', NULL::text, t.consumables_used::text
    FROM warehouse_applied_items t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_use_statistics t
    CROSS JOIN LATERAL (VALUES
        ('items_consumed', t.items_consumed::text),
        ('exploration_consumables', t.exploration_consumables::text),
        ('healing_potions', t.healing_potions::text),
        ('mana_potions', t.mana_potions::text),
        ('buff_potions', t.buff_potions::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'consumables_by_item', 'Item ' || dense_rank() OVER (ORDER BY t.item_id)
            || ' · ' || t.context, t.consumables_by_item::text
    FROM warehouse_consumable_breakdown t
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM (
        SELECT sum((NOT consumed)::int) AS no_consumable_wins,
            sum((healing=0)::int) AS no_heal_wins,sum((damage=0)::int) AS no_damage_wins
        FROM victories
    ) t
    CROSS JOIN LATERAL (VALUES
        ('no_consumable_wins', t.no_consumable_wins::text),
        ('no_heal_wins', t.no_heal_wins::text),
        ('no_damage_wins', t.no_damage_wins::text)
    ) v(metric_key,value)
), assessed AS (
    SELECT metric_key,label,value,(CASE
        WHEN metric_key IN ('equipment_changes','equipment_replacements','slots_used','items_unequipped',
            'distinct_equipped_items','full_loadout') THEN equipment
        WHEN metric_key='best_gear_rarity' THEN equipment OR catalogue
        WHEN metric_key='wins_by_weapon' THEN initial_weapon
        WHEN metric_key='unarmed_wins' THEN unarmed
        WHEN metric_key='consumables_used' THEN debits OR combat_uses IS DISTINCT FROM value::numeric
        WHEN metric_key IN ('items_consumed','exploration_consumables','healing_potions',
            'mana_potions','buff_potions','consumables_by_item') THEN debits
        WHEN metric_key='no_consumable_wins' THEN items
        WHEN metric_key='no_heal_wins' THEN healing
        WHEN metric_key='no_damage_wins' THEN damage
    END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT metric_key,label,value,partial,false AS not_occurred FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value='0' AND metric_key IN ('equipment_changes','equipment_replacements',
        'slots_used','items_unequipped','distinct_equipped_items','full_loadout','no_consumable_wins',
        'no_heal_wins','no_damage_wins'))
UNION ALL
SELECT metric_key,NULL,NULL,false,true
FROM warehouse_run_starts s JOIN warehouse_run_statistics r USING(hero_id)
CROSS JOIN (VALUES ('wins_by_weapon'),('unarmed_wins'),('no_consumable_wins'),('no_heal_wins'),('no_damage_wins')) absent(metric_key)
WHERE s.hero_id=@hero AND s.disputed_runs+s.runs_awaiting_result=0 AND r.dungeons_completed=0
ORDER BY 1,2
