-- Use the next effective date as the end of an open release, even when the
-- broker delivered both revisions in reverse order. A conflict closes the
-- preceding period but cannot provide its own denominator.
CREATE VIEW warehouse_catalogues AS
WITH publications AS (
    SELECT event,b->>'version' AS version,(b->>'valid_from')::timestamptz AS valid_from,
           (b->>'valid_to')::timestamptz AS valid_to,b
    FROM warehouse_context_events WHERE event IN ('C11','R09') GROUP BY event,b
), ranked AS (
    SELECT *,count(*) OVER(PARTITION BY event,version) AS versions,
           count(*) OVER(PARTITION BY event,valid_from) AS simultaneous,
           lead(valid_from) OVER(PARTITION BY event ORDER BY valid_from) AS next_release
    FROM publications
)
SELECT event,version,valid_from,least(valid_to,next_release) AS valid_to,b
FROM ranked WHERE versions=1 AND simultaneous=1;

CREATE VIEW warehouse_bestiary_collection AS
WITH monsters AS (
    SELECT c.version,c.valid_from,c.valid_to,m->>'monster_type_id' AS type_id
    FROM warehouse_catalogues c CROSS JOIN LATERAL jsonb_array_elements(c.b->'monsters') m
    WHERE c.event='C11' AND m->>'accessible'='true'
), discoveries AS (
    SELECT hero_id,monster_type,min(ended_at) AS discovered FROM warehouse_ranking_monsters
    WHERE killed GROUP BY hero_id,monster_type
)
SELECT h.hero_id,m.version,m.valid_from,m.valid_to,count(*) AS available,
    count(d.discovered) AS defeated,count(d.discovered)::numeric/count(*) AS bestiary_completion
FROM warehouse_hero_rankings h JOIN warehouse_state s ON s.active_generation_id=h.generation_id
JOIN monsters m ON h.first_seen_at<coalesce(m.valid_to,'infinity') AND m.valid_from<=s.consolidated_until
LEFT JOIN discoveries d ON d.hero_id=h.hero_id AND d.monster_type=m.type_id
    AND d.discovered<coalesce(m.valid_to,'infinity')
GROUP BY h.hero_id,m.version,m.valid_from,m.valid_to;

CREATE VIEW warehouse_item_definitions AS
SELECT c.version,c.valid_from,c.valid_to,i->>'item_definition_id' AS item_id,
    i->'class_codes' AS classes,i->>'accessible'='true' AS accessible,
    i->>'rarity' AS rarity,(i->>'rarity_order')::int AS rarity_order
FROM warehouse_catalogues c CROSS JOIN LATERAL jsonb_array_elements(c.b->'items') i WHERE c.event='R09';

CREATE VIEW warehouse_item_collection AS
WITH classes AS (
    SELECT hero_id,min(lower(b->>'class_code')) AS code,count(DISTINCT lower(b->>'class_code')) AS variants FROM warehouse_details
    WHERE event='R08' AND b->>'complete'='true' AND b ? 'class_code'
    GROUP BY hero_id
), discoveries AS (
    SELECT l.hero_id,l.item_id,min((d.b->>'occurred_at')::timestamptz) AS discovered
    FROM warehouse_grant_lines l JOIN warehouse_details d
      ON d.event='R02' AND d.b->>'grant_line_id'=l.line_id GROUP BY l.hero_id,l.item_id
)
SELECT h.hero_id,i.version,i.valid_from,i.valid_to,count(*) AS available,
    count(d.discovered) AS obtained,count(d.discovered)::numeric/count(*) AS item_collection_rate
FROM warehouse_hero_rankings h JOIN warehouse_state s ON s.active_generation_id=h.generation_id
LEFT JOIN classes c ON c.hero_id=h.hero_id
JOIN warehouse_item_definitions i ON i.accessible AND i.valid_from<=s.consolidated_until
    AND h.first_seen_at<coalesce(i.valid_to,'infinity')
    AND (i.classes='[]'::jsonb OR i.classes ? lower(coalesce(c.code,h.hero_class_id)))
LEFT JOIN discoveries d ON d.hero_id=h.hero_id AND d.item_id=i.item_id
    AND d.discovered<coalesce(i.valid_to,'infinity')
-- Legacy profiles only have a UUID. Without a known class the denominator is incomplete.
WHERE coalesce(c.variants,0)<=1 AND lower(coalesce(c.code,h.hero_class_id)) IN ('mage','shaman','warrior')
GROUP BY h.hero_id,i.version,i.valid_from,i.valid_to;

-- A later reclassification must not change the rarity of equipment worn before it.
CREATE VIEW warehouse_gear_rarity AS
WITH worn AS (
    SELECT hero_id,b->>'catalog_version' AS version,slot->>'definition_id' AS item_id
    FROM warehouse_details CROSS JOIN LATERAL jsonb_array_elements(b->'slots') slot
    WHERE event='R08' AND b->>'complete'='true' AND slot ? 'instance_id'
    UNION
    SELECT hero_id,b->>'catalog_version',b->>'item_id'
    FROM warehouse_details WHERE event='R06' AND b->>'change'='equipped' AND EXISTS (
        SELECT FROM jsonb_array_elements(b->'slots') slot WHERE slot->>'after_id'=b->>'item_instance_id'
        AND slot->>'before_id' IS DISTINCT FROM slot->>'after_id')
)
SELECT DISTINCT ON (hero_id) hero_id,i.rarity AS best_gear_rarity,i.rarity_order,i.version
FROM worn w JOIN warehouse_item_definitions i USING(version,item_id)
ORDER BY hero_id,i.rarity_order DESC,i.valid_from DESC,i.item_id;
