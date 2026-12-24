-- Retired grants keep their original label and version. Unknown progress stays null.
WITH v1(achievement_id,title) AS (
    VALUES
        ('dungeons_started','First steps'),
        ('dungeons_completed','Victorious return'),
        ('games_completed','Veteran'),
        ('total-xp','Experience earned'),
        ('level','On the rise'),
        ('max_levels_per_award','Double level-up'),
        ('best_run_xp','XP harvest'),
        ('best_win_streak','On a roll'),
        ('recovery_wins','Comeback'),
        ('solo_wins','Lone explorer'),
        ('party_wins','Together'),
        ('full_party_wins','Everyone comes home'),
        ('last_survivor_wins','Last one standing'),
        ('winning_teammates','Fellow travellers'),
        ('wins_with_same_teammate','Loyal allies'),
        ('hosted_wins','Expedition leader'),
        ('highest_difficulty_won','High stakes'),
        ('above_level_wins','Beyond your limits'),
        ('bosses_killed','Boss hunter'),
        ('secondary_bosses_killed','Mini-boss hunter'),
        ('monster_types_defeated','Living bestiary'),
        ('one_hp_wins','By a breath'),
        ('podium_finishes','At the top'),
        ('flawless_combat_wins','Untouchable'),
        ('no_damage_wins','Without a scratch'),
        ('no_consumable_wins','Empty pockets'),
        ('max_kills_one_action','Area master'),
        ('critical_hits','Eagle eye'),
        ('best_dodge_streak','Elusive'),
        ('emergency_heals','First aid'),
        ('ally_healing','Healer'),
        ('secret_rooms','Curiosity rewarded'),
        ('full_floors','Cartographer'),
        ('chests_opened','Treasure hunter'),
        ('legendary_items','Legendary find'),
        ('distinct_items','Collector')
), awards AS MATERIALIZED (
    SELECT a.*, coalesce(v1.title,a.label) || ' · v' || a.version AS name
    FROM warehouse_ranking_achievements a
    LEFT JOIN v1 ON @locale='en' AND a.version=1 AND v1.achievement_id=a.achievement_id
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
