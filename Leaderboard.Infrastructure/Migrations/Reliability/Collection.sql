-- An equipment action outside a dungeon has no run. Scope remains the owner.
ALTER TABLE warehouse_detail_records ALTER COLUMN run_id DROP NOT NULL;
ALTER TABLE warehouse_detail_records ADD CONSTRAINT outside_run_equipment CHECK(run_id IS NOT NULL OR event='R06');
ALTER TABLE combat_acceptances ADD COLUMN hp_end int, ADD COLUMN mana_end int, ADD COLUMN started_at timestamptz;
CREATE INDEX ix_receipt_run ON combat_acceptances(run_id,combat_id) WHERE published;
CREATE INDEX ix_detail_closure ON warehouse_detail_records(generation_id,run_id,scope_id,event) WHERE event IN ('D14','C10','R13');

CREATE OR REPLACE VIEW warehouse_detail_runs AS
SELECT r.dungeon_id::text AS run_id,r.hero_id,r.game_session_id::text AS session_id,r.party_size,
    r.initial_floor,r.personal_outcome='victory' AS won,r.status='complete' AS ended,
    r.message_id,r.end_message_id,s.streams,close.b AS summary,close.closed,
    close.closed AND close.b->>'is_simulated' IS DISTINCT FROM 'true'
        AND (NOT close.b ? 'terminal_message_id' OR close.b->>'terminal_message_id'=r.end_message_id)
        AND (NOT close.b ? 'coverage_id' OR EXISTS (
            SELECT FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
            WHERE f.message_id::text=r.end_message_id AND f.evidence->>'coverageId'=close.b->>'coverage_id'))
        AND jsonb_array_length(close.b->'expected_combat_ids')=(
        SELECT count(DISTINCT combat_id) FROM combat_acceptances a WHERE a.run_id=r.dungeon_id AND a.published)
        AND NOT EXISTS (
            SELECT FROM combat_acceptances a WHERE a.run_id=r.dungeon_id AND a.published
            AND NOT (close.b->'expected_combat_ids' ? a.combat_id::text)
        ) AS all_combats
FROM warehouse_hero_runs r JOIN warehouse_detail_closures close
    ON close.run_id=r.dungeon_id::text AND close.event='D14'
JOIN warehouse_detail_status s ON s.run_id=close.run_id AND s.scope_id=close.run_id;

CREATE OR REPLACE VIEW warehouse_gate_statistics AS
WITH eligible AS (
    SELECT r.run_id,r.hero_id FROM warehouse_detail_runs r JOIN warehouse_context_streams s USING(run_id)
    WHERE NOT EXISTS (SELECT FROM warehouse_details x WHERE x.run_id=r.run_id AND x.event='D10' AND NOT x.b ? 'living_party_size') AND s.event='D10' AND s.complete AND r.streams->>'D03'='true' AND r.party_size>1
), arrivals AS (
    SELECT d.run_id,d.hero_id,d.b->>'transition_id' AS transition_id,d.b->>'floor_number' AS floor,
           (d.b->>'gate_seq')::bigint AS position,(d.b->>'living_party_size')::bigint AS party_size,
           d.b->>'is_ghost'='false' AS alive
    FROM warehouse_details d WHERE d.event='D10'
), valid AS (
    SELECT run_id,transition_id,min(a.hero_id) FILTER(WHERE position=1 AND party_size>1) AS first_hero
    FROM arrivals a JOIN warehouse_details t USING(run_id)
    WHERE t.event='D03' AND t.b->>'transition_id'=a.transition_id
    GROUP BY run_id,transition_id
    HAVING bool_and(alive AND a.floor=t.b->>'from_floor_number')
        AND min(position)=1 AND max(position)=count(*) AND count(DISTINCT position)=count(*)
        AND count(DISTINCT a.hero_id)=count(*)
)
SELECT e.hero_id,count(v.transition_id) AS gate_first FROM eligible e LEFT JOIN valid v
ON e.run_id=v.run_id AND v.first_hero=e.hero_id GROUP BY e.hero_id;

