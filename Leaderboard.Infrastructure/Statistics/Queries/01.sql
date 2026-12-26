-- Positions must be computed over the whole population before selecting the hero.
WITH hero AS MATERIALIZED (
    SELECT h.hero_id,h.total_xp,h.level,h.last_activity_at,h.score,s.ranking_rules,s.consolidated_until
    FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id=s.active_generation_id
    WHERE h.hero_id=@hero AND h.player_id=@player
), components AS MATERIALIZED (
    SELECT * FROM warehouse_score_components WHERE hero_id=@hero
), coverage AS (
    SELECT coalesce(bool_and(covered OR weight=0),false)
        AND sum(points)=(SELECT score FROM hero) AS reliable FROM components
), positions AS MATERIALIZED (
    SELECT r.snapshot_id,r.period_id,r.kind,r.scope,r.cutoff_at,r.start_at,r.end_at,r.rank,r.population,
        r.revision,r.complete,r.final,l.snapshot_id=r.snapshot_id AS latest,
        r.start_at<=h.consolidated_until AND h.consolidated_until<r.end_at AS current_period,
        @labels->'periods'->>r.kind AS period_name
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
), metrics(metric_key,label,value,partial) AS (
    SELECT v.metric_key,NULL::text,v.value,v.partial
    FROM hero h CROSS JOIN coverage c
    LEFT JOIN warehouse_rank_statistics r ON r.hero_id=h.hero_id
    LEFT JOIN warehouse_run_statistics g ON g.hero_id=h.hero_id
    LEFT JOIN warehouse_ranking_run_scores a ON a.hero_id=h.hero_id
    CROSS JOIN LATERAL (VALUES
        ('score',h.score::text,NOT c.reliable),
        ('total-xp',h.total_xp::text,false),
        ('level',h.level::text,false),
        ('win-rate',(g.dungeons_completed::numeric/nullif(g.games_completed,0))::text,false),
        ('last-activity',to_char(h.last_activity_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),false),
        ('rank',r.rank::text,NOT c.reliable),
        ('class_rank',r.class_rank::text,NOT c.reliable),
        ('ranked_heroes',r.ranked_heroes::text,NOT c.reliable),
        ('share_outranked',((r.ranked_heroes-r.rank)::numeric/nullif(r.ranked_heroes-1,0))::text,NOT c.reliable),
        ('points_to_next',r.points_to_next::text,NOT c.reliable),
        ('points_to_top_50',r.points_to_top_50::text,NOT c.reliable),
        ('score_per_run',a.score_per_run::text,NOT c.reliable)
    ) v(metric_key,value,partial)
    UNION ALL
    SELECT 'score_breakdown',names.label||' ('||c.value||' × '||c.weight||')',c.points::text,NOT c.covered
    FROM components c JOIN jsonb_each_text(@labels->'scoreComponents') AS names(key,label) USING (key)
    UNION ALL
    SELECT v.metric_key,p.period_name,v.value,NOT p.complete
    FROM warehouse_ranking_current_periods c JOIN positions p USING(snapshot_id)
    CROSS JOIN LATERAL (VALUES
        ('period_score',c.period_score::text),('period_xp',c.period_xp::text),('period_wins',c.period_wins::text),
        ('period_runs',c.period_runs::text),('period_win_rate',(c.period_wins::numeric/nullif(c.period_runs,0))::text)
    ) v(metric_key,value)
    WHERE c.hero_id=@hero AND p.scope='global' AND p.kind IN ('week','season')
    UNION ALL
    SELECT 'rank_delta',p.period_name,(prior.rank-p.rank)::text,NOT (p.complete AND prior.complete)
    FROM positions p JOIN positions prior ON prior.period_id=p.period_id AND prior.scope=p.scope
        AND prior.revision=p.revision-1
    WHERE p.scope='global' AND p.current_period AND p.latest
    UNION ALL
    SELECT CASE WHEN scope='global' THEN 'best_rank' ELSE 'best_class_rank' END,
        coalesce((@labels->'classes'->>scope)||' · ','')||
        period_name||' · '||to_char(cutoff_at AT TIME ZONE 'UTC','YYYY-MM-DD')||
        ' · of '||population,rank::text,false
    FROM records WHERE scope IN ('global','mage','warrior','shaman')
    UNION ALL
    SELECT v.metric_key,NULL,v.value,false FROM seasons
    CROSS JOIN LATERAL (VALUES ('top_50_finishes',top_fifty::text),('podium_finishes',podiums::text),('seasons_won',wins::text)) v(metric_key,value)
    UNION ALL
    SELECT 'top_50_days',NULL,(count(*) FILTER(WHERE rank<=50))::text,NOT bool_and(complete)
    FROM daily HAVING count(*)>0
    UNION ALL
    SELECT 'best_rank_gain',NULL,max(gain)::text,false FROM weekly
)
SELECT metric_key,label,value,partial FROM metrics WHERE value IS NOT NULL AND EXISTS (SELECT FROM hero)
ORDER BY metric_key,label;
