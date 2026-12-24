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
), readings(number,label,value) AS (
    SELECT v.number, NULL::text, v.value
    FROM warehouse_loot_statistics t
    CROSS JOIN LATERAL (VALUES
        (252, t.rewards_earned::text),
        (253, t.items_received::text),
        (254, t.distinct_items::text),
        (257, t.boss_loot::text),
        (258, t.monster_loot::text),
        (259, t.unique_party_loot::text),
        (261, t.rare_or_better::text),
        (262, t.epic_or_better::text),
        (263, t.legendary_items::text),
        (264, t.distinct_legendaries::text),
        (266, t.best_loot_run::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT v.number, replace(v.dimension, '_', ' '), v.value
    FROM warehouse_loot_breakdown t
    CROSS JOIN LATERAL (VALUES
        (255, t.source, t.rewards_by_source::text),
        (260, t.rarity, t.loot_by_rarity::text),
        (265, t.category, t.items_by_category::text)
    ) v(number,dimension,value)
    WHERE t.hero_id=@hero AND v.dimension IS NOT NULL
    UNION ALL
    SELECT v.number, NULL::text, v.value
    FROM warehouse_claim_statistics t
    CROSS JOIN LATERAL (VALUES
        (256, t.chest_claims::text),
        (267, t.loot_pending_capacity::text)
    ) v(number,value)
    WHERE t.hero_id=@hero
    UNION ALL
    SELECT 268, format('v%s · %s/%s', t.version, t.obtained, t.available), t.item_collection_rate::text
    FROM warehouse_item_collection t
    WHERE t.hero_id=@hero
), assessed AS (
    SELECT number,label,value,(CASE
        WHEN number=267 THEN conflicting_claim
        WHEN number=256 THEN conflicting_claim OR value::bigint<claimed
        WHEN number IN (255,257,258) THEN grants OR sources
        WHEN number=259 THEN grants OR distributions
        WHEN number BETWEEN 260 AND 264 THEN grants OR rarities
        WHEN number=265 THEN grants OR categories
        ELSE grants END) AS partial
    FROM readings CROSS JOIN gaps
)
SELECT number,label,value,partial FROM assessed
WHERE value IS NOT NULL
    AND NOT (partial AND value::numeric=0 AND (number IN (256,257,258,259,261,262,263,264,267,268)))
ORDER BY 1,2
