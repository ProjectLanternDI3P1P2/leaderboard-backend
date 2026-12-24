-- Quantities come from the committed delta, never the closing balance or the
-- contents of a generated chest. Exclude ambiguous line identities.
CREATE VIEW warehouse_grant_lines AS
WITH lines AS (
    SELECT d.*,count(*) OVER (PARTITION BY b->>'grant_line_id') AS copies
    FROM warehouse_details d WHERE event='R02'
)
SELECT hero_id,run_id,b->>'reward_id' AS reward_id,b->>'grant_line_id' AS line_id,b->>'chest_id' AS chest_id,
       b->>'item_id' AS item_id,b->>'rarity' AS rarity,b->>'category' AS category,
       b->>'source_detail' AS source,b->>'distribution' AS distribution,(b->>'quantity')::bigint AS quantity
FROM lines WHERE copies=1 AND b->>'acquisition_kind'='loot';

CREATE VIEW warehouse_loot_statistics AS
WITH credits AS (
    SELECT l.*,s.streams->>'R02'='true' AS closed,
        sum(quantity) OVER(PARTITION BY l.hero_id,l.run_id) AS run_total
    FROM warehouse_grant_lines l LEFT JOIN warehouse_detail_status s ON s.run_id=l.run_id AND s.scope_id=l.hero_id
)
SELECT hero_id,count(DISTINCT reward_id) AS rewards_earned,sum(quantity) AS items_received,
    count(DISTINCT item_id) AS distinct_items,count(DISTINCT reward_id) FILTER(WHERE source='boss') AS boss_loot,
    count(DISTINCT reward_id) FILTER(WHERE source='enemy') AS monster_loot,
    count(DISTINCT reward_id) FILTER(WHERE distribution='unique') AS unique_party_loot,
    sum(CASE WHEN rarity IN ('rare','epic','legendary') THEN quantity ELSE 0 END) AS rare_or_better,
    sum(CASE WHEN rarity IN ('epic','legendary') THEN quantity ELSE 0 END) AS epic_or_better,
    sum(CASE WHEN rarity='legendary' THEN quantity ELSE 0 END) AS legendary_items,
    count(DISTINCT item_id) FILTER(WHERE rarity='legendary') AS distinct_legendaries,
    max(run_total) FILTER(WHERE closed) AS best_loot_run
FROM credits GROUP BY hero_id;
CREATE VIEW warehouse_loot_breakdown AS
SELECT hero_id,source,rarity,category,
    count(DISTINCT reward_id) FILTER(WHERE source IS NOT NULL) AS rewards_by_source,
    sum(quantity) FILTER(WHERE rarity IS NOT NULL) AS loot_by_rarity,
    sum(quantity) FILTER(WHERE category IS NOT NULL) AS items_by_category
FROM warehouse_grant_lines GROUP BY GROUPING SETS ((hero_id,source),(hero_id,rarity),(hero_id,category));

CREATE VIEW warehouse_claim_statistics AS
WITH revisions AS (
    SELECT hero_id,run_id,b->>'chest_id' AS chest_id,b->>'reward_id' AS reward_id,
        b->>'status' AS status,b->>'reason' AS reason,b->'transferred_line_ids' AS ids,
        rank() OVER(PARTITION BY run_id,hero_id,b->>'chest_id' ORDER BY (b->>'revision')::bigint DESC) AS recency,
        count(*) OVER(PARTITION BY run_id,hero_id,b->>'chest_id',b->>'revision') AS copies
    FROM warehouse_details WHERE event='R04'
)
SELECT hero_id,count(*) FILTER(WHERE status='claimed' AND jsonb_array_length(ids)>0 AND NOT EXISTS (
        SELECT FROM jsonb_array_elements_text(ids) t(id) WHERE NOT EXISTS (
            SELECT FROM warehouse_grant_lines l WHERE l.line_id=t.id AND l.hero_id=c.hero_id
            AND l.reward_id=c.reward_id AND l.run_id=c.run_id AND l.chest_id=c.chest_id))) AS chest_claims,
    count(*) FILTER(WHERE status='refused' AND reason='no_space') AS loot_pending_capacity
