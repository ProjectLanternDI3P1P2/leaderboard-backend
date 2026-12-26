-- Retired grants keep their original label and version. Unknown progress stays null.
WITH awards AS MATERIALIZED (
    SELECT a.*, a.label || ' · v' || a.version AS name
    FROM warehouse_ranking_achievements a
    WHERE a.hero_id=@hero
)
SELECT v.metric_key, NULL::text, v.value, false, v.metric_key IN ('latest_achievement','rarest_achievement') AND s.achievements_unlocked=0
FROM warehouse_ranking_achievement_statistics s
CROSS JOIN LATERAL (VALUES
    ('achievements_unlocked', s.achievements_unlocked::text),
    ('achievement_completion', s.achievement_completion::text),
    ('achievements_remaining', s.achievements_remaining::text),
    ('latest_achievement', (SELECT name FROM awards WHERE achievement_id=s.latest_achievement)),
    ('rarest_achievement', (SELECT name FROM awards WHERE achievement_id=s.rarest_achievement))
) v(metric_key,value)
WHERE s.hero_id=@hero
UNION ALL
SELECT v.metric_key, a.name, v.value, v.metric_key='achievement_progress' AND NOT a.complete, false
FROM awards a
CROSS JOIN LATERAL (VALUES
    ('achievement_progress', a.achievement_progress::text),
    ('achievement_unlocked_at', a.achievement_unlocked_at::text),
    ('achievement_unlock_rate', a.achievement_unlock_rate::numeric::text)
) v(metric_key,value)
UNION ALL
SELECT 'achievement_unlocked_at',NULL,NULL,false,true
FROM warehouse_ranking_achievement_statistics
WHERE hero_id=@hero AND achievements_unlocked=0
ORDER BY 1, 2