CREATE OR REPLACE VIEW warehouse_mob_breakdown AS
SELECT hero_id,m->>'kind' AS kind,count(DISTINCT (run_id,encounter_id,m->>'element_id')) AS mob_encounters_by_kind
FROM warehouse_encounters e CROSS JOIN LATERAL jsonb_array_elements(e.mobs) m
WHERE EXISTS (SELECT FROM warehouse_details contact
    WHERE contact.event='D09' AND contact.run_id=e.run_id AND contact.b->>'encounter_id'=e.encounter_id
    AND contact.b->>'contact_hero_id'=e.hero_id) AND m->>'kind' IN ('zombie','mage','goblin','bat') AND m->>'element_id' IS NOT NULL
GROUP BY hero_id,m->>'kind';

CREATE OR REPLACE VIEW warehouse_ranking_hero_progression AS
WITH observations AS (
    SELECT DISTINCT ON (hero_id,action_type,evidence->>'runId',CASE WHEN evidence->>'reason'='baseline' THEN occurred_at END)
           hero_id,action_type,occurred_at,message_id,evidence,
           coalesce(evidence->>'dungeonLevelAfter',evidence->>'initialDungeonLevel')::bigint AS difficulty
    FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
    WHERE action_type IN ('player.hero-created','player.dungeon-progress-recorded')
    ORDER BY 1,2,evidence->>'runId',CASE WHEN evidence->>'reason'='baseline' THEN occurred_at END,occurred_at,message_id
)
SELECT hero_id,min(occurred_at) FILTER(WHERE action_type='player.hero-created') AS hero_created_at,
       (array_agg(difficulty ORDER BY occurred_at DESC,message_id DESC) FILTER(WHERE difficulty IS NOT NULL AND
          (action_type='player.hero-created' OR evidence->>'eligible'='true' OR evidence->>'reason'='baseline')))[1] AS dungeon_level,
       sum(greatest(0,difficulty-(evidence->>'dungeonLevelBefore')::bigint)) FILTER(WHERE evidence->>'eligible'='true') AS difficulty_levels_gained
FROM observations GROUP BY hero_id;

CREATE OR REPLACE VIEW warehouse_ranking_run_context AS
WITH runs AS (
    SELECT r.*, (f.evidence->>'dungeonLevel')::int AS run_difficulty,
        (a->>'dungeonLevelAtStart')::int AS level_at_start,f.evidence->>'origin' AS origin,
        personal_outcome='victory' AS win,
        (SELECT count(DISTINCT b->>'classCode') FROM jsonb_array_elements(f.evidence->'roster') b
          WHERE b->>'classCode' IN ('mage','shaman','warrior')) AS classes,
        jsonb_array_length(f.evidence->'roster')=r.party_size AND NOT EXISTS
            (SELECT FROM jsonb_array_elements(f.evidence->'roster') b WHERE b->>'classCode' NOT IN ('mage','shaman','warrior')) AS classes_known
    FROM warehouse_hero_runs r
    JOIN warehouse_action_facts f ON f.message_id=r.message_id AND f.hero_id=r.hero_id
    JOIN warehouse_state s ON s.history_generation_id=f.generation_id
    LEFT JOIN LATERAL jsonb_array_elements(f.evidence->'roster') a ON a->>'heroId'=r.hero_id
), terminals AS (
    SELECT DISTINCT message_id,evidence FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
    WHERE f.action_type='dungeon.dungeon-run-ended' AND f.evidence->>'complete'='true'
)
SELECT r.*, CASE WHEN r.status='complete' THEN count(*) FILTER(WHERE r.status='complete')
        OVER (PARTITION BY hero_id,run_difficulty ORDER BY started_at,r.message_id) END AS attempt,
    party_size>1 AND win AND jsonb_array_length(t.evidence->'evidence')=party_size
     AND NOT EXISTS (SELECT FROM runs b WHERE b.message_id=r.message_id AND NOT EXISTS (
         SELECT FROM jsonb_array_elements(t.evidence->'evidence') e WHERE e->>'heroId'=b.hero_id
         AND e->>'finalState'=CASE WHEN b.hero_id=r.hero_id THEN 'standing' ELSE 'ko' END))
    AS last_survivor
