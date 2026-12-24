-- One immutable definition per threshold. Retirement is the only permitted change.
CREATE TABLE warehouse_ranking_rules (
    achievement_id text NOT NULL, version int NOT NULL CHECK(version>0), label text NOT NULL,
    stat_key text NOT NULL, operator text NOT NULL DEFAULT '>=' CHECK(operator='>='),
    target bigint NOT NULL CHECK(target>0), scope text NOT NULL DEFAULT 'hero' CHECK(scope='hero'),
    eligible_filter text NOT NULL DEFAULT 'published_hero' CHECK(eligible_filter='published_hero'),
    active_from timestamptz NOT NULL DEFAULT 'epoch', retired_at timestamptz,
    retroactive boolean NOT NULL DEFAULT true CHECK(retroactive),
    window_kind text NOT NULL DEFAULT 'lifetime' CHECK(window_kind='lifetime'),
    required_streams text[] NOT NULL, required_versions int[] NOT NULL DEFAULT '{1}',
    evidence_policy text NOT NULL DEFAULT 'verified', unit text NOT NULL DEFAULT 'count',
    PRIMARY KEY(achievement_id,version),CHECK(retired_at IS NULL OR retired_at>=active_from)
);
CREATE UNIQUE INDEX one_active_rule ON warehouse_ranking_rules(achievement_id) WHERE retired_at IS NULL;
CREATE FUNCTION warehouse_ranking_keep_rule() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP='DELETE' OR OLD.retired_at IS NOT NULL OR (to_jsonb(OLD)-'retired_at')<>(to_jsonb(NEW)-'retired_at') THEN
        RAISE EXCEPTION 'Retire the rule and publish a new version';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER immutable_rule BEFORE DELETE OR UPDATE ON warehouse_ranking_rules FOR EACH ROW EXECUTE FUNCTION warehouse_ranking_keep_rule();
INSERT INTO warehouse_ranking_rules(achievement_id,version,label,stat_key,target,required_streams,unit)
SELECT key,1,label,key,target,string_to_array(streams,','),CASE key WHEN 'total-xp' THEN 'xp' WHEN 'level' THEN 'level' ELSE 'count' END
FROM (VALUES
    ('dungeons_started','Premiers pas',1,'D01'), ('dungeons_completed','Retour victorieux',1,'D01,D02'),
    ('games_completed','Vétéran',100,'D01,D02'), ('total-xp','Expérience acquise',10000,'X01'),
    ('level','En pleine ascension',10,'X01'), ('max_levels_per_award','Double progression',2,'X01'),
    ('best_run_xp','Moisson d’XP',1000,'D01,D02,X01'), ('best_win_streak','Sur sa lancée',5,'D01,D02'),
    ('recovery_wins','Rebond',1,'D01,D02'), ('solo_wins','Solitaire',10,'D01,D02'),
    ('party_wins','Ensemble',10,'D01,D02'), ('full_party_wins','Tout le monde rentre',1,'D01,D02,D14'),
    ('last_survivor_wins','Dernier debout',1,'D01,D02,D14'), ('winning_teammates','Camarades de route',10,'D01,D02'),
    ('wins_with_same_teammate','Fidèles alliés',5,'D01,D02'), ('hosted_wins','Chef d’expédition',3,'P01,D01,D02'),
    ('highest_difficulty_won','Haut niveau',5,'D01,D02'), ('above_level_wins','Au-delà de ses limites',1,'D01,D02,P09'),
    ('bosses_killed','Chasseur de boss',10,'D04,R18,C05,P07'), ('secondary_bosses_killed','Chasseur de mini-boss',25,'D04,R18,C05,P07'),
    ('monster_types_defeated','Bestiaire vivant',5,'D04,R18,C05,P07'), ('one_hp_wins','Dans un souffle',1,'D04,R18,C05,P07'),
    ('podium_finishes','Au sommet',1,'L02,L03')
) AS catalogue(key,label,target,streams);

