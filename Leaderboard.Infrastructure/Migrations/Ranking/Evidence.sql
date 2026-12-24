-- Historical raw facts remain immutable. The new projections only need SQL.
ALTER TABLE warehouse_action_facts ADD COLUMN evidence jsonb;
CREATE INDEX ix_fact_completions ON warehouse_action_facts(generation_id, (evidence->>'dungeonAcceptanceId'), hero_id)
    WHERE action_type='combat.combat-completed';

CREATE TABLE combat_acceptances (
    combat_id uuid NOT NULL, acceptance_id uuid NOT NULL, hero_id uuid NOT NULL, player_id uuid NOT NULL,
    run_id uuid NOT NULL, session_id uuid NOT NULL, encounter_id text NOT NULL, floor int NOT NULL,
    won boolean NOT NULL, ended_at timestamptz NOT NULL, checked_at timestamptz NOT NULL, left_at timestamptz,
    present boolean NOT NULL, knocked_out boolean NOT NULL, state_known boolean NOT NULL, reason text NOT NULL,
    decision_version int NOT NULL DEFAULT 1, resolution_seq bigint NOT NULL, time_origin text NOT NULL,
    published boolean NOT NULL DEFAULT false, PRIMARY KEY(combat_id,hero_id), UNIQUE(acceptance_id,hero_id)
);
CREATE INDEX ix_unpublished_acceptances ON combat_acceptances(combat_id) WHERE NOT published;

-- D04 is authoritative even when a victory is still waiting for R18. A C05
-- with no matching D04, conflicting bodies, wrong owner or unknown state awards nothing.
CREATE VIEW warehouse_ranking_fighters AS
WITH results AS (
    SELECT f.hero_id,f.player_id,f.evidence AS body,f.evidence->'result' AS result,
        f.evidence->>'dungeonAcceptanceId' AS receipt
    FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
    WHERE action_type='combat.combat-completed'
    GROUP BY f.hero_id,f.player_id,f.evidence
), verified AS (
    SELECT r.*,h, count(*) OVER (PARTITION BY receipt,hero_id) AS copies
    FROM results r CROSS JOIN LATERAL jsonb_array_elements(body->'heroes') h
    WHERE h->>'heroId'=hero_id
)
SELECT a.combat_id,a.run_id,a.session_id,a.hero_id::text AS hero_id,a.floor,a.won AS team_won,
    a.ended_at,a.state_known,a.knocked_out,a.reason,a.resolution_seq,a.acceptance_id,
    a.present AND a.state_known AND a.won AND NOT a.knocked_out AS personal_win,
    r.receipt IS NOT NULL AS confirmed,
    r.receipt IS NOT NULL AND a.reason='standing' AND (r.h->>'eligible')::boolean AS credited,
    (r.h->>'hpEnd')::bigint AS hp_end,(r.result->>'turnCount')::bigint AS turns,
    a.ended_at-(r.result->>'startedAt')::timestamptz AS duration, r.result->'monsterResults' AS monsters
FROM combat_acceptances a
LEFT JOIN verified r ON r.copies=1 AND r.receipt=a.acceptance_id::text AND r.hero_id=a.hero_id::text
    AND r.player_id=a.player_id::text AND r.result->>'combatId'=a.combat_id::text
    AND r.result->>'dungeonId'=a.run_id::text AND r.result->>'gameSessionId'=a.session_id::text
    AND r.body->>'encounterId'=a.encounter_id AND a.state_known
    AND (r.h->>'knockedOut')::boolean=a.knocked_out
    AND (r.result->>'endedAt')::timestamptz=a.ended_at
    AND (r.result->>'outcome'='COMBAT_OUTCOME_WON')=a.won
    AND (NOT a.won OR r.body ? 'rewardsConfirmationId')
WHERE a.published;

CREATE VIEW warehouse_ranking_monsters AS
SELECT f.hero_id,f.combat_id,f.run_id,f.session_id,f.ended_at,f.duration,
       m->'monster'->>'monsterTypeId' AS monster_type, (m->'monster'->>'level')::bigint AS monster_level,
       m->'monster'->>'rank' AS rank, f.credited AND m->>'outcome'='MONSTER_OUTCOME_DEFEATED' AS killed
FROM warehouse_ranking_fighters f CROSS JOIN LATERAL jsonb_array_elements(f.monsters) m;

CREATE VIEW warehouse_ranking_kills AS
SELECT hero_id,combat_id,run_id,session_id,ended_at,
    count(*) FILTER(WHERE killed AND rank='MONSTER_RANK_BOSS') AS bosses_killed,
    count(*) FILTER(WHERE killed AND rank='MONSTER_RANK_MINI_BOSS') AS secondary_bosses_killed,
    count(*) FILTER(WHERE killed AND rank='MONSTER_RANK_NORMAL') AS normal_monsters_defeated,
    count(*) FILTER(WHERE killed) AS monsters_defeated, bool_or(rank='MONSTER_RANK_BOSS') AS boss_fight