FROM revisions c WHERE recency=1 AND copies=1 GROUP BY hero_id;

-- R07 is the sole source of debits. Multiple effects per use or a matching
-- C04 never multiply the quantity. R15 refills are not debits.
CREATE VIEW warehouse_debits AS
WITH uses AS (
    SELECT d.*,count(*) OVER(PARTITION BY b->>'use_id') AS copies FROM warehouse_details d WHERE event='R07'
)
SELECT hero_id,run_id,combat_id,b->>'use_id' AS use_id,b->>'action_id' AS action_id,
    b->>'item_id' AS item_id,b->>'context' AS context,b->'effect_codes' AS effects,(b->>'quantity')::bigint AS quantity
FROM uses WHERE copies=1;

CREATE VIEW warehouse_use_statistics AS
SELECT hero_id,sum(quantity) AS items_consumed,sum(quantity) FILTER(WHERE context='exploration') AS exploration_consumables,
    sum(quantity) FILTER(WHERE effects ?| array['restore_hp','regen_hp']) AS healing_potions,
    sum(quantity) FILTER(WHERE effects ? 'restore_mana') AS mana_potions,
    sum(quantity) FILTER(WHERE effects ?| array['buff_attack','buff_defense']) AS buff_potions
FROM warehouse_debits GROUP BY hero_id;
CREATE VIEW warehouse_consumable_breakdown AS
SELECT hero_id,item_id,context,sum(quantity) AS consumables_by_item FROM warehouse_debits GROUP BY hero_id,item_id,context;
CREATE VIEW warehouse_applied_items AS
SELECT a.hero_id,sum(u.quantity) AS consumables_used
FROM warehouse_detail_actions a JOIN warehouse_fight_proof p USING(run_id,combat_id,hero_id)
JOIN warehouse_debits u USING(run_id,combat_id,hero_id,use_id)
JOIN warehouse_details d ON d.scope_id=a.combat_id AND d.b->>'use_id'=a.use_id AND d.b->>'command_id'=a.command_id
    AND d.b->>'actor_fighter_id'=a.fighter_id AND (d.b->>'action_seq')::bigint=a.action_seq
WHERE d.event='C04' AND a.kind='item' AND p.items_ok AND u.context='combat'
    AND u.action_id=a.command_id AND (d.b->>'quantity')::bigint=u.quantity GROUP BY a.hero_id;

CREATE VIEW warehouse_inventory_runs AS
SELECT c.run_id,c.hero_id,c.b->>'initial_snapshot_id' AS initial_snapshot_id,s.streams,
    s.streams->>'R07'='true' AND (c.b->>'combat_use_count')::bigint=count(u.use_id) FILTER(WHERE context='combat')
    AND (c.b->>'exploration_use_count')::bigint=count(u.use_id) FILTER(WHERE context='exploration')
    AND (c.b->>'use_count')::bigint=count(u.use_id) AS uses_verified,
    count(u.use_id) AS uses
FROM warehouse_detail_closures c JOIN warehouse_detail_status s USING(run_id,scope_id)
LEFT JOIN warehouse_debits u USING(run_id,hero_id)
WHERE c.event='R13' GROUP BY c.run_id,c.hero_id,c.b,s.streams;

-- Occupancy is measured after every operation, not in the middle of swapping
-- two hands. An empty snapshot and a missing snapshot have different meanings.
CREATE VIEW warehouse_initial_gear AS
SELECT i.run_id,i.hero_id,i.streams,d.b->'slots' AS slots
FROM warehouse_inventory_runs i JOIN warehouse_details d USING(run_id,hero_id)
WHERE d.event='R08' AND d.b->>'snapshot_id'=i.initial_snapshot_id AND d.b->>'complete'='true'
    AND jsonb_array_length(d.b->'allowed_slots')>0
    AND jsonb_array_length(d.b->'allowed_slots')=jsonb_array_length(d.b->'slots')
    AND jsonb_array_length(d.b->'allowed_slots')=(
        SELECT count(DISTINCT slot->>'slot') FROM jsonb_array_elements(d.b->'slots') slot
        WHERE (d.b->'allowed_slots') ? (slot->>'slot'));

