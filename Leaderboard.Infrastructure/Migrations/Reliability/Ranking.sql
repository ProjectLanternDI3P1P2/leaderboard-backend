-- Reconcile in both directions. A missing pair of D04/C05 is visible in D14.
CREATE VIEW warehouse_score_coverage AS
WITH closures AS MATERIALIZED (
    SELECT run_id,closed,b FROM warehouse_detail_closures WHERE event='D14'
), fights AS MATERIALIZED (
    SELECT run_id,combat_id,hero_id,ended_at,confirmed FROM warehouse_ranking_fighters
)
SELECT hero_id,ended_at AS at,confirmed FROM fights
UNION ALL
SELECT f.hero_id,(f.evidence->'result'->>'endedAt')::timestamptz,false
FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
WHERE f.action_type='combat.combat-completed' AND NOT EXISTS (
    SELECT FROM combat_acceptances a WHERE a.acceptance_id::text=f.evidence->>'dungeonAcceptanceId'
        AND a.hero_id::text=f.hero_id AND published)
UNION ALL
SELECT r.hero_id,r.run_ended_at,coalesce(c.closed AND c.b->>'is_simulated' IS DISTINCT FROM 'true'
    AND (NOT c.b ? 'terminal_message_id' OR c.b->>'terminal_message_id'=r.end_message_id)
    AND (NOT c.b ? 'coverage_id' OR EXISTS (
        SELECT FROM warehouse_action_facts z JOIN warehouse_state s ON s.history_generation_id=z.generation_id
        WHERE z.message_id::text=r.end_message_id AND z.evidence->>'coverageId'=c.b->>'coverage_id'))
    AND jsonb_array_length(c.b->'expected_combat_ids')=(
        SELECT count(DISTINCT f.combat_id) FROM fights f WHERE f.run_id=r.dungeon_id)
    AND NOT EXISTS (SELECT FROM fights f WHERE f.run_id=r.dungeon_id
        AND (NOT f.confirmed OR NOT c.b->'expected_combat_ids' ? f.combat_id::text)),false)
FROM warehouse_hero_runs r LEFT JOIN closures c ON c.run_id=r.dungeon_id::text
WHERE r.status='complete';

