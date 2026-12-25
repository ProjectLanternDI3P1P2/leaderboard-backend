-- Retired grants keep their original label and version. Unknown progress stays null.
WITH awards AS MATERIALIZED (
    SELECT a.*, coalesce(t.label_en,a.label) || ' · v' || a.version AS name
    FROM warehouse_ranking_achievements a
    LEFT JOIN warehouse_achievement_text t ON @locale='en' AND a.version=t.version AND t.achievement_id=a.achievement_id
    WHERE a.hero_id=@hero
)
SELECT v.number, NULL::text, v.value, false
FROM warehouse_ranking_achievement_statistics s
CROSS JOIN LATERAL (VALUES
    (323, s.achievements_unlocked::text),
    (326, s.achievement_completion::text),
    (327, s.achievements_remaining::text),
    (328, (SELECT name FROM awards WHERE achievement_id=s.latest_achievement)),
    (329, (SELECT name FROM awards WHERE achievement_id=s.rarest_achievement))
) v(number,value)
WHERE s.hero_id=@hero
UNION ALL
SELECT v.number, a.name, v.value, v.number=324 AND NOT a.complete
FROM awards a
CROSS JOIN LATERAL (VALUES
    (324, a.achievement_progress::text),
    (325, a.achievement_unlocked_at::text),
    (330, a.achievement_unlock_rate::numeric::text)
) v(number,value)
ORDER BY 1, 2
