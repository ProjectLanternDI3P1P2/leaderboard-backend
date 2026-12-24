-- Contexts are kept outside warehouse_action_facts. A catalogue has no player
-- and a private wallet must never contribute to a public player aggregate.
CREATE TABLE warehouse_context_records (
    generation_id uuid NOT NULL, message_id uuid NOT NULL, transaction_id uuid NOT NULL,
    occurred_at timestamptz NOT NULL, received_at timestamptz NOT NULL,
    event_type text NOT NULL, body jsonb NOT NULL,
    PRIMARY KEY (generation_id,message_id),
    FOREIGN KEY (generation_id,message_id)
        REFERENCES warehouse_processed_messages(generation_id,message_id)
        ON UPDATE CASCADE ON DELETE CASCADE
);
CREATE INDEX ix_context_event ON warehouse_context_records(generation_id,(body->>'event'),occurred_at);
CREATE VIEW warehouse_context_events AS
SELECT message_id,transaction_id,occurred_at,received_at,event_type,body->>'event' AS event,body AS b
FROM warehouse_context_records WHERE generation_id=(SELECT history_generation_id FROM warehouse_state);

-- Keep a changed hero in the same membership. The hero that actually launched
-- receives the start. Rejoining the same session with that hero counts once.
CREATE VIEW warehouse_closed_lobbies AS
WITH closed AS (
    SELECT b->>'game_session_id' AS session_id,b->>'outcome' AS outcome,
           (b->>'closed_at')::timestamptz AS ended,b->'participants' AS roster
    FROM warehouse_context_events WHERE event='P08'
    GROUP BY b
), terminal AS (
    SELECT *,count(*) OVER(PARTITION BY session_id) AS n FROM closed
), selections AS (
    SELECT game_session_id::text AS session_id,player_id,hero_id,occurred_at FROM warehouse_lobby_entries
    UNION ALL
    SELECT b->>'game_session_id',b->>'player_id',b->>'hero_id',(b->>'changed_at')::timestamptz
    FROM warehouse_context_events c WHERE event='P15' AND EXISTS (
        SELECT FROM warehouse_lobby_entries a WHERE a.game_session_id::text=c.b->>'game_session_id'
          AND a.player_id=c.b->>'player_id' AND a.occurred_at<=(c.b->>'changed_at')::timestamptz)
)
SELECT DISTINCT session_id,hero_id,outcome='started' AND EXISTS (
    SELECT FROM jsonb_array_elements(t.roster) m WHERE m->>'player_id'=s.player_id AND m->>'hero_id'=s.hero_id
) AS started
FROM terminal t JOIN selections s USING(session_id) WHERE t.n=1 AND s.occurred_at<=t.ended;

CREATE VIEW warehouse_lobby_start_rates AS
SELECT hero_id,count(DISTINCT session_id) AS closed_sessions,
    count(DISTINCT session_id) FILTER(WHERE started)::numeric/nullif(count(DISTINCT session_id),0) AS lobby_start_rate
FROM warehouse_closed_lobbies GROUP BY hero_id;

CREATE VIEW warehouse_matchmaking_statistics AS
WITH resolved AS (
    SELECT b->>'hero_id' AS hero_id,b->>'outcome' AS outcome,
        (b->>'resolved_at')::timestamptz-(b->>'entered_at')::timestamptz AS elapsed,
        count(*) OVER(PARTITION BY b->>'queue_entry_id') AS copies
    FROM warehouse_context_events WHERE event='P11' GROUP BY b
)
SELECT hero_id,avg(elapsed) FILTER(WHERE outcome='matched') AS matchmaking_wait,
       count(*) FILTER(WHERE outcome='matched') AS matched,
       count(*) FILTER(WHERE outcome='expired') AS expired,
       count(*) FILTER(WHERE outcome='cancelled') AS cancelled
FROM resolved WHERE copies=1 GROUP BY hero_id;

-- These two streams have independent completeness flags. Omission by an older
-- producer is unknown. A duplicate receipt is handled by the warehouse PK.
CREATE VIEW warehouse_context_streams AS
WITH announced AS (
    SELECT c.run_id,x->>'kind' AS event,(x->>'count')::bigint AS expected,
        (x->>'first_seq')::bigint AS lo,(x->>'last_seq')::bigint AS hi,
        c.closed AND (x->>'revision')::bigint=c.revision AND coalesce(x->>'complete','true')='true' AS closed
    FROM warehouse_detail_closures c CROSS JOIN LATERAL jsonb_array_elements(c.b->'streams') x
    WHERE c.event='D14' AND x->>'kind' IN ('D10','D13')
), observed AS (
    SELECT run_id,event,count(*) AS n,count(DISTINCT seq) AS numbered,min(seq) AS first_seen,max(seq) AS last_seen
    FROM warehouse_details WHERE event IN ('D10','D13') GROUP BY run_id,event
)
SELECT run_id,event,max(expected) AS expected,coalesce(max(n),0) AS actual,
    count(*)=1 AND coalesce(bool_and(closed AND expected=hi AND expected=coalesce(n,0)
        AND ((expected=0 AND coalesce(lo,0)=0) OR (lo=1 AND first_seen=1 AND last_seen=hi AND numbered=n))),false) AS complete
FROM announced LEFT JOIN observed USING(run_id,event) GROUP BY run_id,event;

CREATE VIEW warehouse_gate_statistics AS
WITH eligible AS (
    SELECT r.run_id,r.hero_id FROM warehouse_detail_runs r JOIN warehouse_context_streams s USING(run_id)
    WHERE s.event='D10' AND s.complete AND r.streams->>'D03'='true' AND r.party_size>1
), arrivals AS (
    SELECT d.run_id,d.hero_id,d.b->>'transition_id' AS transition_id,d.b->>'floor_number' AS floor,
           (d.b->>'gate_seq')::bigint AS position,(d.b->>'party_size')::bigint AS party_size,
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

CREATE VIEW warehouse_activity_runs AS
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
    AND state IN ('active','waiting','paused','ghost') AND policy_version='1');
