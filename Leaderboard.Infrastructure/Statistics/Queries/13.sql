WITH reward_runs AS (
    SELECT dungeon_id::text AS run_id FROM warehouse_hero_runs
    WHERE hero_id=@hero AND status IN ('complete','incomplete')
    UNION
    SELECT run_id FROM warehouse_details WHERE hero_id=@hero AND event IN ('R02','R13')
), claims AS (
    SELECT b->>'status' AS status,
        rank() OVER (PARTITION BY run_id,b->>'chest_id' ORDER BY (b->>'revision')::bigint DESC) AS recency,
        count(*) OVER (PARTITION BY run_id,b->>'chest_id',b->>'revision') AS copies
    FROM warehouse_details WHERE hero_id=@hero AND event='R04'
), gaps AS (
    -- Reward can record a new grant before its revised R13 reaches the warehouse.
    SELECT EXISTS (
        SELECT FROM reward_runs r LEFT JOIN warehouse_detail_status s ON s.run_id=r.run_id AND s.scope_id=@hero
        WHERE s.streams->>'R02' IS DISTINCT FROM 'true'
    ) OR count(*)<>(
        SELECT count(*) FROM warehouse_details
        WHERE event='R02' AND hero_id=@hero AND b->>'acquisition_kind'='loot'
    ) AS grants,
        count(*) FILTER(WHERE source IS NULL)>0 AS sources,
        count(*) FILTER(WHERE distribution IS NULL)>0 AS distributions,
        count(*) FILTER(WHERE rarity IS NULL)>0 AS rarities,
        count(*) FILTER(WHERE category IS NULL)>0 AS categories,
        EXISTS (SELECT FROM claims WHERE recency=1 AND copies>1) AS conflicting_claim,
        (SELECT count(*) FROM claims WHERE recency=1 AND status='claimed') AS claimed
    FROM warehouse_grant_lines WHERE hero_id=@hero
), readings(metric_key,label,value) AS (
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_loot_statistics t
    CROSS JOIN LATERAL (VALUES
        ('rewards_earned', t.rewards_earned::text),
        ('items_received', t.items_received::text),
        ('distinct_items', t.distinct_items::text),
        ('boss_loot', t.boss_loot::text),
        ('monster_loot', t.monster_loot::text),
        ('unique_party_loot', t.unique_party_loot::text),
        ('rare_or_better', t.rare_or_better::text),
        ('epic_or_better', t.epic_or_better::text),
        ('legendary_items', t.legendary_items::text),
        ('distinct_legendaries', t.distinct_legendaries::text),
        ('best_loot_run', t.best_loot_run::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.metric_key, replace(v.dimension, '_', ' '), v.value
    FROM warehouse_loot_breakdown t
    CROSS JOIN LATERAL (VALUES
        ('rewards_by_source', t.source, t.rewards_by_source::text),
        ('loot_by_rarity', t.rarity, t.loot_by_rarity::text),
        ('items_by_category', t.category, t.items_by_category::text)
    ) v(metric_key,dimension,value)
    WHERE t.hero_id=@hero AND v.dimension IS NOT NULL
    UNION ALL
    SELECT v.metric_key, NULL::text, v.value
    FROM warehouse_claim_statistics t
    CROSS JOIN LATERAL (VALUES
        ('chest_claims', t.chest_claims::text),
        ('loot_pending_capacity', t.loot_pending_capacity::text)
    ) v(metric_key,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 'item_collection_rate', format('v%s · %s/%s', t.version, t.obtained, t.available), t.item_collection_rate::text
    FROM warehouse_item_collection t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT metric_key,label,value,(CASE
        WHEN metric_key='loot_pending_capacity' THEN conflicting_claim
        WHEN metric_key='chest_claims' THEN conflicting_claim OR value::bigint<claimed
        WHEN metric_key IN ('rewards_by_source','boss_loot','monster_loot') THEN grants OR sources
        WHEN metric_key='unique_party_loot' THEN grants OR distributions
        WHEN metric_key IN ('loot_by_rarity','rare_or_better','epic_or_better','legendary_items','distinct_legendaries') THEN grants OR rarities
        WHEN metric_key='items_by_category' THEN grants OR categories
        ELSE grants END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT metric_key,label,value,partial FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (metric_key IN ('chest_claims','boss_loot','monster_loot','unique_party_loot','rare_or_better','epic_or_better','legendary_items','distinct_legendaries','loot_pending_capacity','item_collection_rate')))
ORDER BY 1,2
