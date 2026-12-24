-- The history pointer contains one row. Give the planner its cardinality
-- before the first publication, even on a fresh database before autovacuum.
ANALYZE warehouse_state;

-- The batch anchor owns the transport row only. Per-record ownership comes from
-- the business payload. The FK follows a staged generation into shared history.
CREATE TABLE warehouse_detail_records (
    generation_id uuid NOT NULL, message_id uuid NOT NULL, anchor text NOT NULL, ordinal bigint NOT NULL,
    run_id text NOT NULL, scope_id text NOT NULL, event text NOT NULL, seq bigint, body jsonb NOT NULL,
    PRIMARY KEY (generation_id,message_id,ordinal),
    FOREIGN KEY (generation_id,message_id,anchor)
        REFERENCES warehouse_action_facts(generation_id,message_id,hero_id) ON UPDATE CASCADE ON DELETE CASCADE
);
CREATE INDEX ix_detail_stream ON warehouse_detail_records(generation_id,event,run_id,scope_id,seq);
CREATE FUNCTION warehouse_unpack_details() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO warehouse_detail_records
    SELECT NEW.generation_id,NEW.message_id,NEW.hero_id,n,NEW.evidence->>'run_id',
        CASE left(r->>'event',1) WHEN 'C' THEN NEW.evidence->>'combat_id' WHEN 'R' THEN NEW.hero_id ELSE NEW.evidence->>'run_id' END,
        r->>'event', (CASE r->>'event' WHEN 'R02' THEN r->>'grant_seq' WHEN 'R07' THEN r->>'use_seq'
            WHEN 'R06' THEN r->>'equipment_seq' ELSE r->>'stream_seq' END)::bigint,r
    FROM jsonb_array_elements(NEW.evidence->'records') WITH ORDINALITY AS records(r,n);
    RETURN NULL;
END $$;
CREATE TRIGGER unpack_details AFTER INSERT ON warehouse_action_facts
    FOR EACH ROW WHEN (NEW.action_unit='batch') EXECUTE FUNCTION warehouse_unpack_details();

CREATE VIEW warehouse_details AS
SELECT r.run_id,r.scope_id,r.event,r.seq,r.body AS b,r.message_id,r.ordinal,
    r.body->>'hero_id' AS hero_id,r.body->>'combat_id' AS combat_id
FROM warehouse_detail_records r JOIN warehouse_state s ON r.generation_id=s.history_generation_id;

-- Never settle on one of two competing closures with the same revision.
CREATE VIEW warehouse_detail_closures AS
WITH versions AS (
    SELECT *, (b->>'revision')::bigint AS revision,
        count(*) OVER (PARTITION BY run_id,scope_id,event,b->>'revision') AS copies,
        row_number() OVER (PARTITION BY run_id,scope_id,event ORDER BY (b->>'revision')::bigint DESC,message_id,ordinal) AS newest
    FROM warehouse_details WHERE event IN ('D14','C10','R13')
)
SELECT *,copies=1 AND revision>0 AND b->>'complete'='true' AS closed FROM versions WHERE newest=1;

CREATE VIEW warehouse_detail_checks AS
WITH closures AS MATERIALIZED (SELECT * FROM warehouse_detail_closures), declared AS (
    SELECT run_id,scope_id,revision,k AS event,closed,
        (b->>(field||'_count'))::bigint AS expected,
        (b->>('first_'||field||'_seq'))::bigint AS first_seq,
        (b->>('last_'||field||'_seq'))::bigint AS last_seq
    FROM closures CROSS JOIN (VALUES ('C01','start'),('C07','action'),('C02','skill'),
        ('C04','item_use'),('C09','turn'),('C08','effect')) pairs(k,field) WHERE event='C10'
    UNION ALL
    SELECT run_id,scope_id,revision,item->>'kind',closed AND (item->>'revision')::bigint=revision,
        (item->>'count')::bigint,coalesce((item->>'first_seq')::bigint,0),(item->>'last_seq')::bigint
    FROM closures CROSS JOIN LATERAL jsonb_array_elements(b->'streams') item
    WHERE event='D14' AND item->>'kind' IN ('D03','D05','D06','D07','D08','D09','D11')
    UNION ALL
    SELECT run_id,scope_id,revision,k,closed,n,CASE WHEN n>0 THEN 1 ELSE 0 END,last_seq
    FROM closures CROSS JOIN LATERAL (VALUES
        ('R02',(b->>'grant_line_count')::bigint,(b->>'last_grant_seq')::bigint),
        ('R06',(b->>'gear_change_count')::bigint,(b->>'last_gear_seq')::bigint),
        ('R07',(b->>'use_count')::bigint,(b->>'last_use_seq')::bigint),
        ('R15',(b->>'refill_count')::bigint,(b->>'refill_count')::bigint)) rr(k,n,last_seq)
    WHERE event='R13'
), actual AS (
    SELECT run_id,scope_id,event,count(*) AS observed,count(DISTINCT seq) AS numbered,min(seq) AS lo,max(seq) AS hi,
        count(DISTINCT CASE event WHEN 'C07' THEN b->>'command_id' WHEN 'C02' THEN b->>'command_id'
             WHEN 'C04' THEN b->>'use_id' WHEN 'D05' THEN b->>'chest_id' WHEN 'D06' THEN b->>'floor_number'
             WHEN 'D03' THEN b->>'transition_id' WHEN 'D11' THEN b->>'effect_id' WHEN 'D09' THEN b->>'encounter_id'
             WHEN 'R02' THEN b->>'grant_line_id' WHEN 'R07' THEN b->>'use_id' WHEN 'R06' THEN b->>'change_id'
             WHEN 'R15' THEN b->>'refill_id' ELSE seq::text END) AS identities,
        bool_and(CASE event WHEN 'C07' THEN (b->>'action_seq')::bigint=seq
            WHEN 'C08' THEN (b->>'effect_seq')::bigint=seq WHEN 'D03' THEN (b->>'transition_seq')::bigint=seq
            WHEN 'D11' THEN (b->>'seq')::bigint=seq ELSE true END) AS consistent
    FROM warehouse_details GROUP BY run_id,scope_id,event
), checked AS (
    SELECT d.*,coalesce(observed,0) AS actual,
       count(*) OVER(PARTITION BY run_id,scope_id,event) AS claims,
       d.closed AND expected=coalesce(observed,0) AND expected=coalesce(identities,0)
         AND first_seq=CASE WHEN expected>0 THEN 1 ELSE 0 END AND last_seq=expected
         AND (expected=0 OR event='R15' OR (lo=1 AND hi=expected AND numbered=expected AND consistent)) AS exact
    FROM declared d LEFT JOIN actual a USING(run_id,scope_id,event)
)
SELECT DISTINCT ON (run_id,scope_id,event) run_id,scope_id,event,revision,expected,actual,first_seq,last_seq,
       coalesce(claims=1 AND exact,false) AS complete