FROM runs r LEFT JOIN terminals t ON t.message_id::text=r.end_message_id;

CREATE OR REPLACE VIEW warehouse_wallet_sources AS
SELECT owner_kind,owner_id,wallet_id,currency,scale,coalesce(nullif((SELECT max(x.b->>'origin_kind') FROM warehouse_context_events x WHERE x.event='R11' AND x.b->>'transaction_id'=entry_id),''),'unclassified') AS source,sum(delta) AS gold_by_source
FROM warehouse_wallet_entries WHERE currency='gold' AND kind='credit' AND source='gameplay' AND NOT reversed
GROUP BY owner_kind,owner_id,wallet_id,currency,scale,6;

CREATE OR REPLACE VIEW warehouse_activity_runs AS
WITH records AS (
    SELECT d.run_id,d.hero_id,d.b->>'policy_version' AS policy_version,d.b->>'state' AS state,
        (d.b->>'interval_seq')::bigint AS seq,(d.b->>'started_at')::timestamptz AS lo,
        (d.b->>'ended_at')::timestamptz AS hi
    FROM warehouse_details d JOIN warehouse_context_streams s USING(run_id,event)
    JOIN warehouse_detail_runs r USING(run_id,hero_id)
    WHERE d.event='D13' AND s.complete AND r.ended
), ordered AS (
    SELECT *,lag(hi) OVER timeline AS prior_end,row_number() OVER timeline AS position
    FROM records WINDOW timeline AS (PARTITION BY run_id,hero_id ORDER BY seq)
), terminals AS (
    SELECT DISTINCT message_id,evidence FROM warehouse_action_facts f
    JOIN warehouse_state s ON s.history_generation_id=f.generation_id
    WHERE f.action_type='dungeon.dungeon-run-ended'
), bounds AS (
    SELECT r.dungeon_id::text AS run_id,r.hero_id,r.started_at,r.run_ended_at,
           coalesce((a->>'presenceUntil')::timestamptz,r.run_ended_at) AS present_until
    FROM warehouse_hero_runs r JOIN terminals t ON t.message_id::text=r.end_message_id
    LEFT JOIN LATERAL jsonb_array_elements(t.evidence->'evidence') a ON a->>'heroId'=r.hero_id
    WHERE r.status='complete'
)
SELECT run_id,hero_id,min(policy_version) AS policy_version,
       sum(CASE WHEN state='active' THEN hi-lo ELSE interval '0' END) AS active_run_time
FROM ordered JOIN bounds USING(run_id,hero_id)
GROUP BY run_id,hero_id,started_at,present_until,run_ended_at
-- D13 truncates to microseconds. The original D01/D02 timestamps can round up in PostgreSQL.
HAVING abs(extract(epoch FROM min(lo)-started_at))<=0.000001
   AND abs(extract(epoch FROM max(hi)-present_until))<=0.000001
   AND present_until<=run_ended_at+interval '1 microsecond'
   AND bool_and(seq=position AND hi>lo AND (position=1 OR lo=prior_end)
    AND state IN ('active','waiting','paused','ghost') AND policy_version IN ('1','2')) AND min(policy_version)=max(policy_version);

