-- Player supplies session count, NG+, maximum level and active heroes directly.
-- An event value is meaningful only within its own event type.
SELECT v.number, NULL::text, v.value, false
FROM warehouse_player_statistics p JOIN warehouse_state s ON s.active_generation_id=p.generation_id
CROSS JOIN LATERAL (VALUES
    (303, p.total_actions::text),
    (304, p.last_action_at::text)
) v(number,value)
WHERE p.player_id=@player
UNION ALL
SELECT v.number, replace(replace(p.action_type, '.', ' · '), '-', ' '), v.value, false
FROM warehouse_player_action_statistics p JOIN warehouse_state s ON s.active_generation_id=p.generation_id
CROSS JOIN LATERAL (VALUES (305, p.action_count::text), (306, p.value_total::text)) v(number,value)
WHERE p.player_id=@player
UNION ALL
SELECT v.number, NULL::text, v.value, false
FROM warehouse_account_statistics a
CROSS JOIN LATERAL (VALUES
    (309, a.classes_played::text),
    (310, a.classes_with_win::text),
    (311, a.account_best_rank::text),
    (312, a.account_total_xp::text),
    (313, a.account_won_runs::text),
    (314, a.account_teammates::text)
) v(number,value)
WHERE a.player_id=@player
ORDER BY 1, 2