FROM warehouse_ranking_monsters GROUP BY hero_id,combat_id,run_id,session_id,ended_at;

CREATE VIEW warehouse_ranking_combat_statistics AS
WITH streaks AS (
    SELECT f.*,k.boss_fight,k.bosses_killed,k.secondary_bosses_killed,k.normal_monsters_defeated,k.monsters_defeated,
        count(*) FILTER (WHERE NOT personal_win) OVER (PARTITION BY hero_id ORDER BY ended_at,resolution_seq,combat_id) AS losses,
        count(*) OVER run AS fights, sum(k.bosses_killed) OVER run AS run_bosses
    FROM warehouse_ranking_fighters f LEFT JOIN warehouse_ranking_kills k USING(hero_id,combat_id,run_id,session_id,ended_at)
    WINDOW run AS (PARTITION BY hero_id,run_id,session_id)
), sequences AS (
    SELECT *,count(*) FILTER(WHERE personal_win) OVER (PARTITION BY hero_id,losses) AS streak FROM streaks
)
SELECT s.hero_id,count(*) AS combats_fought,count(*) FILTER(WHERE personal_win) AS combats_won,
    count(*) FILTER(WHERE NOT s.team_won OR state_known AND knocked_out) AS combats_lost,
    avg(personal_win::int) AS combat_win_rate,count(*) FILTER(WHERE knocked_out AND state_known) AS knockouts,
    avg(knocked_out::int) FILTER(WHERE state_known) AS knockout_rate,
    count(*) FILTER(WHERE s.team_won AND state_known AND knocked_out) AS combat_team_only_wins,
    max(fights) FILTER(WHERE r.status='complete') AS max_combats_in_run,max(streak) AS best_combat_streak,
    sum(duration) AS combat_time,avg(duration) AS avg_combat_time,sum(turns) AS combat_turns,
    avg(turns) FILTER(WHERE credited) AS avg_turns_to_win,min(turns) FILTER(WHERE credited) AS fewest_turns_win,
    count(*) FILTER(WHERE credited AND hp_end=1) AS one_hp_wins,
    sum(bosses_killed) AS bosses_killed,sum(secondary_bosses_killed) AS secondary_bosses_killed,
    sum(normal_monsters_defeated) AS normal_monsters_defeated,sum(monsters_defeated) AS monsters_defeated,
    max(monsters_defeated) FILTER(WHERE credited) AS largest_pack_defeated,count(*) FILTER(WHERE boss_fight) AS boss_fights,
    avg(personal_win::int) FILTER(WHERE boss_fight) AS boss_win_rate,max(run_bosses) AS max_bosses_per_run,
    bool_and(confirmed) AS complete
FROM sequences s LEFT JOIN warehouse_run_evidence r ON r.dungeon_id=s.run_id AND r.game_session_id=s.session_id
GROUP BY s.hero_id;

CREATE VIEW warehouse_ranking_combat_floors AS
SELECT hero_id,floor,count(*) FILTER(WHERE personal_win) AS combat_wins_by_floor,
       count(*) FILTER(WHERE state_known AND knocked_out) AS knockout_floor
FROM warehouse_ranking_fighters GROUP BY hero_id,floor;

CREATE VIEW warehouse_ranking_bestiary AS
SELECT hero_id,monster_type,count(*) AS monster_kills_by_type,
       max(monster_level) AS highest_monster_level,bool_or(rank='MONSTER_RANK_BOSS') AS boss
FROM warehouse_ranking_monsters WHERE killed GROUP BY hero_id,monster_type;
CREATE VIEW warehouse_ranking_monster_statistics AS
SELECT hero_id,count(*) AS monster_types_defeated,count(*) FILTER(WHERE boss) AS distinct_bosses,
    max(highest_monster_level) AS highest_monster_level FROM warehouse_ranking_bestiary GROUP BY hero_id;

