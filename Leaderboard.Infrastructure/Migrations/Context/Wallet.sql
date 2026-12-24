-- Single source of truth for gold. In particular a separate R10 never enters
-- this ledger. A replay of the same transaction is harmless. Contradictions
-- or gaps suppress the whole affected wallet until the ledger reconciles.
CREATE VIEW warehouse_wallet_entries AS
WITH ledger AS (
    SELECT b->>'wallet_id' AS wallet_id,b->>'owner_kind' AS owner_kind,b->>'owner_id' AS owner_id,
        b->>'transaction_id' AS entry_id,b->>'currency' AS currency,(b->>'scale')::int AS scale,
        (b->>'ledger_seq')::bigint AS seq,b->>'kind' AS kind,b->>'transaction_source' AS source,
        (b->>'delta_minor')::bigint AS delta,(b->>'balance_after_minor')::bigint AS balance,
        (b->>'held_after_minor')::bigint AS held,b->>'reversal_of' AS reversed_id,min(occurred_at) AS occurred_at
    FROM warehouse_context_events WHERE event='R11' AND b->>'status'='posted' GROUP BY b
), numbered AS (
    SELECT *,row_number() OVER timeline AS position,lag(balance) OVER timeline AS prior_balance,
        lag(held) OVER timeline AS prior_held,count(*) OVER(PARTITION BY entry_id) AS copies,
        count(*) FILTER(WHERE kind='reversal') OVER(PARTITION BY wallet_id,reversed_id) AS reversals
    FROM ledger WINDOW timeline AS (PARTITION BY wallet_id ORDER BY seq)
), valid AS (
    SELECT n.wallet_id FROM numbered n LEFT JOIN ledger original
        ON n.reversed_id=original.entry_id
    GROUP BY n.wallet_id
    HAVING count(DISTINCT (n.owner_kind,n.owner_id,n.currency,n.scale))=1
       AND bool_and(n.copies=1 AND n.position=n.seq AND n.held BETWEEN 0 AND n.balance
           AND CASE WHEN n.seq=1 THEN n.kind='opening' AND n.delta=0
               ELSE n.kind<>'opening' AND n.balance::numeric=n.prior_balance::numeric+n.delta AND
                    CASE n.kind WHEN 'hold' THEN n.held>n.prior_held WHEN 'release' THEN n.held<n.prior_held
                         ELSE n.held=n.prior_held END END
           AND CASE WHEN n.kind='reversal' THEN n.reversals=1 AND n.reversed_id IS NOT NULL AND
                -- An absent original may predate the opening snapshot. A known one must precede its correction.
                (original.entry_id IS NULL OR (original.wallet_id=n.wallet_id AND original.seq<n.seq
                    AND original.kind IN ('credit','debit') AND original.delta::numeric= -n.delta::numeric))
                ELSE n.reversed_id IS NULL END)
)
SELECT l.*,r.entry_id IS NOT NULL AS reversed FROM ledger l JOIN valid USING(wallet_id)
LEFT JOIN ledger r ON r.wallet_id=l.wallet_id AND r.reversed_id=l.entry_id AND r.seq>l.seq;

CREATE VIEW warehouse_wallet_statistics AS
SELECT owner_kind,owner_id,wallet_id,currency,scale,min(occurred_at) FILTER(WHERE seq=1) AS coverage_start,
    max(seq) AS ledger_seq,
    coalesce(sum(delta) FILTER(WHERE kind='credit' AND source='gameplay' AND NOT reversed),0) AS gold_earned,
    coalesce(max(delta) FILTER(WHERE kind='credit' AND source='gameplay' AND NOT reversed),0) AS largest_gold_gain,
    coalesce(-sum(delta) FILTER(WHERE kind='debit' AND source IN ('consumption','purchase') AND NOT reversed),0) AS gold_spent,
    (array_agg(balance-held ORDER BY seq DESC))[1] AS gold_balance,max(balance) AS peak_gold_balance
FROM warehouse_wallet_entries WHERE currency='gold' GROUP BY owner_kind,owner_id,wallet_id,currency,scale;

CREATE VIEW warehouse_wallet_sources AS
SELECT owner_kind,owner_id,wallet_id,currency,scale,source,sum(delta) AS gold_by_source
FROM warehouse_wallet_entries WHERE currency='gold' AND kind='credit' AND source='gameplay' AND NOT reversed
GROUP BY owner_kind,owner_id,wallet_id,currency,scale,source;