CREATE TABLE warehouse_ranking_evaluations (
    cohort_id uuid NOT NULL, superseded_by uuid, hero_id text NOT NULL, achievement_id text NOT NULL, version int NOT NULL,
    as_of timestamptz NOT NULL, eligible boolean NOT NULL, measured_value bigint, complete boolean NOT NULL,
    period_id text NOT NULL, coverage_status text NOT NULL, evidence_id uuid NOT NULL DEFAULT gen_random_uuid(),
    PRIMARY KEY(cohort_id,hero_id,achievement_id), FOREIGN KEY(achievement_id,version) REFERENCES warehouse_ranking_rules
);
CREATE UNIQUE INDEX current_evaluation ON warehouse_ranking_evaluations(hero_id,achievement_id) WHERE superseded_by IS NULL;
CREATE TABLE warehouse_ranking_achievement_rates (
    cohort_id uuid NOT NULL,achievement_id text NOT NULL,version int NOT NULL,
    population bigint NOT NULL,achievement_unlock_rate double precision,
    PRIMARY KEY(cohort_id,achievement_id,version)
);
CREATE TABLE warehouse_ranking_grants (
    hero_id text NOT NULL, achievement_id text NOT NULL, rule_version int NOT NULL,
    first_granted_at timestamptz NOT NULL, achieved_at timestamptz NOT NULL, observed_value bigint NOT NULL,
    evidence_id uuid NOT NULL, generation_id uuid NOT NULL, evidence_revision int NOT NULL,
    PRIMARY KEY(hero_id,achievement_id), FOREIGN KEY(achievement_id,rule_version) REFERENCES warehouse_ranking_rules
);

CREATE FUNCTION warehouse_ranking_evaluate(g uuid, cutoff timestamptz, observed timestamptz)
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
    SELECT m.hero_id,r.achievement_id,r.version,v.amount
    FROM measures m CROSS JOIN warehouse_ranking_rules r
    CROSS JOIN LATERAL (SELECT (to_jsonb(m)->>replace(r.stat_key,'-','_'))::bigint AS amount) v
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
        ON holder.hero_id=e.hero_id AND holder.achievement_id=e.achievement_id
    WHERE e.eligible AND e.superseded_by IS NULL GROUP BY e.achievement_id,e.version
    ON CONFLICT DO NOTHING;
END $$;

CREATE VIEW warehouse_ranking_achievements AS
WITH current_rules AS (
    SELECT e.*,s.active_generation_id AS current_cohort FROM warehouse_ranking_evaluations e CROSS JOIN warehouse_state s WHERE e.superseded_by IS NULL
)
SELECT coalesce(e.hero_id,g.hero_id) AS hero_id,r.achievement_id,r.label,r.stat_key,r.version,r.target,
       coalesce(g.observed_value,e.measured_value) AS value,(g.hero_id IS NOT NULL OR e.complete) AS complete,
       g.first_granted_at AS achievement_unlocked_at,e.hero_id IS NULL AS retired,
       a.achievement_unlock_rate,CASE WHEN g.hero_id IS NOT NULL THEN 1.0 WHEN e.complete THEN least(1.0,e.measured_value::numeric/r.target) END AS achievement_progress
FROM current_rules e FULL JOIN warehouse_ranking_grants g ON g.hero_id=e.hero_id AND g.achievement_id=e.achievement_id
JOIN warehouse_ranking_rules r ON r.achievement_id=coalesce(e.achievement_id,g.achievement_id) AND r.version=coalesce(g.rule_version,e.version)
LEFT JOIN warehouse_ranking_achievement_rates a ON a.cohort_id=e.current_cohort AND a.achievement_id=e.achievement_id AND a.version=e.version;
CREATE VIEW warehouse_ranking_achievement_statistics AS
SELECT hero_id,count(achievement_unlocked_at) AS achievements_unlocked,
       count(achievement_unlocked_at) FILTER(WHERE NOT retired)::numeric/nullif(count(*) FILTER(WHERE NOT retired),0) AS achievement_completion,
       count(*) FILTER(WHERE NOT retired AND achievement_unlocked_at IS NULL) AS achievements_remaining,
       (array_agg(achievement_id ORDER BY achievement_unlocked_at DESC,achievement_id) FILTER(WHERE achievement_unlocked_at IS NOT NULL))[1] AS latest_achievement,
       (array_agg(achievement_id ORDER BY achievement_unlock_rate,achievement_id) FILTER(WHERE achievement_unlocked_at IS NOT NULL AND achievement_unlock_rate IS NOT NULL))[1] AS rarest_achievement
FROM warehouse_ranking_achievements GROUP BY hero_id;