-- Missing credits are unknown. Ratios use the same observed runs on both sides.
CREATE OR REPLACE VIEW warehouse_hero_runs AS
WITH gains AS (
    SELECT run_id,session_id,hero_id::text AS hero_id,sum(amount) AS run_xp
    FROM hero_xp_awards WHERE combat_id IS NOT NULL GROUP BY run_id,session_id,hero_id
)
SELECT r.dungeon_id,r.game_session_id,f.message_id,r.end_message_id,f.hero_id,f.player_id,
       r.started_at, r.ended_at AS run_ended_at, f.initial_floor, r.final_floor, r.party_size,
       r.team_won, r.team_won AND r.starters <@ r.finishers AND r.finishers <@ r.starters AS all_won, r.status, r.reason,
       1 AS outcome_policy_version,
       CASE WHEN r.status='complete' THEN
           CASE WHEN r.abandoned THEN 'abandoned'
                WHEN r.team_won AND f.hero_id = ANY(r.finishers) THEN 'victory'
                ELSE 'defeat' END END AS personal_outcome,
       CASE WHEN r.status='complete' THEN r.ended_at-r.started_at END AS run_duration,
       x.run_xp IS NOT NULL AS has_observed_credit, x.run_xp AS run_xp
FROM warehouse_run_evidence r
JOIN warehouse_active_facts f USING (dungeon_id,game_session_id)
LEFT JOIN gains x ON (x.run_id,x.session_id,x.hero_id)=(f.dungeon_id,f.game_session_id,f.hero_id)
WHERE f.won IS NULL AND r.starts=1;

CREATE OR REPLACE VIEW warehouse_run_statistics AS
WITH ordered AS (
    SELECT *, personal_outcome='victory' AS win, party_size=1 AS solo,
        row_number() OVER timeline AS attempt,
        lag(personal_outcome) OVER timeline AS previous_outcome,
        count(*) FILTER (WHERE personal_outcome <> 'victory') OVER timeline AS losses,
        count(*) FILTER (WHERE personal_outcome <> 'victory') OVER
            (PARTITION BY hero_id, party_size=1 ORDER BY run_ended_at,end_message_id) AS mode_losses,
        count(*) FILTER (WHERE personal_outcome='victory') OVER
            (PARTITION BY hero_id, (run_ended_at AT TIME ZONE 'UTC')::date) AS daily_wins
    FROM warehouse_hero_runs WHERE status='complete'
    WINDOW timeline AS (PARTITION BY hero_id ORDER BY run_ended_at,end_message_id)
), sequences AS (
    SELECT *, count(*) OVER (PARTITION BY hero_id) - attempt AS newer,
        count(*) FILTER (WHERE win) OVER (PARTITION BY hero_id,losses) AS streak,
        count(*) FILTER (WHERE win) OVER (PARTITION BY hero_id,solo,mode_losses) AS mode_streak
    FROM ordered
)
SELECT hero_id, count(*) AS games_completed, count(*) FILTER (WHERE win) AS dungeons_completed,
    count(*) FILTER (WHERE personal_outcome='defeat') AS runs_lost,
    count(*) FILTER (WHERE personal_outcome='abandoned') AS runs_abandoned,
    max(final_floor) AS deepest_floor, max(run_ended_at) AS last_run_at,
    avg((personal_outcome='defeat')::int) AS loss_rate,
    avg((personal_outcome='abandoned')::int) AS abandonment_rate,
    avg(win::int) FILTER (WHERE personal_outcome <> 'abandoned') AS decided_win_rate,
    max(run_ended_at) FILTER (WHERE win) AS last_win_at,
    min(run_ended_at) FILTER (WHERE win) AS first_win_at,
    min(attempt) FILTER (WHERE win) AS attempts_to_first_win,
    max(streak) FILTER (WHERE newer=0) AS current_win_streak,
    max(streak) AS best_win_streak,
    count(*) FILTER (WHERE previous_outcome='defeat' AND win) AS recovery_wins,
    avg(win::int) FILTER (WHERE newer<10) AS last_ten_win_rate,
    max(daily_wins) AS wins_per_day_best, avg(final_floor) AS avg_final_floor,
    sum(run_duration) AS total_run_time,
    percentile_cont(0.5) WITHIN GROUP (ORDER BY run_duration) FILTER (WHERE win) AS median_win_time,
    min(run_duration) FILTER (WHERE win) AS fastest_win, max(run_duration) AS longest_run,
    max(run_xp) AS best_run_xp, avg(run_xp) AS avg_run_xp,
    sum(run_xp) FILTER (WHERE personal_outcome='defeat') AS xp_on_losses,
    sum(run_xp) FILTER (WHERE personal_outcome='abandoned') AS xp_on_abandonment,
    sum(run_xp) FILTER (WHERE run_duration > interval '0') * 3600
        / nullif(sum(extract(epoch FROM run_duration)) FILTER(WHERE has_observed_credit),0) AS xp_per_hour,
    count(*) FILTER (WHERE solo) AS solo_completed, count(*) FILTER (WHERE NOT solo) AS party_completed,
    count(*) FILTER (WHERE solo AND win) AS solo_wins, count(*) FILTER (WHERE NOT solo AND win) AS party_wins,
    avg(win::int) FILTER (WHERE solo) AS solo_win_rate, avg(win::int) FILTER (WHERE NOT solo) AS party_win_rate,
    count(*) FILTER (WHERE NOT solo AND all_won) AS full_party_wins,
    count(*) FILTER (WHERE team_won AND NOT win) AS team_won_without_hero,
    max(mode_streak) FILTER (WHERE solo) AS best_solo_streak,
    max(mode_streak) FILTER (WHERE NOT solo) AS best_party_streak