FROM checked ORDER BY run_id,scope_id,event,expected DESC;

-- The status table is replaced atomically with the active ranking. A missing
-- stream has no key. Consumers must ask for an explicit true, including at zero.
CREATE TABLE warehouse_detail_status (
    run_id text NOT NULL, scope_id text NOT NULL, streams jsonb NOT NULL, PRIMARY KEY(run_id,scope_id)
);
CREATE VIEW warehouse_detail_runs AS
SELECT r.dungeon_id::text AS run_id,r.hero_id,r.game_session_id::text AS session_id,r.party_size,
    r.initial_floor,r.personal_outcome='victory' AS won,r.status='complete' AS ended,
    r.message_id,r.end_message_id,s.streams,close.b AS summary,close.closed,
    close.closed AND jsonb_array_length(close.b->'expected_combat_ids')=(
        SELECT count(DISTINCT combat_id) FROM combat_acceptances a WHERE a.run_id=r.dungeon_id AND a.published)
        AND NOT EXISTS (
            SELECT FROM combat_acceptances a WHERE a.run_id=r.dungeon_id AND a.published
            AND NOT (close.b->'expected_combat_ids' ? a.combat_id::text)
        ) AS all_combats
FROM warehouse_hero_runs r JOIN warehouse_detail_closures close
    ON close.run_id=r.dungeon_id::text AND close.event='D14'
JOIN warehouse_detail_status s ON s.run_id=close.run_id AND s.scope_id=close.run_id;

CREATE VIEW warehouse_detail_cast AS
SELECT d.run_id,d.scope_id AS combat_id,f->>'fighter_id' AS fighter_id,f->>'kind' AS kind,
    f->>'entity_id' AS entity_id,f->>'rank' AS rank,f->>'hero_id' AS hero_id,f->>'player_id' AS player_id,
    (f->>'hp_start')::bigint AS hp_start,(f->>'hp_max')::bigint AS hp_max,
    d.b->>'encounter_id' AS encounter_id,d.b->>'room_key' AS room_key,(d.b->>'floor_number')::bigint AS floor_number
FROM warehouse_details d CROSS JOIN LATERAL jsonb_array_elements(d.b->'fighters') f
WHERE d.event='C01';

CREATE VIEW warehouse_detail_rosters AS
SELECT d.run_id,d.scope_id AS combat_id,d.b->>'encounter_id' AS encounter_id,
    jsonb_array_length(d.b->'fighters') AS fighters
FROM warehouse_details d JOIN warehouse_detail_status s USING(run_id,scope_id)
JOIN warehouse_detail_closures c USING(run_id,scope_id)
WHERE d.event='C01' AND c.event='C10' AND s.streams->>'C01'='true'
    AND jsonb_array_length(d.b->'fighters')=(c.b->>'fighter_count')::bigint
    AND jsonb_array_length(d.b->'fighters')=(
       SELECT count(DISTINCT f->>'fighter_id') FROM jsonb_array_elements(d.b->'fighters') f)
    AND (SELECT count(*) FROM jsonb_array_elements(d.b->'fighters') f WHERE f->>'kind'='hero')=(
        SELECT count(*) FROM combat_acceptances a WHERE a.combat_id::text=d.scope_id AND a.published)
    AND NOT EXISTS (
       SELECT FROM combat_acceptances a WHERE a.combat_id::text=d.scope_id AND a.published
         AND NOT EXISTS (SELECT FROM jsonb_array_elements(d.b->'fighters') f
              WHERE f->>'kind'='hero' AND f->>'hero_id'=a.hero_id::text AND f->>'player_id'=a.player_id::text))
    AND NOT EXISTS (SELECT FROM jsonb_array_elements(d.b->'fighters') f WHERE f->>'kind'='hero' AND NOT EXISTS (
        SELECT FROM combat_acceptances a WHERE a.combat_id::text=d.scope_id AND a.published
             AND f->>'hero_id'=a.hero_id::text AND f->>'player_id'=a.player_id::text));
