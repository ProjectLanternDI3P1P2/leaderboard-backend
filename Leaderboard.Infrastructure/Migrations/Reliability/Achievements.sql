-- Historic definitions and awards stay immutable. Opt-in bounded rules count
-- only runs started on or after the configured activation date.
ALTER TABLE warehouse_ranking_rules DROP CONSTRAINT warehouse_ranking_rules_retroactive_check;
ALTER TABLE warehouse_ranking_rules ADD CONSTRAINT supported_achievement_window
    CHECK(retroactive OR (active_from>'epoch' AND stat_key IN ('dungeons_completed','games_completed')));
CREATE VIEW warehouse_grants_for_review AS
SELECT g.hero_id,g.achievement_id,g.rule_version,g.first_granted_at,g.observed_value,
       e.measured_value,e.coverage_status,e.as_of
FROM warehouse_ranking_grants g JOIN warehouse_ranking_rules r ON r.achievement_id=g.achievement_id AND r.version=g.rule_version
JOIN warehouse_ranking_evaluations e ON e.hero_id=g.hero_id AND e.achievement_id=g.achievement_id
    AND e.version=g.rule_version AND e.superseded_by IS NULL
WHERE NOT e.complete OR e.measured_value<r.target;

CREATE OR REPLACE FUNCTION warehouse_ranking_evaluate(g uuid, cutoff timestamptz, observed timestamptz)
RETURNS void LANGUAGE plpgsql SET jit=off AS $$
BEGIN
    -- Keep only state transitions in the per-hero journal. A new publication
    -- freezes its own denominator, including heroes who unlocked nothing.
    CREATE TEMP TABLE evaluation_batch ON COMMIT DROP AS
    WITH terminal AS MATERIALIZED (
        SELECT DISTINCT message_id::text AS end_id,evidence FROM warehouse_action_facts f
        JOIN warehouse_state s ON s.history_generation_id=f.generation_id
        WHERE f.action_type='dungeon.dungeon-run-ended' AND f.evidence->>'complete'='true'
    ), verified AS (
        SELECT hero_id,count(*) FILTER(WHERE all_won AND party_size>1 AND
            jsonb_array_length(evidence->'evidence')=party_size AND NOT EXISTS
            (SELECT FROM jsonb_array_elements(evidence->'evidence') e WHERE e->>'finalState'<>'standing')) AS all_home,
            bool_and(end_id IS NOT NULL AND jsonb_array_length(evidence->'evidence')=party_size) AS has_evidence
        FROM warehouse_hero_runs LEFT JOIN terminal ON end_message_id=end_id WHERE status='complete' GROUP BY hero_id
    ), podiums AS (
        SELECT s.hero_id,count(*) FILTER(WHERE rank<=3 AND population>=3) AS podiums
        FROM warehouse_ranking_snapshots s JOIN warehouse_ranking_latest p USING(snapshot_id)
        WHERE s.scope='global' AND s.kind='season' AND s.final AND s.complete AND s.sort_key='score' GROUP BY s.hero_id
    ), measures AS MATERIALIZED (
        SELECT h.hero_id,h.total_xp,h.level,a.dungeons_started,r.dungeons_completed,r.games_completed,
               x.max_levels_per_award,r.best_run_xp,
               CASE WHEN a.disputed_runs+a.runs_awaiting_result=0 THEN r.best_win_streak END AS best_win_streak,
               CASE WHEN a.disputed_runs+a.runs_awaiting_result=0 THEN r.recovery_wins END AS recovery_wins,
               r.solo_wins,r.party_wins,CASE WHEN v.has_evidence THEN v.all_home END AS full_party_wins,
               CASE WHEN v.has_evidence THEN d.last_survivor_wins END AS last_survivor_wins,
               t.winning_teammates,t.wins_with_same_teammate,b.hosted_wins,d.highest_difficulty_won,d.above_level_wins,
               CASE WHEN c.complete THEN c.bosses_killed END AS bosses_killed,
               CASE WHEN c.complete THEN c.secondary_bosses_killed END AS secondary_bosses_killed,
               CASE WHEN c.complete THEN m.monster_types_defeated END AS monster_types_defeated,
               CASE WHEN c.complete THEN c.one_hp_wins END AS one_hp_wins,p.podiums AS podium_finishes
        FROM warehouse_hero_rankings h LEFT JOIN warehouse_run_starts a USING(hero_id)
        LEFT JOIN warehouse_run_statistics r USING(hero_id) LEFT JOIN verified v USING(hero_id)
        LEFT JOIN warehouse_xp_statistics x USING(hero_id) LEFT JOIN warehouse_teammate_statistics t USING(hero_id)
        LEFT JOIN warehouse_host_statistics b USING(hero_id) LEFT JOIN warehouse_ranking_difficulty_statistics d USING(hero_id)
        LEFT JOIN warehouse_ranking_combat_statistics c USING(hero_id) LEFT JOIN warehouse_ranking_monster_statistics m USING(hero_id)
        LEFT JOIN podiums p USING(hero_id)
        WHERE h.generation_id=g
    )
    SELECT m.hero_id,r.achievement_id,r.version,
        CASE WHEN r.retroactive THEN v.amount ELSE (
            SELECT count(*) FILTER(WHERE r.stat_key='games_completed' OR personal_outcome='victory')
            FROM warehouse_hero_runs x WHERE x.hero_id=m.hero_id AND x.status='complete'
                AND x.started_at>=r.active_from AND x.run_ended_at<=cutoff
        ) END AS amount
    FROM measures m LEFT JOIN warehouse_advanced_progress p USING(hero_id) CROSS JOIN warehouse_ranking_rules r
    CROSS JOIN LATERAL (SELECT ((to_jsonb(m) || coalesce(to_jsonb(p),'{}'::jsonb))->>replace(r.stat_key,'-','_'))::bigint AS amount) v
    WHERE r.active_from<=cutoff AND (r.retired_at IS NULL OR cutoff<r.retired_at)
        AND r.evidence_policy='verified' AND r.required_versions='{1}'::int[];
    UPDATE warehouse_ranking_evaluations e SET superseded_by=g
    WHERE e.superseded_by IS NULL AND NOT EXISTS (
        SELECT FROM evaluation_batch b WHERE (b.hero_id,b.achievement_id,b.version)=(e.hero_id,e.achievement_id,e.version)
        AND b.amount IS NOT DISTINCT FROM e.measured_value);
    INSERT INTO warehouse_ranking_evaluations(cohort_id,hero_id,achievement_id,version,as_of,eligible,measured_value,complete,period_id,coverage_status)
    SELECT g,b.hero_id,b.achievement_id,b.version,cutoff,true,b.amount,b.amount IS NOT NULL,'all-time',
           CASE WHEN b.amount IS NULL THEN 'missing_evidence' ELSE 'verified' END
    FROM evaluation_batch b WHERE NOT EXISTS (SELECT FROM warehouse_ranking_evaluations e
        WHERE (e.hero_id,e.achievement_id)=(b.hero_id,b.achievement_id) AND e.superseded_by IS NULL)
    ON CONFLICT DO NOTHING;
    DROP TABLE evaluation_batch;

    INSERT INTO warehouse_ranking_grants(hero_id,achievement_id,rule_version,first_granted_at,achieved_at,observed_value,evidence_id,generation_id,evidence_revision)
    SELECT e.hero_id,e.achievement_id,e.version,observed,cutoff,e.measured_value,e.evidence_id,g,1
    FROM warehouse_ranking_evaluations e JOIN warehouse_ranking_rules r USING(achievement_id,version)
    WHERE cohort_id=g AND eligible AND complete AND measured_value>=target
    ON CONFLICT DO NOTHING;
    INSERT INTO warehouse_ranking_achievement_rates
    SELECT g,e.achievement_id,e.version,count(*),count(holder.hero_id)::float8/nullif(count(*),0)
    FROM warehouse_ranking_evaluations e LEFT JOIN warehouse_ranking_grants holder
        ON holder.hero_id=e.hero_id AND holder.achievement_id=e.achievement_id AND holder.rule_version=e.version
    WHERE e.eligible AND e.superseded_by IS NULL GROUP BY e.achievement_id,e.version
    ON CONFLICT DO NOTHING;