FROM sequences GROUP BY hero_id;

-- Reconcile only the active generation and only where P10 history still
-- explains the stored counter exactly. Never decrement a partially archived total.
CREATE TEMP TABLE baseline_repair ON COMMIT DROP AS
WITH history AS (
    SELECT s.active_generation_id AS generation_id,f.player_id,
        count(DISTINCT message_id) FILTER(WHERE f.action_type='player.dungeon-progress-recorded') AS observations,
        count(DISTINCT message_id) FILTER(WHERE f.action_type='player.dungeon-progress-recorded'
            AND evidence->>'reason'='baseline') AS imports,
        max(f.occurred_at) FILTER(WHERE f.action_type<>'player.dungeon-progress-recorded'
            OR evidence->>'reason' IS DISTINCT FROM 'baseline') AS latest
    FROM warehouse_state s JOIN warehouse_action_facts f ON s.history_generation_id=f.generation_id
    WHERE f.action_unit<>'batch' GROUP BY s.active_generation_id,f.player_id
)
SELECT h.* FROM history h JOIN warehouse_player_action_statistics a USING(generation_id,player_id)
JOIN warehouse_player_statistics p USING(generation_id,player_id)
WHERE a.action_type='player.dungeon-progress-recorded' AND a.action_count=h.observations
    AND h.imports>0 AND (p.total_actions=h.imports OR (p.total_actions>h.imports AND h.latest IS NOT NULL));
DELETE FROM warehouse_player_action_statistics a USING baseline_repair h
WHERE a.generation_id=h.generation_id AND a.player_id=h.player_id AND a.action_type='player.dungeon-progress-recorded'
    AND a.action_count=h.imports;
UPDATE warehouse_player_action_statistics a SET action_count=a.action_count-h.imports FROM baseline_repair h
WHERE a.generation_id=h.generation_id AND a.player_id=h.player_id AND a.action_type='player.dungeon-progress-recorded';
DELETE FROM warehouse_player_statistics p USING baseline_repair h
WHERE p.generation_id=h.generation_id AND p.player_id=h.player_id AND p.total_actions=h.imports;
UPDATE warehouse_player_statistics p SET total_actions=p.total_actions-h.imports,last_action_at=h.latest
FROM baseline_repair h WHERE p.generation_id=h.generation_id AND p.player_id=h.player_id;
