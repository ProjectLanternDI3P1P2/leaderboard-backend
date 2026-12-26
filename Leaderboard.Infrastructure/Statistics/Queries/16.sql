-- Player supplies session count, NG+, maximum level and active heroes directly.
-- An event value is meaningful only within its own event type.
SELECT v.metric_key, NULL::text, v.value, false
FROM warehouse_player_statistics p JOIN warehouse_state s ON s.active_generation_id=p.generation_id
CROSS JOIN LATERAL (VALUES
    ('account_actions', p.total_actions::text),
    ('account_last_action', p.last_action_at::text)
) v(metric_key,value)
WHERE p.player_id=@player
UNION ALL
SELECT v.metric_key, replace(replace(p.action_type, '.', ' · '), '-', ' '), v.value, false
FROM warehouse_player_action_statistics p JOIN warehouse_state s ON s.active_generation_id=p.generation_id
CROSS JOIN LATERAL (VALUES ('account_actions_by_type', p.action_count::text), ('account_value_by_type', p.value_total::text)) v(metric_key,value)
WHERE p.player_id=@player
UNION ALL
SELECT v.metric_key, NULL::text, v.value, false
FROM warehouse_account_statistics a
CROSS JOIN LATERAL (VALUES
    ('classes_played', a.classes_played::text),
    ('classes_with_win', a.classes_with_win::text),
    ('account_best_rank', a.account_best_rank::text),
    ('account_total_xp', a.account_total_xp::text),
    ('account_won_runs', a.account_won_runs::text),
    ('account_teammates', a.account_teammates::text)
) v(metric_key,value)
WHERE a.player_id=@player
ORDER BY 1, 2
