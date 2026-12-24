-- UTC calendar weeks (Monday) and quarters. Store only changed populations,
-- a first close, and one all-time observation per UTC day when activity is flat.
CREATE TABLE warehouse_ranking_periods (
    snapshot_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    generation_id uuid NOT NULL, period_id text NOT NULL, kind text NOT NULL,
    start_at timestamptz NOT NULL, end_at timestamptz NOT NULL, cutoff_at timestamptz NOT NULL,
    captured_at timestamptz NOT NULL, rule_version text NOT NULL, revision int NOT NULL,
    final boolean NOT NULL, complete boolean NOT NULL, population_hash text NOT NULL,
    xp_weight bigint NOT NULL,win_weight bigint NOT NULL,boss_weight bigint NOT NULL,mini_weight bigint NOT NULL,
    UNIQUE(period_id,revision)
);
CREATE VIEW warehouse_ranking_latest AS SELECT DISTINCT ON(period_id) * FROM warehouse_ranking_periods ORDER BY period_id,revision DESC;
CREATE TABLE warehouse_ranking_entries (
    snapshot_id bigint REFERENCES warehouse_ranking_periods, hero_id text NOT NULL, class_code text NOT NULL,
    score bigint NOT NULL, xp bigint NOT NULL, wins bigint NOT NULL, runs bigint NOT NULL,
    level int NOT NULL, last_activity timestamptz, PRIMARY KEY(snapshot_id,hero_id)
);
-- One copy of the exact sort inputs. Derive every scope from the same immutable snapshot.
CREATE VIEW warehouse_ranking_snapshots AS
SELECT p.*,e.hero_id,e.class_code,e.score,scope,sort_key,
       row_number() OVER (PARTITION BY p.snapshot_id,scope,sort_key ORDER BY metric DESC NULLS LAST,e.score DESC,e.hero_id COLLATE "C") AS rank,
       count(*) OVER (PARTITION BY p.snapshot_id,scope,sort_key) AS population
FROM warehouse_ranking_periods p JOIN warehouse_ranking_entries e USING(snapshot_id)
CROSS JOIN LATERAL (VALUES ('global'),(e.class_code)) scopes(scope)
CROSS JOIN LATERAL (VALUES ('score',e.score),('total-xp',e.xp),('level',e.level),
    ('win-rate',coalesce(e.wins::numeric/nullif(e.runs,0),0)),('dungeons_completed',e.wins),
    ('last-activity',extract(epoch FROM e.last_activity))) sorts(sort_key,metric);

CREATE VIEW warehouse_ranking_current_periods AS
SELECT l.*,e.hero_id,e.xp AS period_xp,e.score AS period_score,e.wins AS period_wins,e.runs AS period_runs,
       e.wins::float8/nullif(e.runs,0) AS period_win_rate,e.last_activity
FROM warehouse_ranking_latest l JOIN warehouse_ranking_entries e USING(snapshot_id) JOIN warehouse_state s ON
   l.start_at<=s.consolidated_until AND s.consolidated_until<l.end_at;

CREATE VIEW warehouse_ranking_contributions AS
SELECT f.hero_id,coalesce(x.credited_at,f.occurred_at) AS at,x.run_id,x.session_id,
       f.value::bigint AS xp,0 AS wins,0 AS runs,0::bigint AS bosses,0::bigint AS minis
FROM warehouse_active_facts f LEFT JOIN hero_xp_awards x ON x.id=f.award_id AND x.hero_id::text=f.hero_id
WHERE f.action_type='progression.xp-awarded' AND (x.id IS NULL OR x.credited_at IS NOT NULL)
UNION ALL
SELECT hero_id,run_ended_at,dungeon_id,game_session_id,0,(personal_outcome='victory')::int,1,0,0
FROM warehouse_hero_runs WHERE status='complete'
UNION ALL
SELECT hero_id,ended_at,run_id,session_id,0,0,0,bosses_killed,secondary_bosses_killed FROM warehouse_ranking_kills;