CREATE VIEW warehouse_ranking_run_context AS
WITH runs AS (
    SELECT r.*, (f.evidence->>'dungeonLevel')::int AS run_difficulty,
        (a->>'dungeonLevelAtStart')::int AS level_at_start,f.evidence->>'origin' AS origin,
        personal_outcome='victory' AS win,
        (SELECT count(DISTINCT b->>'classCode') FROM jsonb_array_elements(f.evidence->'roster') b
          WHERE b->>'classCode' IN ('mage','shaman','warrior')) AS classes,
        jsonb_array_length(f.evidence->'roster')=r.party_size AND NOT EXISTS
            (SELECT FROM jsonb_array_elements(f.evidence->'roster') b WHERE b->>'classCode' NOT IN ('mage','shaman','warrior')) AS classes_known
    FROM warehouse_hero_runs r
    JOIN warehouse_action_facts f ON f.message_id=r.message_id AND f.hero_id=r.hero_id
    JOIN warehouse_state s ON s.history_generation_id=f.generation_id
    LEFT JOIN LATERAL jsonb_array_elements(f.evidence->'roster') a ON a->>'heroId'=r.hero_id
), terminals AS (
    SELECT DISTINCT message_id,evidence FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
    WHERE f.action_type='dungeon.dungeon-run-ended' AND f.evidence->>'complete'='true'
)
SELECT r.*, row_number() OVER (PARTITION BY hero_id,run_difficulty ORDER BY started_at,r.message_id) AS attempt,
    party_size>1 AND win AND jsonb_array_length(t.evidence->'evidence')=party_size
     AND NOT EXISTS (SELECT FROM runs b WHERE b.message_id=r.message_id AND NOT EXISTS (
         SELECT FROM jsonb_array_elements(t.evidence->'evidence') e WHERE e->>'heroId'=b.hero_id
         AND e->>'finalState'=CASE WHEN b.hero_id=r.hero_id THEN 'standing' ELSE 'ko' END))
    AS last_survivor
FROM runs r LEFT JOIN terminals t ON t.message_id::text=r.end_message_id;

CREATE VIEW warehouse_ranking_difficulty_breakdown AS
SELECT hero_id,run_difficulty,count(*) FILTER(WHERE win) AS difficulty_wins,avg(win::int) AS difficulty_win_rate
FROM warehouse_ranking_run_context WHERE run_difficulty IS NOT NULL GROUP BY hero_id,run_difficulty;
CREATE VIEW warehouse_ranking_difficulty_statistics AS
SELECT hero_id,max(run_difficulty) AS highest_difficulty_played,max(run_difficulty) FILTER(WHERE win) AS highest_difficulty_won,
    CASE WHEN bool_and(run_difficulty IS NOT NULL AND level_at_start IS NOT NULL) THEN count(*) FILTER(WHERE win AND run_difficulty>level_at_start) END AS above_level_wins,
    max(run_difficulty-level_at_start) FILTER(WHERE win AND run_difficulty>level_at_start) AS max_difficulty_gap_won,
    count(*) FILTER(WHERE win AND attempt=1 AND run_difficulty IS NOT NULL) AS first_try_difficulties,
    count(*) FILTER(WHERE last_survivor) AS last_survivor_wins,
    count(*) FILTER(WHERE win AND classes=3 AND classes_known) AS mixed_class_wins,
    count(*) FILTER(WHERE win AND party_size>1 AND classes=1 AND classes_known) AS same_class_wins,
    count(*) FILTER(WHERE origin='matchmaking') AS matchmaking_runs,
    count(*) FILTER(WHERE win AND origin='matchmaking') AS matchmaking_wins
FROM warehouse_ranking_run_context GROUP BY hero_id;

CREATE VIEW warehouse_ranking_fastest_boss AS
SELECT m.hero_id,m.monster_type,r.run_difficulty,r.party_size,min(m.duration) AS fastest_boss
FROM warehouse_ranking_monsters m JOIN warehouse_ranking_run_context r ON (r.hero_id,r.dungeon_id,r.game_session_id)=(m.hero_id,m.run_id,m.session_id)
WHERE killed AND rank='MONSTER_RANK_BOSS' GROUP BY m.hero_id,m.monster_type,r.run_difficulty,r.party_size;

CREATE VIEW warehouse_ranking_hero_progression AS
WITH observations AS (
    SELECT DISTINCT ON (hero_id,action_type,evidence->>'runId',CASE WHEN evidence->>'reason'='baseline' THEN occurred_at END)
           hero_id,action_type,occurred_at,message_id,evidence,
           coalesce(evidence->>'dungeonLevelAfter',evidence->>'initialDungeonLevel')::bigint AS difficulty
    FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
    WHERE action_type IN ('player.hero-created','player.dungeon-progress-recorded')
    ORDER BY 1,2,evidence->>'runId',CASE WHEN evidence->>'reason'='baseline' THEN occurred_at END,occurred_at,message_id
)
SELECT hero_id,min(occurred_at) FILTER(WHERE action_type='player.hero-created') AS hero_created_at,
       (array_agg(difficulty ORDER BY occurred_at DESC,message_id DESC) FILTER(WHERE difficulty IS NOT NULL))[1] AS dungeon_level,
       sum(greatest(0,difficulty-(evidence->>'dungeonLevelBefore')::bigint)) FILTER(WHERE evidence->>'eligible'='true') AS difficulty_levels_gained
FROM observations GROUP BY hero_id;
CREATE VIEW warehouse_ranking_lobby_departures AS
SELECT hero_id,leave_reason,count(DISTINCT (game_session_id,evidence->>'transitionSeq')) AS lobby_departures
FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
WHERE action_type='player.game-session-participant-left' AND evidence->>'phase'='lobby' AND evidence ? 'transitionSeq'
GROUP BY hero_id,leave_reason;