CREATE VIEW warehouse_gear_operations AS
SELECT i.hero_id,i.run_id,0 AS seq,'initial' AS change,NULL::text AS item_id,
    (SELECT count(*) FROM jsonb_array_elements(i.slots) a WHERE a ? 'instance_id') AS delta,
    false AS replaced,EXISTS(SELECT FROM jsonb_array_elements(i.slots) a WHERE a ? 'instance_id'
        AND a->>'is_weapon' IS DISTINCT FROM 'false') AS armed
FROM warehouse_initial_gear i
UNION ALL
SELECT d.hero_id,d.run_id,d.seq,d.b->>'change',d.b->>'item_id',
    count(*) FILTER(WHERE slot ? 'after_id')-count(*) FILTER(WHERE slot ? 'before_id'),
    bool_or(slot ? 'after_id' AND slot ? 'before_id'),d.b->>'change'='equipped' AND d.b->>'is_weapon' IS DISTINCT FROM 'false'
FROM warehouse_details d JOIN warehouse_initial_gear i USING(run_id,hero_id)
CROSS JOIN LATERAL jsonb_array_elements(d.b->'slots') slot
WHERE d.event='R06' AND i.streams->>'R06'='true' AND slot->>'before_id' IS DISTINCT FROM slot->>'after_id'
GROUP BY d.hero_id,d.run_id,d.seq,d.b;

CREATE VIEW warehouse_gear_statistics AS
WITH operations AS (
    SELECT *,sum(delta) OVER(PARTITION BY run_id,hero_id ORDER BY seq) AS occupied FROM warehouse_gear_operations
), slots AS (
    SELECT d.hero_id,count(DISTINCT slot->>'code') AS slots_used
    FROM warehouse_details d JOIN operations o USING(hero_id,run_id,seq)
    CROSS JOIN LATERAL jsonb_array_elements(d.b->'slots') slot
    WHERE d.event='R06' AND slot ? 'after_id' GROUP BY d.hero_id
)
SELECT hero_id,count(*) FILTER(WHERE change='equipped') AS equipment_changes,
    count(*) FILTER(WHERE replaced AND change='equipped') AS equipment_replacements,
    count(*) FILTER(WHERE change='unequipped') AS items_unequipped,max(slots_used) AS slots_used,
    count(DISTINCT item_id) FILTER(WHERE change='equipped') AS distinct_equipped_items,max(occupied) AS full_loadout
FROM operations LEFT JOIN slots USING(hero_id) GROUP BY hero_id;
CREATE VIEW warehouse_weapon_wins AS
SELECT hero_id,slot->>'definition_id' AS weapon,count(DISTINCT run_id) AS wins_by_weapon
FROM warehouse_initial_gear i JOIN warehouse_detail_runs r USING(run_id,hero_id)
CROSS JOIN LATERAL jsonb_array_elements(i.slots) slot
WHERE r.won AND slot->>'is_weapon'='true' GROUP BY hero_id,slot->>'definition_id';
CREATE VIEW warehouse_unarmed AS
SELECT hero_id,count(*) AS unarmed_wins FROM warehouse_initial_gear i JOIN warehouse_detail_runs r USING(run_id,hero_id)
WHERE r.won AND i.streams->>'R06'='true' AND NOT EXISTS (
    SELECT FROM warehouse_gear_operations o WHERE o.run_id=i.run_id AND o.hero_id=i.hero_id AND o.armed)
GROUP BY hero_id;