CREATE VIEW warehouse_ranking_weights AS
SELECT coalesce(sum(weight) FILTER(WHERE key='total-xp'),0) AS xp_weight,
       coalesce(sum(weight) FILTER(WHERE key='dungeons_completed'),0) AS win_weight,
       coalesce(sum(weight) FILTER(WHERE key='bosses_killed'),0) AS boss_weight,
       coalesce(sum(weight) FILTER(WHERE key='secondary_bosses_killed'),0) AS mini_weight,
       coalesce(bool_and(key IN ('total-xp','dungeons_completed','bosses_killed','secondary_bosses_killed') OR weight=0),true) AS supported
FROM warehouse_score_rules w JOIN warehouse_state s ON s.active_generation_id=w.generation_id;
CREATE VIEW warehouse_ranking_run_scores AS
SELECT r.hero_id,sum(c.xp*xp_weight+c.wins*win_weight+c.bosses*boss_weight+c.minis*mini_weight)
    /nullif(sum(c.runs),0) AS score_per_run
FROM warehouse_ranking_contributions c JOIN warehouse_hero_runs r ON (r.hero_id,r.dungeon_id,r.game_session_id)=(c.hero_id,c.run_id,c.session_id)
CROSS JOIN warehouse_ranking_weights WHERE r.status='complete' AND supported GROUP BY r.hero_id;

CREATE FUNCTION warehouse_ranking_capture(g uuid, cutoff timestamptz, observed timestamptz, rules text, covered boolean)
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
        SELECT ended_at AS at,confirmed FROM warehouse_ranking_fighters
        UNION ALL
        SELECT (f.evidence->'result'->>'endedAt')::timestamptz,false
        FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
        WHERE f.action_type='combat.combat-completed' AND NOT EXISTS (
            SELECT FROM combat_acceptances a WHERE a.acceptance_id::text=f.evidence->>'dungeonAcceptanceId'
                AND a.hero_id::text=f.hero_id AND published)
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

CREATE VIEW warehouse_ranking_trends AS
WITH positioned AS (
    SELECT s.*,lag(rank) OVER timeline AS prior_rank,lag(revision) OVER timeline AS prior_revision
    FROM warehouse_ranking_snapshots s WINDOW timeline AS (PARTITION BY hero_id,scope,sort_key,period_id,rule_version ORDER BY revision)
)
SELECT *, CASE WHEN prior_revision=revision-1 THEN prior_rank-rank END AS rank_delta FROM positioned;

CREATE VIEW warehouse_ranking_honours AS
WITH daily AS (
    SELECT DISTINCT ON(hero_id,scope,sort_key,rule_version,(cutoff_at AT TIME ZONE 'UTC')::date) *
    FROM warehouse_ranking_snapshots WHERE kind='all-time'
    ORDER BY hero_id,scope,sort_key,rule_version,(cutoff_at AT TIME ZONE 'UTC')::date,revision DESC
), weekly AS (
    SELECT *,lag(rank) OVER timeline-rank AS gain,lag(end_at) OVER timeline AS previous_end
    FROM warehouse_ranking_snapshots WHERE snapshot_id IN (SELECT snapshot_id FROM warehouse_ranking_latest)
    AND final AND complete AND kind='week'
    WINDOW timeline AS (PARTITION BY hero_id,scope,sort_key,rule_version ORDER BY start_at)
), standings AS (
    SELECT s.*,NULL::bigint AS gain FROM daily s
    UNION ALL SELECT s.*,NULL::bigint FROM warehouse_ranking_snapshots s JOIN warehouse_ranking_latest l USING(snapshot_id) WHERE s.kind='season' AND s.final AND s.complete
    UNION ALL SELECT s.*,CASE WHEN w.previous_end=w.start_at THEN w.gain END FROM weekly w JOIN warehouse_ranking_snapshots s USING(snapshot_id,hero_id,scope,sort_key)
)
SELECT hero_id,scope,sort_key,rule_version,min(rank) AS best_rank,min(rank) FILTER(WHERE scope<>'global') AS best_class_rank,
    count(*) FILTER(WHERE kind='season' AND rank<=50) AS top_50_finishes,
    count(*) FILTER(WHERE kind='season' AND rank<=3 AND population>=3) AS podium_finishes,
    count(*) FILTER(WHERE kind='season' AND rank=1) AS seasons_won,
    count(*) FILTER(WHERE kind='all-time' AND rank<=50) AS top_50_days,max(gain) AS best_rank_gain
FROM standings GROUP BY hero_id,scope,sort_key,rule_version;
