-- Only reconciled account wallets. Keep separate balances even for the same currency.
WITH wallets AS MATERIALIZED (
    SELECT w.*, (CASE WHEN @locale='fr' THEN 'Portefeuille ' ELSE 'Wallet ' END)
        || row_number() OVER (ORDER BY coverage_start,wallet_id) AS name
    FROM warehouse_wallet_statistics w
    WHERE owner_kind='player' AND owner_id=@player AND currency='gold'
)
SELECT v.number, w.name, round(v.amount / power(10::numeric, w.scale), w.scale)::text, false
FROM wallets w
CROSS JOIN LATERAL (VALUES
    (288, w.gold_earned),
    (290, w.gold_balance),
    (291, w.gold_spent),
    (292, w.largest_gold_gain),
    (293, w.peak_gold_balance)
) v(number,amount)
UNION ALL
SELECT 289, w.name || ' · ' || replace(s.source, '_', ' '),
    round(s.gold_by_source / power(10::numeric, w.scale), w.scale)::text, false
FROM wallets w JOIN warehouse_wallet_sources s USING (wallet_id,owner_id,owner_kind,currency,scale)
ORDER BY 1, 2
