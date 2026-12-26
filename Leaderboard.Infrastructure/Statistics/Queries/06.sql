-- A queue search, joining a lobby and launching a run are distinct observations.
WITH hero AS (
    SELECT h.hero_id FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id=s.active_generation_id
    WHERE h.hero_id=@hero AND h.player_id=@player
), runs AS MATERIALIZED (
    SELECT r.started_at,r.message_id,r.dungeon_id,r.game_session_id,r.status,r.personal_outcome,
        CASE WHEN r.origin IN ('manual','matchmaking') THEN r.origin END AS origin
    FROM warehouse_ranking_run_context r
    WHERE r.hero_id=@hero AND r.player_id=@player
), recent AS (
    SELECT to_char(r.started_at AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI:SS "UTC"')||
            ' · #'||row_number() OVER (ORDER BY r.started_at,r.message_id) AS run_label,
        l.lobby_wait_time,count(*) OVER ()>100 AS truncated
    FROM runs r JOIN warehouse_lobby_runs l USING(dungeon_id,game_session_id)
    WHERE l.hero_id=@hero ORDER BY r.started_at DESC,r.message_id DESC LIMIT 100
), matchmaking AS (
    SELECT count(*) FILTER(WHERE origin='matchmaking') AS launches,
        count(*) FILTER(WHERE origin='matchmaking' AND personal_outcome='victory') AS wins,
        count(*) FILTER(WHERE origin IS NOT NULL AND status='complete') AS outcomes,
        count(origin)<count(*) AS missing_origin,bool_or(status='incomplete') AS disputed
    FROM runs HAVING count(origin)>0
), metrics(metric_key,label,value,partial) AS (
    SELECT v.metric_key,NULL::text,v.value,false
    FROM warehouse_lobby_statistics CROSS JOIN LATERAL (VALUES
        ('lobbies_joined',lobbies_joined::text),('lobbies_created',lobbies_created::text),('lobbies_as_guest',lobbies_as_guest::text),
        ('distinct_lobbies',distinct_lobbies::text),('lobby_rejoins',lobby_rejoins::text)
    ) v(metric_key,value) WHERE hero_id=@hero
    UNION ALL
    SELECT 'lobby_departures',coalesce(@labels->'departures'->>leave_reason::text,@labels->'departures'->>'default'),
        lobby_departures::text,EXISTS (
        SELECT FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
        WHERE f.hero_id=@hero AND f.action_type='player.game-session-participant-left'
            AND (f.evidence->>'phase' IS NULL
                OR (f.evidence->>'phase'='lobby' AND f.evidence->>'transitionSeq' IS NULL))
    )
    FROM warehouse_ranking_lobby_departures WHERE hero_id=@hero
    UNION ALL
    SELECT 'lobby_start_rate',NULL,lobby_start_rate::text,false FROM warehouse_lobby_start_rates WHERE hero_id=@hero
    UNION ALL
    SELECT 'lobby_wait_time',run_label,extract(epoch FROM lobby_wait_time)::text,
        truncated OR bool_or(lobby_wait_time IS NULL) OVER () FROM recent
    UNION ALL
    -- Player's HeroRankScale rounds the percentage to the nearest even integer.
    -- The API transports rates in [0,1], including 1 for an unranked hero.
    SELECT 'matchmaking_percentile',NULL,(CASE WHEN r.rank IS NULL THEN 1 WHEN r.ranked_heroes=1 THEN 0
        ELSE round((r.rank-1)*100::float8/(r.ranked_heroes-1))::int/100.0 END)::text,false
    FROM hero h LEFT JOIN warehouse_rank_statistics r USING(hero_id)
    UNION ALL
    SELECT 'matchmaking_wait',NULL,extract(epoch FROM matchmaking_wait)::text,false
    FROM warehouse_matchmaking_statistics WHERE hero_id=@hero
    UNION ALL
    SELECT 'matchmaking_runs',NULL,launches::text,missing_origin FROM matchmaking
    UNION ALL
    SELECT 'matchmaking_wins',NULL,wins::text,missing_origin OR disputed FROM matchmaking WHERE outcomes>0
)
SELECT metric_key,label,value,partial FROM metrics WHERE value IS NOT NULL AND EXISTS (SELECT FROM hero)
ORDER BY metric_key,label DESC;
