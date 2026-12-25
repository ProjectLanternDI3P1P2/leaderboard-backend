-- Positions must be computed over the whole population before selecting the hero.
WITH hero AS MATERIALIZED (
    SELECT h.hero_id,h.total_xp,h.level,h.last_activity_at,h.score,s.ranking_rules,s.consolidated_until
    FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id=s.active_generation_id
    WHERE h.hero_id=@hero AND h.player_id=@player
), components AS MATERIALIZED (
    SELECT c.*,CASE key
        WHEN 'total-xp' THEN 'XP'
        WHEN 'level' THEN CASE WHEN @locale='fr' THEN 'Niveau' ELSE 'Level' END
        WHEN 'dungeons_completed' THEN CASE WHEN @locale='fr' THEN 'Victoires' ELSE 'Wins' END
        WHEN 'dungeons_started' THEN CASE WHEN @locale='fr' THEN 'Donjons commencés' ELSE 'Dungeons started' END
        WHEN 'games_completed' THEN CASE WHEN @locale='fr' THEN 'Parties terminées' ELSE 'Games completed' END
        WHEN 'bosses_killed' THEN 'Boss'
        WHEN 'secondary_bosses_killed' THEN 'Mini-boss'
        WHEN 'lobbies_joined' THEN CASE WHEN @locale='fr' THEN 'Salons rejoints' ELSE 'Lobbies joined' END
        WHEN 'runs_solo' THEN 'Solo'
        WHEN 'runs_in_party' THEN CASE WHEN @locale='fr' THEN 'Groupe' ELSE 'Party' END
    END AS component
    FROM warehouse_score_components c WHERE hero_id=@hero
), coverage AS (
    SELECT coalesce(bool_and(covered OR weight=0),false)
        AND sum(points)=(SELECT score FROM hero) AS reliable FROM components
), positions AS MATERIALIZED (
    SELECT r.snapshot_id,r.period_id,r.kind,r.scope,r.cutoff_at,r.start_at,r.end_at,r.rank,r.population,
        r.revision,r.complete,r.final,l.snapshot_id=r.snapshot_id AS latest,
        r.start_at<=h.consolidated_until AND h.consolidated_until<r.end_at AS current_period,
        CASE r.kind
            WHEN 'all-time' THEN CASE WHEN @locale='fr' THEN 'Carrière' ELSE 'All time' END
            WHEN 'week' THEN CASE WHEN @locale='fr' THEN 'Semaine' ELSE 'Week' END
            WHEN 'season' THEN CASE WHEN @locale='fr' THEN 'Saison' ELSE 'Season' END
        END AS period_name
    FROM warehouse_ranking_snapshots r JOIN warehouse_ranking_latest l USING(period_id)
    JOIN hero h ON r.hero_id=h.hero_id AND r.rule_version=h.ranking_rules
    WHERE r.hero_id=@hero AND r.sort_key='score' AND r.cutoff_at<=h.consolidated_until
), records AS (
    SELECT DISTINCT ON (scope,kind) *
    FROM positions WHERE complete AND (kind='all-time' OR (latest AND final))
    ORDER BY scope,kind,rank,cutoff_at,snapshot_id
), daily AS (
    SELECT DISTINCT ON ((cutoff_at AT TIME ZONE 'UTC')::date) rank,complete
    FROM positions WHERE scope='global' AND kind='all-time'
    ORDER BY (cutoff_at AT TIME ZONE 'UTC')::date,revision DESC
), weekly AS (
    SELECT CASE WHEN lag(end_at) OVER w=start_at THEN lag(rank) OVER w-rank END AS gain
    FROM positions WHERE scope='global' AND kind='week' AND latest AND final AND complete
    WINDOW w AS (ORDER BY start_at)
), seasons AS (
    SELECT count(*) FILTER(WHERE rank<=50) AS top_fifty,
        count(*) FILTER(WHERE rank<=3 AND population>=3) AS podiums,
        count(*) FILTER(WHERE rank=1) AS wins
    FROM positions WHERE scope='global' AND kind='season' AND latest AND final AND complete
    HAVING count(*)>0
), metrics(number,label,value,partial) AS (
    SELECT v.number,NULL::text,v.value,v.partial
    FROM hero h CROSS JOIN coverage c
    LEFT JOIN warehouse_rank_statistics r ON r.hero_id=h.hero_id
    LEFT JOIN warehouse_run_statistics g ON g.hero_id=h.hero_id
    LEFT JOIN warehouse_ranking_run_scores a ON a.hero_id=h.hero_id
    CROSS JOIN LATERAL (VALUES
        (1,h.score::text,NOT c.reliable),
        (2,h.total_xp::text,false),
        (3,h.level::text,false),
        (4,(g.dungeons_completed::numeric/nullif(g.games_completed,0))::text,false),
        (5,to_char(h.last_activity_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),false),
        (6,r.rank::text,NOT c.reliable),
        (7,r.class_rank::text,NOT c.reliable),
        (8,r.ranked_heroes::text,NOT c.reliable),
        (9,((r.ranked_heroes-r.rank)::numeric/nullif(r.ranked_heroes-1,0))::text,NOT c.reliable),
        (10,r.points_to_next::text,NOT c.reliable),
        (11,r.points_to_top_50::text,NOT c.reliable),
        (13,a.score_per_run::text,NOT c.reliable)
    ) v(number,value,partial)
    UNION ALL
    SELECT 12,component||' ('||value||' × '||weight||')',points::text,NOT covered
    FROM components WHERE component IS NOT NULL
    UNION ALL
    SELECT v.number,p.period_name,v.value,NOT p.complete
    FROM warehouse_ranking_current_periods c JOIN positions p USING(snapshot_id)
    CROSS JOIN LATERAL (VALUES
        (14,c.period_score::text),(15,c.period_xp::text),(16,c.period_wins::text),
        (17,c.period_runs::text),(18,(c.period_wins::numeric/nullif(c.period_runs,0))::text)
    ) v(number,value)
    WHERE c.hero_id=@hero AND p.scope='global' AND p.kind IN ('week','season')
    UNION ALL
    SELECT 19,p.period_name,(prior.rank-p.rank)::text,NOT (p.complete AND prior.complete)
    FROM positions p JOIN positions prior ON prior.period_id=p.period_id AND prior.scope=p.scope
        AND prior.revision=p.revision-1
    WHERE p.scope='global' AND p.current_period AND p.latest
    UNION ALL
    SELECT CASE WHEN scope='global' THEN 20 ELSE 21 END,
        CASE scope
            WHEN 'mage' THEN 'Mage · '
            WHEN 'warrior' THEN CASE WHEN @locale='fr' THEN 'Guerrier · ' ELSE 'Warrior · ' END
            WHEN 'shaman' THEN CASE WHEN @locale='fr' THEN 'Chaman · ' ELSE 'Shaman · ' END
            ELSE '' END||period_name||' · '||to_char(cutoff_at AT TIME ZONE 'UTC','YYYY-MM-DD')||
        CASE WHEN @locale='fr' THEN ' · sur ' ELSE ' · of ' END||population,rank::text,false
    FROM records WHERE scope IN ('global','mage','warrior','shaman')
    UNION ALL
    SELECT v.number,NULL,v.value,false FROM seasons
    CROSS JOIN LATERAL (VALUES (22,top_fifty::text),(23,podiums::text),(24,wins::text)) v(number,value)
    UNION ALL
    SELECT 25,NULL,(count(*) FILTER(WHERE rank<=50))::text,NOT bool_and(complete)
    FROM daily HAVING count(*)>0
    UNION ALL
    SELECT 26,NULL,max(gain)::text,false FROM weekly
)
SELECT number,label,value,partial FROM metrics WHERE value IS NOT NULL AND EXISTS (SELECT FROM hero)
ORDER BY number,label;