END $$;

CREATE OR REPLACE VIEW warehouse_ranking_achievements AS
WITH current_rules AS (
    SELECT e.*,s.active_generation_id AS current_cohort FROM warehouse_ranking_evaluations e CROSS JOIN warehouse_state s WHERE e.superseded_by IS NULL
)
SELECT coalesce(e.hero_id,g.hero_id) AS hero_id,r.achievement_id,r.label,r.stat_key,r.version,r.target,
       coalesce(g.observed_value,e.measured_value) AS value,(g.hero_id IS NOT NULL OR e.complete) AS complete,
       g.first_granted_at AS achievement_unlocked_at,e.hero_id IS NULL AS retired,
       a.achievement_unlock_rate,CASE WHEN g.hero_id IS NOT NULL THEN 1.0 WHEN e.complete THEN least(1.0,e.measured_value::numeric/r.target) END AS achievement_progress
FROM current_rules e FULL JOIN warehouse_ranking_grants g ON g.hero_id=e.hero_id AND g.achievement_id=e.achievement_id
JOIN warehouse_ranking_rules r ON r.achievement_id=coalesce(e.achievement_id,g.achievement_id) AND r.version=coalesce(g.rule_version,e.version)
LEFT JOIN warehouse_ranking_achievement_rates a ON a.cohort_id=e.current_cohort AND a.achievement_id=e.achievement_id AND a.version=e.version AND (g.rule_version IS NULL OR g.rule_version=e.version);

-- Rebuild the projections after upgrading an existing deployment.
SELECT warehouse_refresh_evidence();
