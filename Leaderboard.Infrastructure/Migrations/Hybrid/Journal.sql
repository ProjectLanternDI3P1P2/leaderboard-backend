-- Return the grant's original version and its evidence. A missing measurement
-- is different from a verified zero and never grants an achievement.
CREATE FUNCTION warehouse_achievement_journal(owner_id text, owner_scope text, known_class text DEFAULT NULL)
RETURNS TABLE (
    achievement_id text, version int, label text, stat_key text, target bigint, value bigint,
    complete boolean, granted_at timestamptz, retired boolean, unlock_rate double precision,
    scope text, hero_class text, label_en text, condition_fr text, condition_en text, class_progress text[]
) LANGUAGE sql STABLE AS $$
WITH hero AS (
    SELECT h.hero_id,h.hero_class_id FROM warehouse_hero_rankings h
    JOIN warehouse_state s ON s.active_generation_id=h.generation_id
    WHERE $2='hero' AND h.hero_id=$1
), published AS MATERIALIZED (
    SELECT a.achievement_id,a.version,a.value,a.complete,a.achievement_unlocked_at,a.retired,
           a.achievement_unlock_rate,NULL::text[] AS class_progress
    FROM warehouse_ranking_achievements a JOIN hero USING(hero_id)
    JOIN warehouse_ranking_rules rule USING(achievement_id,version)
    WHERE a.achievement_unlocked_at IS NOT NULL OR rule.retired_at IS DISTINCT FROM 'epoch'::timestamptz
    UNION ALL
    SELECT coalesce(e.achievement_id,g.achievement_id),coalesce(g.rule_version,e.version),
           coalesce(g.observed_value,e.measured_value),g.player_id IS NOT NULL OR e.measured_value IS NOT NULL,
           g.first_granted_at,e.player_id IS NULL,a.achievement_unlock_rate,coalesce(g.class_progress,e.class_progress)
    FROM (SELECT * FROM warehouse_player_evaluations WHERE player_id=$1) e
    FULL JOIN (SELECT * FROM warehouse_player_grants WHERE player_id=$1) g USING(player_id,achievement_id)
    CROSS JOIN warehouse_state s
    LEFT JOIN warehouse_ranking_achievement_rates a ON a.cohort_id=s.active_generation_id
        AND a.achievement_id=e.achievement_id AND a.version=e.version
        AND (g.rule_version IS NULL OR g.rule_version=e.version)
    WHERE $2='player'
), items AS (
    SELECT * FROM published
    UNION ALL
    SELECT r.achievement_id,r.version,NULL::bigint,false,NULL::timestamptz,false,NULL::double precision,
           CASE WHEN r.unit='classes' THEN '{}'::text[] END
    FROM warehouse_ranking_rules r
    WHERE r.scope=$2 AND (r.hero_class IS NULL OR r.hero_class=coalesce(
            (SELECT hero_class_id FROM hero WHERE hero_class_id IN ('warrior','mage','shaman')), $3))
        AND r.active_from<=CURRENT_TIMESTAMP AND (r.retired_at IS NULL OR r.retired_at>CURRENT_TIMESTAMP)
        AND NOT EXISTS (SELECT FROM published a WHERE a.achievement_id=r.achievement_id)
)
SELECT r.achievement_id,r.version,r.label,r.stat_key,r.target,i.value,i.complete,
       i.achievement_unlocked_at,i.retired,i.achievement_unlock_rate,
       r.scope,r.hero_class,t.label_en,t.condition_fr,t.condition_en,i.class_progress
FROM items i JOIN warehouse_ranking_rules r USING(achievement_id,version)
LEFT JOIN warehouse_achievement_text t USING(achievement_id,version)
WHERE r.scope=$2;
$$;