CREATE OR REPLACE FUNCTION warehouse_ranking_capture(g uuid, cutoff timestamptz, observed timestamptz, rules text, covered boolean)
RETURNS void LANGUAGE plpgsql SET timezone='UTC' AS $$
BEGIN
    CREATE TEMP TABLE score_rows ON COMMIT DROP AS
    WITH amounts AS (
        SELECT kind,date_trunc(unit,at) AS start_at,span,c.hero_id,
            sum(xp)::bigint AS xp,sum(wins)::bigint AS wins,sum(runs)::bigint AS runs,max(at) AS activity,
            sum(bosses)::bigint AS bosses,sum(minis)::bigint AS minis
        FROM warehouse_ranking_contributions c
        CROSS JOIN (VALUES ('week','week',interval '7 days'),('season','quarter',interval '3 months')) p(kind,unit,span)
        WHERE at<=cutoff GROUP BY kind,date_trunc(unit,at),span,c.hero_id
    ), totals AS (
        SELECT a.kind,a.start_at,a.start_at+a.span AS end_at,a.hero_id,
            a.xp*coalesce(p.xp_weight,w.xp_weight)+a.wins*coalesce(p.win_weight,w.win_weight)
            +a.bosses*coalesce(p.boss_weight,w.boss_weight)+a.minis*coalesce(p.mini_weight,w.mini_weight) AS score,
            a.xp,a.wins,a.runs,a.activity,e.level AS frozen_level,e.class_code AS frozen_class
        FROM amounts a CROSS JOIN warehouse_ranking_weights w
        LEFT JOIN warehouse_ranking_latest p ON p.kind=a.kind AND p.start_at=a.start_at AND p.final
        LEFT JOIN warehouse_ranking_entries e ON e.snapshot_id=p.snapshot_id AND e.hero_id=a.hero_id
        WHERE (w.supported OR p.final) AND (a.runs>0 OR a.xp>0 OR a.bosses+a.minis>0)
        UNION ALL
        SELECT 'all-time','epoch'::timestamptz,'infinity'::timestamptz,h.hero_id,h.score,h.total_xp,
            coalesce(d.dungeons_completed,0),coalesce(d.games_completed,0),h.last_activity_at,NULL,NULL
        FROM warehouse_hero_rankings h LEFT JOIN warehouse_hero_dungeon_statistics d USING(generation_id,hero_id)
        WHERE h.generation_id=g AND (h.total_xp>0 OR h.score>0)
    )
    SELECT kind||':'||start_at::date AS period_id,t.kind,t.start_at,t.end_at,t.hero_id,t.score,t.xp,t.wins,t.runs,t.activity,
        coalesce(t.frozen_level,h.level) AS level,
        coalesce(t.frozen_class,CASE WHEN h.hero_class_id IN ('warrior','shaman','mage') THEN h.hero_class_id ELSE 'unknown' END) AS class_code
    FROM totals t JOIN warehouse_hero_rankings h ON h.generation_id=g AND h.hero_id=t.hero_id;

    WITH fingerprints AS (
        SELECT period_id,kind,start_at,end_at,md5(string_agg(md5(r::text),'' ORDER BY hero_id)) AS fingerprint
        FROM score_rows r GROUP BY period_id,kind,start_at,end_at
    ), candidates AS (
        SELECT * FROM fingerprints
        UNION ALL
        SELECT l.period_id,l.kind,l.start_at,l.end_at,'empty' FROM warehouse_ranking_latest l
        WHERE NOT EXISTS (SELECT FROM fingerprints f WHERE l.period_id=f.period_id)
    )
    , receipts AS MATERIALIZED (
        SELECT at, confirmed FROM warehouse_score_coverage
    ), assessed AS (
        SELECT c.*,CASE WHEN c.kind='all-time' THEN covered ELSE coalesce(
            (SELECT bool_and(confirmed) FROM receipts r WHERE r.at>=c.start_at AND r.at<c.end_at),false)
            END AS verified
        FROM candidates c
    )
    INSERT INTO warehouse_ranking_periods(generation_id,period_id,kind,start_at,end_at,cutoff_at,captured_at,rule_version,revision,final,complete,population_hash,
        xp_weight,win_weight,boss_weight,mini_weight)
    SELECT g,c.period_id,c.kind,c.start_at,c.end_at,cutoff,observed,CASE WHEN l.final THEN l.rule_version ELSE rules END,
        coalesce(l.revision,0)+1,c.end_at<=cutoff,c.verified,c.fingerprint,
        CASE WHEN l.final THEN l.xp_weight ELSE w.xp_weight END,CASE WHEN l.final THEN l.win_weight ELSE w.win_weight END,
        CASE WHEN l.final THEN l.boss_weight ELSE w.boss_weight END,CASE WHEN l.final THEN l.mini_weight ELSE w.mini_weight END
    FROM assessed c LEFT JOIN warehouse_ranking_latest l USING(period_id) CROSS JOIN warehouse_ranking_weights w
    WHERE l.snapshot_id IS NULL OR l.population_hash<>c.fingerprint OR (c.end_at<=cutoff)<>l.final
        OR (NOT l.final AND l.rule_version<>rules) OR l.complete<>c.verified OR (c.kind='all-time' AND l.cutoff_at::date<>cutoff::date);

    INSERT INTO warehouse_ranking_entries(snapshot_id,hero_id,class_code,score,xp,wins,runs,level,last_activity)
    SELECT p.snapshot_id,r.hero_id,r.class_code,r.score,r.xp,r.wins,r.runs,r.level,r.activity
    FROM warehouse_ranking_periods p JOIN score_rows r USING(period_id) WHERE p.generation_id=g;
    DROP TABLE score_rows;
END $$;

CREATE VIEW warehouse_rank_records AS
SELECT DISTINCT ON (hero_id,scope,sort_key,rule_version,kind)
    hero_id,scope,sort_key,rule_version,kind,rank AS best_rank,cutoff_at AS achieved_at,period_id
FROM warehouse_ranking_snapshots s
WHERE complete AND (kind='all-time' OR (final AND EXISTS (
    SELECT FROM warehouse_ranking_latest l WHERE l.snapshot_id=s.snapshot_id)))
ORDER BY hero_id,scope,sort_key,rule_version,kind,rank,cutoff_at,snapshot_id;

CREATE VIEW warehouse_difficulty_records AS
SELECT hero_id,run_difficulty,min(run_duration) AS fastest_win
FROM warehouse_ranking_run_context WHERE status='complete' AND win AND run_difficulty IS NOT NULL
GROUP BY hero_id,run_difficulty;

CREATE VIEW warehouse_encounter_records AS
SELECT f.hero_id,d.b->>'encounter_type' AS encounter_type,min(f.turns) AS fewest_turns
FROM warehouse_ranking_fighters f JOIN warehouse_details d ON d.scope_id=f.combat_id::text AND d.run_id=f.run_id::text
WHERE f.credited AND d.event='C01' AND d.b ? 'encounter_type' GROUP BY f.hero_id,d.b->>'encounter_type';
