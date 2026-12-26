-- Only reconciled account wallets. Keep separate balances even for the same currency.
WITH wallets AS MATERIALIZED (
    SELECT w.*, 'Wallet '
        || row_number() OVER (ORDER BY coverage_start,wallet_id) AS name
    FROM warehouse_wallet_statistics w
    WHERE owner_kind='player' AND owner_id=@player AND currency='gold'
)
SELECT v.metric_key, w.name, round(v.amount / power(10::numeric, w.scale), w.scale)::text, false
FROM wallets w
CROSS JOIN LATERAL (VALUES
    ('gold_earned', w.gold_earned),
    ('gold_balance', w.gold_balance),
    ('gold_spent', w.gold_spent),
    ('largest_gold_gain', w.largest_gold_gain),
    ('peak_gold_balance', w.peak_gold_balance)
) v(metric_key,amount)
UNION ALL
SELECT 'gold_by_source', w.name || ' · ' || replace(s.source, '_', ' '),
    round(s.gold_by_source / power(10::numeric, w.scale), w.scale)::text, false
FROM wallets w JOIN warehouse_wallet_sources s USING (wallet_id,owner_id,owner_kind,currency,scale)
ORDER BY 1, 2
