CREATE OR REPLACE VIEW warehouse_activity_runs AS
WITH records AS (
    SELECT d.run_id,d.hero_id,d.b->>'policy_version' AS policy_version,d.b->>'state' AS state,
        (d.b->>'interval_seq')::bigint AS seq,(d.b->>'started_at')::timestamptz AS lo,
        (d.b->>'ended_at')::timestamptz AS hi
    FROM warehouse_details d JOIN warehouse_context_streams s USING(run_id,event)
    JOIN warehouse_detail_runs r USING(run_id,hero_id)
    WHERE d.event='D13' AND s.complete AND r.ended
), ordered AS (
    SELECT *,lag(hi) OVER timeline AS prior_end,row_number() OVER timeline AS position
    FROM records WINDOW timeline AS (PARTITION BY run_id,hero_id ORDER BY seq)
), terminals AS (
    SELECT DISTINCT message_id,evidence FROM warehouse_action_facts f
    JOIN warehouse_state s ON s.history_generation_id=f.generation_id
    WHERE f.action_type='dungeon.dungeon-run-ended'
), bounds AS (
    SELECT r.dungeon_id::text AS run_id,r.hero_id,r.started_at,r.run_ended_at,
           coalesce((a->>'presenceUntil')::timestamptz,r.run_ended_at) AS present_until
    FROM warehouse_hero_runs r JOIN terminals t ON t.message_id::text=r.end_message_id
    LEFT JOIN LATERAL jsonb_array_elements(t.evidence->'evidence') a ON a->>'heroId'=r.hero_id
    WHERE r.status='complete'
)
SELECT run_id,hero_id,min(policy_version) AS policy_version,
       sum(CASE WHEN state='active' THEN hi-lo ELSE interval '0' END) AS active_run_time
FROM ordered JOIN bounds USING(run_id,hero_id)
GROUP BY run_id,hero_id,started_at,present_until,run_ended_at
-- D13 truncates to microseconds. The original D01/D02 timestamps can round up in PostgreSQL.
HAVING abs(extract(epoch FROM min(lo)-started_at))<=0.000001
   AND abs(extract(epoch FROM max(hi)-present_until))<=0.000001
   AND present_until<=run_ended_at+interval '1 microsecond'
   AND bool_and(seq=position AND hi>lo AND (position=1 OR lo=prior_end)
    AND state IN ('active','waiting','paused','ghost') AND policy_version='1');

CREATE OR REPLACE VIEW warehouse_hero_runs AS
WITH gains AS (
    SELECT run_id,session_id,hero_id::text AS hero_id,sum(amount) AS run_xp
    FROM hero_xp_awards WHERE combat_id IS NOT NULL GROUP BY run_id,session_id,hero_id
)
SELECT r.dungeon_id,r.game_session_id,f.message_id,r.end_message_id,f.hero_id,f.player_id,
       r.started_at, r.ended_at AS run_ended_at, f.initial_floor, r.final_floor, r.party_size,
       r.team_won, r.team_won AND r.starters <@ r.finishers AND r.finishers <@ r.starters AS all_won, r.status, r.reason,
       1 AS outcome_policy_version,
       CASE WHEN r.status='complete' THEN
           CASE WHEN r.abandoned THEN 'abandoned'
                WHEN r.team_won AND f.hero_id = ANY(r.finishers) THEN 'victory'
                ELSE 'defeat' END END AS personal_outcome,
       CASE WHEN r.status='complete' THEN r.ended_at-r.started_at END AS run_duration,
       x.run_xp IS NOT NULL AS has_observed_credit, coalesce(x.run_xp,0) AS run_xp
FROM warehouse_run_evidence r
JOIN warehouse_active_facts f USING (dungeon_id,game_session_id)
LEFT JOIN gains x ON (x.run_id,x.session_id,x.hero_id)=(f.dungeon_id,f.game_session_id,f.hero_id)
WHERE f.won IS NULL AND r.starts=1;

CREATE OR REPLACE VIEW warehouse_run_statistics AS
WITH ordered AS (
    SELECT *, personal_outcome='victory' AS win, party_size=1 AS solo,
        row_number() OVER timeline AS attempt,
        lag(personal_outcome) OVER timeline AS previous_outcome,
        count(*) FILTER (WHERE personal_outcome <> 'victory') OVER timeline AS losses,
        count(*) FILTER (WHERE personal_outcome <> 'victory') OVER
            (PARTITION BY hero_id, party_size=1 ORDER BY run_ended_at,end_message_id) AS mode_losses,
        count(*) FILTER (WHERE personal_outcome='victory') OVER
            (PARTITION BY hero_id, (run_ended_at AT TIME ZONE 'UTC')::date) AS daily_wins
    FROM warehouse_hero_runs WHERE status='complete'
    WINDOW timeline AS (PARTITION BY hero_id ORDER BY run_ended_at,end_message_id)
), sequences AS (
    SELECT *, count(*) OVER (PARTITION BY hero_id) - attempt AS newer,
        count(*) FILTER (WHERE win) OVER (PARTITION BY hero_id,losses) AS streak,
        count(*) FILTER (WHERE win) OVER (PARTITION BY hero_id,solo,mode_losses) AS mode_streak
    FROM ordered
)
SELECT hero_id, count(*) AS games_completed, count(*) FILTER (WHERE win) AS dungeons_completed,
    count(*) FILTER (WHERE personal_outcome='defeat') AS runs_lost,
    count(*) FILTER (WHERE personal_outcome='abandoned') AS runs_abandoned,
    max(final_floor) AS deepest_floor, max(run_ended_at) AS last_run_at,
    avg((personal_outcome='defeat')::int) AS loss_rate,
    avg((personal_outcome='abandoned')::int) AS abandonment_rate,
    avg(win::int) FILTER (WHERE personal_outcome <> 'abandoned') AS decided_win_rate,
    max(run_ended_at) FILTER (WHERE win) AS last_win_at,
    min(run_ended_at) FILTER (WHERE win) AS first_win_at,
    min(attempt) FILTER (WHERE win) AS attempts_to_first_win,
    max(streak) FILTER (WHERE newer=0) AS current_win_streak,
    max(streak) AS best_win_streak,
    count(*) FILTER (WHERE previous_outcome='defeat' AND win) AS recovery_wins,
    avg(win::int) FILTER (WHERE newer<10) AS last_ten_win_rate,
    max(daily_wins) AS wins_per_day_best, avg(final_floor) AS avg_final_floor,
    sum(run_duration) AS total_run_time,
    percentile_cont(0.5) WITHIN GROUP (ORDER BY run_duration) FILTER (WHERE win) AS median_win_time,
    min(run_duration) FILTER (WHERE win) AS fastest_win, max(run_duration) AS longest_run,
    max(run_xp) AS best_run_xp, avg(run_xp) AS avg_run_xp,
    sum(run_xp) FILTER (WHERE personal_outcome='defeat') AS xp_on_losses,
    sum(run_xp) FILTER (WHERE personal_outcome='abandoned') AS xp_on_abandonment,
    sum(run_xp) FILTER (WHERE run_duration > interval '0') * 3600
        / nullif(sum(extract(epoch FROM run_duration)),0) AS xp_per_hour,
    count(*) FILTER (WHERE solo) AS solo_completed, count(*) FILTER (WHERE NOT solo) AS party_completed,
    count(*) FILTER (WHERE solo AND win) AS solo_wins, count(*) FILTER (WHERE NOT solo AND win) AS party_wins,
    avg(win::int) FILTER (WHERE solo) AS solo_win_rate, avg(win::int) FILTER (WHERE NOT solo) AS party_win_rate,
    count(*) FILTER (WHERE NOT solo AND all_won) AS full_party_wins,
    count(*) FILTER (WHERE team_won AND NOT win) AS team_won_without_hero,
    max(mode_streak) FILTER (WHERE solo) AS best_solo_streak,
    max(mode_streak) FILTER (WHERE NOT solo) AS best_party_streak
FROM sequences GROUP BY hero_id;

CREATE OR REPLACE VIEW warehouse_ranking_achievements AS
WITH current_rules AS (
    SELECT e.*,s.active_generation_id AS current_cohort FROM warehouse_ranking_evaluations e CROSS JOIN warehouse_state s WHERE e.superseded_by IS NULL
)
SELECT coalesce(e.hero_id,g.hero_id) AS hero_id,r.achievement_id,r.label,r.stat_key,r.version,r.target,
       coalesce(g.observed_value,e.measured_value) AS value,(g.hero_id IS NOT NULL OR e.complete) AS complete,
       g.first_granted_at AS achievement_unlocked_at,e.hero_id IS NULL AS retired,
       a.achievement_unlock_rate,CASE WHEN g.hero_id IS NOT NULL THEN 1.0 WHEN e.complete THEN least(1.0,e.measured_value::numeric/r.target) END AS achievement_progress
FROM current_rules e FULL JOIN warehouse_ranking_grants g ON g.hero_id=e.hero_id AND g.achievement_id=e.achievement_id
JOIN warehouse_ranking_rules r ON r.achievement_id=coalesce(e.achievement_id,g.achievement_id) AND r.version=coalesce(g.rule_version,e.version)
LEFT JOIN warehouse_ranking_achievement_rates a ON a.cohort_id=e.current_cohort AND a.achievement_id=e.achievement_id AND a.version=e.version;

CREATE OR REPLACE FUNCTION warehouse_ranking_evaluate(g uuid, cutoff timestamptz, observed timestamptz)
RETURNS void LANGUAGE plpgsql SET jit=off AS $$
BEGIN
    -- Keep only state transitions in the per-hero journal. A new publication
    -- freezes its own denominator, including heroes who unlocked nothing.
    CREATE TEMP TABLE evaluation_batch ON COMMIT DROP AS
    WITH terminal AS MATERIALIZED (
        SELECT DISTINCT message_id::text AS end_id,evidence FROM warehouse_action_facts f
        JOIN warehouse_state s ON s.history_generation_id=f.generation_id
        WHERE f.action_type='dungeon.dungeon-run-ended' AND f.evidence->>'complete'='true'
    ), verified AS (
        SELECT hero_id,count(*) FILTER(WHERE all_won AND party_size>1 AND
            jsonb_array_length(evidence->'evidence')=party_size AND NOT EXISTS
            (SELECT FROM jsonb_array_elements(evidence->'evidence') e WHERE e->>'finalState'<>'standing')) AS all_home,
            bool_and(end_id IS NOT NULL AND jsonb_array_length(evidence->'evidence')=party_size) AS has_evidence
        FROM warehouse_hero_runs LEFT JOIN terminal ON end_message_id=end_id WHERE status='complete' GROUP BY hero_id
    ), podiums AS (
        SELECT s.hero_id,count(*) FILTER(WHERE rank<=3 AND population>=3) AS podiums
        FROM warehouse_ranking_snapshots s JOIN warehouse_ranking_latest p USING(snapshot_id)
        WHERE s.scope='global' AND s.kind='season' AND s.final AND s.complete AND s.sort_key='score' GROUP BY s.hero_id
    ), measures AS MATERIALIZED (
        SELECT h.hero_id,h.total_xp,h.level,a.dungeons_started,r.dungeons_completed,r.games_completed,
               x.max_levels_per_award,r.best_run_xp,
               CASE WHEN a.disputed_runs+a.runs_awaiting_result=0 THEN r.best_win_streak END AS best_win_streak,
               CASE WHEN a.disputed_runs+a.runs_awaiting_result=0 THEN r.recovery_wins END AS recovery_wins,
               r.solo_wins,r.party_wins,CASE WHEN v.has_evidence THEN v.all_home END AS full_party_wins,
               CASE WHEN v.has_evidence THEN d.last_survivor_wins END AS last_survivor_wins,
               t.winning_teammates,t.wins_with_same_teammate,b.hosted_wins,d.highest_difficulty_won,d.above_level_wins,
               CASE WHEN c.complete THEN c.bosses_killed END AS bosses_killed,
               CASE WHEN c.complete THEN c.secondary_bosses_killed END AS secondary_bosses_killed,
               CASE WHEN c.complete THEN m.monster_types_defeated END AS monster_types_defeated,
               CASE WHEN c.complete THEN c.one_hp_wins END AS one_hp_wins,p.podiums AS podium_finishes
        FROM warehouse_hero_rankings h LEFT JOIN warehouse_run_starts a USING(hero_id)
        LEFT JOIN warehouse_run_statistics r USING(hero_id) LEFT JOIN verified v USING(hero_id)
        LEFT JOIN warehouse_xp_statistics x USING(hero_id) LEFT JOIN warehouse_teammate_statistics t USING(hero_id)
        LEFT JOIN warehouse_host_statistics b USING(hero_id) LEFT JOIN warehouse_ranking_difficulty_statistics d USING(hero_id)
        LEFT JOIN warehouse_ranking_combat_statistics c USING(hero_id) LEFT JOIN warehouse_ranking_monster_statistics m USING(hero_id)
        LEFT JOIN podiums p USING(hero_id)
        WHERE h.generation_id=g
    )
    SELECT m.hero_id,r.achievement_id,r.version,v.amount
    FROM measures m LEFT JOIN warehouse_advanced_progress p USING(hero_id) CROSS JOIN warehouse_ranking_rules r
    CROSS JOIN LATERAL (SELECT ((to_jsonb(m) || coalesce(to_jsonb(p),'{}'::jsonb))->>replace(r.stat_key,'-','_'))::bigint AS amount) v
    WHERE r.active_from<=cutoff AND (r.retired_at IS NULL OR cutoff<r.retired_at)
        AND r.evidence_policy='verified' AND r.required_versions='{1}'::int[];
    UPDATE warehouse_ranking_evaluations e SET superseded_by=g
    WHERE e.superseded_by IS NULL AND NOT EXISTS (
        SELECT FROM evaluation_batch b WHERE (b.hero_id,b.achievement_id,b.version)=(e.hero_id,e.achievement_id,e.version)
        AND b.amount IS NOT DISTINCT FROM e.measured_value);
    INSERT INTO warehouse_ranking_evaluations(cohort_id,hero_id,achievement_id,version,as_of,eligible,measured_value,complete,period_id,coverage_status)
    SELECT g,b.hero_id,b.achievement_id,b.version,cutoff,true,b.amount,b.amount IS NOT NULL,'all-time',
           CASE WHEN b.amount IS NULL THEN 'missing_evidence' ELSE 'verified' END
    FROM evaluation_batch b WHERE NOT EXISTS (SELECT FROM warehouse_ranking_evaluations e
        WHERE (e.hero_id,e.achievement_id)=(b.hero_id,b.achievement_id) AND e.superseded_by IS NULL)
    ON CONFLICT DO NOTHING;
    DROP TABLE evaluation_batch;

    INSERT INTO warehouse_ranking_grants(hero_id,achievement_id,rule_version,first_granted_at,achieved_at,observed_value,evidence_id,generation_id,evidence_revision)
    SELECT e.hero_id,e.achievement_id,e.version,observed,cutoff,e.measured_value,e.evidence_id,g,1
    FROM warehouse_ranking_evaluations e JOIN warehouse_ranking_rules r USING(achievement_id,version)
    WHERE cohort_id=g AND eligible AND complete AND measured_value>=target
    ON CONFLICT DO NOTHING;
    INSERT INTO warehouse_ranking_achievement_rates
    SELECT g,e.achievement_id,e.version,count(*),count(holder.hero_id)::float8/nullif(count(*),0)
    FROM warehouse_ranking_evaluations e LEFT JOIN warehouse_ranking_grants holder
        ON holder.hero_id=e.hero_id AND holder.achievement_id=e.achievement_id
    WHERE e.eligible AND e.superseded_by IS NULL GROUP BY e.achievement_id,e.version
    ON CONFLICT DO NOTHING;
END $$;

CREATE OR REPLACE FUNCTION warehouse_ranking_capture(g uuid, cutoff timestamptz, observed timestamptz, rules text, covered boolean)
RETURNS void LANGUAGE plpgsql SET timezone='UTC' AS $$
BEGIN
    CREATE TEMP TABLE score_rows ON COMMIT DROP AS
    WITH amounts AS (
        SELECT kind,date_trunc(unit,at) AS start_at,span,c.hero_id,
            sum(xp)::bigint AS xp,sum(wins)::bigint AS wins,sum(runs)::bigint AS runs,max(at) AS activity,
            sum(bosses)::bigint AS bosses,sum(minis)::bigint AS minis
        FROM warehouse_ranking_contributions c
        CROSS JOIN (VALUES ('week','week',interval '7 days'),('season','quarter',interval '3 months')) p(kind,unit,span)
        WHERE at<=cutoff GROUP BY kind,date_trunc(unit,at),span,c.hero_id
    ), totals AS (
        SELECT a.kind,a.start_at,a.start_at+a.span AS end_at,a.hero_id,
            a.xp*coalesce(p.xp_weight,w.xp_weight)+a.wins*coalesce(p.win_weight,w.win_weight)
            +a.bosses*coalesce(p.boss_weight,w.boss_weight)+a.minis*coalesce(p.mini_weight,w.mini_weight) AS score,
            a.xp,a.wins,a.runs,a.activity,e.level AS frozen_level,e.class_code AS frozen_class
        FROM amounts a CROSS JOIN warehouse_ranking_weights w
        LEFT JOIN warehouse_ranking_latest p ON p.kind=a.kind AND p.start_at=a.start_at AND p.final
        LEFT JOIN warehouse_ranking_entries e ON e.snapshot_id=p.snapshot_id AND e.hero_id=a.hero_id
        WHERE (w.supported OR p.final) AND (a.runs>0 OR a.xp>0 OR a.bosses+a.minis>0)
        UNION ALL
        SELECT 'all-time','epoch'::timestamptz,'infinity'::timestamptz,h.hero_id,h.score,h.total_xp,
            coalesce(d.dungeons_completed,0),coalesce(d.games_completed,0),h.last_activity_at,NULL,NULL
        FROM warehouse_hero_rankings h LEFT JOIN warehouse_hero_dungeon_statistics d USING(generation_id,hero_id)
        WHERE h.generation_id=g AND (h.total_xp>0 OR h.score>0)
    )
    SELECT kind||':'||start_at::date AS period_id,t.kind,t.start_at,t.end_at,t.hero_id,t.score,t.xp,t.wins,t.runs,t.activity,
        coalesce(t.frozen_level,h.level) AS level,
        coalesce(t.frozen_class,CASE WHEN h.hero_class_id IN ('warrior','shaman','mage') THEN h.hero_class_id ELSE 'unknown' END) AS class_code
    FROM totals t JOIN warehouse_hero_rankings h ON h.generation_id=g AND h.hero_id=t.hero_id;

    WITH fingerprints AS (
        SELECT period_id,kind,start_at,end_at,md5(string_agg(md5(r::text),'' ORDER BY hero_id)) AS fingerprint
        FROM score_rows r GROUP BY period_id,kind,start_at,end_at
    ), candidates AS (
        SELECT * FROM fingerprints
        UNION ALL
        SELECT l.period_id,l.kind,l.start_at,l.end_at,'empty' FROM warehouse_ranking_latest l
        WHERE NOT EXISTS (SELECT FROM fingerprints f WHERE l.period_id=f.period_id)
    )
    , receipts AS MATERIALIZED (
        SELECT ended_at AS at,confirmed FROM warehouse_ranking_fighters
        UNION ALL
        SELECT (f.evidence->'result'->>'endedAt')::timestamptz,false
        FROM warehouse_action_facts f JOIN warehouse_state s ON s.history_generation_id=f.generation_id
        WHERE f.action_type='combat.combat-completed' AND NOT EXISTS (
            SELECT FROM combat_acceptances a WHERE a.acceptance_id::text=f.evidence->>'dungeonAcceptanceId'
                AND a.hero_id::text=f.hero_id AND published)
    ), assessed AS (
        SELECT c.*,CASE WHEN c.kind='all-time' THEN covered ELSE coalesce(
            (SELECT bool_and(confirmed) FROM receipts r WHERE r.at>=c.start_at AND r.at<c.end_at),false)
            END AS verified
        FROM candidates c
    )
    INSERT INTO warehouse_ranking_periods(generation_id,period_id,kind,start_at,end_at,cutoff_at,captured_at,rule_version,revision,final,complete,population_hash,
        xp_weight,win_weight,boss_weight,mini_weight)
    SELECT g,c.period_id,c.kind,c.start_at,c.end_at,cutoff,observed,CASE WHEN l.final THEN l.rule_version ELSE rules END,
        coalesce(l.revision,0)+1,c.end_at<=cutoff,c.verified,c.fingerprint,
        CASE WHEN l.final THEN l.xp_weight ELSE w.xp_weight END,CASE WHEN l.final THEN l.win_weight ELSE w.win_weight END,
        CASE WHEN l.final THEN l.boss_weight ELSE w.boss_weight END,CASE WHEN l.final THEN l.mini_weight ELSE w.mini_weight END
    FROM assessed c LEFT JOIN warehouse_ranking_latest l USING(period_id) CROSS JOIN warehouse_ranking_weights w
    WHERE l.snapshot_id IS NULL OR l.population_hash<>c.fingerprint OR (c.end_at<=cutoff)<>l.final
        OR (NOT l.final AND l.rule_version<>rules) OR l.complete<>c.verified OR (c.kind='all-time' AND l.cutoff_at::date<>cutoff::date);

    INSERT INTO warehouse_ranking_entries(snapshot_id,hero_id,class_code,score,xp,wins,runs,level,last_activity)
    SELECT p.snapshot_id,r.hero_id,r.class_code,r.score,r.xp,r.wins,r.runs,r.level,r.activity
    FROM warehouse_ranking_periods p JOIN score_rows r USING(period_id) WHERE p.generation_id=g;
    DROP TABLE score_rows;
END $$;

CREATE OR REPLACE VIEW warehouse_gear_statistics AS
WITH operations AS (
    SELECT *,sum(delta) OVER(PARTITION BY run_id,hero_id ORDER BY seq) AS occupied FROM warehouse_gear_operations
), slots AS (
    SELECT d.hero_id,count(DISTINCT slot->>'code') AS slots_used
    FROM warehouse_details d JOIN operations o USING(hero_id,run_id,seq)
    CROSS JOIN LATERAL jsonb_array_elements(d.b->'slots') slot
    WHERE d.event='R06' AND slot ? 'after_id' GROUP BY d.hero_id
)
SELECT hero_id,count(*) FILTER(WHERE change='equipped') AS equipment_changes,
    count(*) FILTER(WHERE replaced AND change='equipped') AS equipment_replacements,
    count(*) FILTER(WHERE change='unequipped') AS items_unequipped,max(slots_used) AS slots_used,
    count(DISTINCT item_id) FILTER(WHERE change='equipped') AS distinct_equipped_items,max(occupied) AS full_loadout
FROM operations LEFT JOIN slots USING(hero_id) GROUP BY hero_id;

CREATE OR REPLACE VIEW warehouse_initial_gear AS
SELECT i.run_id,i.hero_id,i.streams,d.b->'slots' AS slots
FROM warehouse_inventory_runs i JOIN warehouse_details d USING(run_id,hero_id)
WHERE d.event='R08' AND d.b->>'snapshot_id'=i.initial_snapshot_id AND d.b->>'complete'='true'
    AND jsonb_array_length(d.b->'allowed_slots')>0
    AND jsonb_array_length(d.b->'allowed_slots')=jsonb_array_length(d.b->'slots')
    AND jsonb_array_length(d.b->'allowed_slots')=(
        SELECT count(DISTINCT slot->>'slot') FROM jsonb_array_elements(d.b->'slots') slot
        WHERE (d.b->'allowed_slots') ? (slot->>'slot'));

CREATE OR REPLACE VIEW warehouse_run_proofs AS
WITH outside AS (
    SELECT run_id,hero_id,
        sum(greatest(0,(b->>'hp_before')::bigint-(b->>'hp_after')::bigint)) AS damage,
        sum(greatest(0,(b->>'hp_after')::bigint-(b->>'hp_before')::bigint)) AS healing,
        bool_or(b ? 'use_id' OR b->>'source_kind'='consumable') AS consumed
    FROM warehouse_details WHERE event='D11' GROUP BY run_id,hero_id
), battles AS (
    SELECT p.run_id,p.hero_id,count(*) FILTER(WHERE p.effects_ok) AS verified_effects,
        count(*) FILTER(WHERE p.items_ok) AS verified_items,sum(i.damage_taken) AS damage,sum(i.healing_received) AS healing
    FROM warehouse_fight_proof p LEFT JOIN warehouse_incoming i USING(run_id,combat_id,hero_id)
    GROUP BY p.run_id,p.hero_id
), winning AS (
    SELECT r.*,jsonb_array_length(summary->'expected_combat_ids') AS fights
    FROM warehouse_detail_runs r WHERE ended AND won AND all_combats AND r.streams->>'D11'='true'
    AND NOT EXISTS (SELECT FROM warehouse_detail_closures c WHERE c.run_id=r.run_id
        AND c.event='C10' AND NOT (r.summary->'expected_combat_ids' ? c.scope_id))
)
SELECT w.run_id,w.hero_id,
    CASE WHEN coalesce(b.verified_effects,0)=w.fights THEN coalesce(b.damage,0)+coalesce(o.damage,0) END AS damage,
    CASE WHEN coalesce(b.verified_effects,0)=w.fights THEN coalesce(b.healing,0)+coalesce(o.healing,0) END AS healing,
    CASE WHEN i.uses_verified AND coalesce(b.verified_items,0)=w.fights THEN
         i.uses>0 OR coalesce(o.consumed,false) OR EXISTS (
             SELECT FROM warehouse_detail_actions a WHERE a.run_id=w.run_id AND a.hero_id=w.hero_id AND a.kind='item'
         ) END AS consumed
FROM winning w LEFT JOIN outside o USING(run_id,hero_id)
LEFT JOIN battles b USING(run_id,hero_id) LEFT JOIN warehouse_inventory_runs i USING(run_id,hero_id);

CREATE OR REPLACE VIEW warehouse_damage_ratios AS
SELECT hero_id,damage_dealt::numeric/nullif(hero_turns,0) AS damage_per_turn,
    damage_dealt::numeric/nullif(covered_fights,0) AS damage_per_combat
FROM warehouse_offense JOIN warehouse_defense USING(hero_id) JOIN warehouse_action_statistics USING(hero_id);

CREATE OR REPLACE VIEW warehouse_defense AS
SELECT p.hero_id,sum(coalesce(damage_taken,0)) AS damage_taken,sum(coalesce(healing_received,0)) AS healing_received,
    count(*) FILTER(WHERE won AND coalesce(damage_taken,0)=0) AS flawless_combat_wins,
    sum(dodges) AS dodges,sum(dodges)/nullif(sum(attempts),0) AS dodge_rate,max(coalesce(best_dodge_streak,0)) AS best_dodge_streak,
    sum(defended_hits) AS defended_hits,sum(damage_prevented) AS damage_prevented,max(max_survived_hit) AS max_survived_hit,
    min(least(min_ratio,p.hp_end::numeric/nullif(p.hp_max,0))) FILTER(WHERE won) AS min_hp_win_ratio,
    sum(mana_restored) AS mana_restored,count(*) AS covered_fights
FROM warehouse_fight_proof p LEFT JOIN warehouse_incoming USING(run_id,combat_id,hero_id)
WHERE effects_ok GROUP BY p.hero_id;

CREATE OR REPLACE VIEW warehouse_offense AS
WITH authored AS (
    SELECT i.*,p.won,count(*) FILTER(WHERE i.kind='damage' AND (dodged OR (crit_eligible AND NOT critical)))
        OVER (PARTITION BY author,combat_id ORDER BY seq) AS missed,
        count(*) FILTER(WHERE ko AND rank IS NOT NULL) OVER command AS kills,
        sum(damage) FILTER(WHERE rank IS NOT NULL) OVER command AS dealt,
        bool_or(ko) OVER(PARTITION BY combat_id,target) AS defeated,
        bool_or(ko) OVER(PARTITION BY combat_id,target,author) AS finisher,
        sum(damage) FILTER(WHERE rank IS NOT NULL) OVER fight AS fight_damage,
        sum(healing) FILTER(WHERE recipient<>author) OVER fight AS helped,
        sum(damage) FILTER(WHERE rank IS NOT NULL) OVER(PARTITION BY author,run_id) AS run_damage
    FROM warehouse_detail_impacts i JOIN warehouse_fight_proof p USING(run_id,combat_id)
    WHERE p.hero_id=i.author AND p.effects_ok
    WINDOW command AS (PARTITION BY author,combat_id,action_seq), fight AS (PARTITION BY author,combat_id)
), sequences AS (
    SELECT *,count(*) FILTER(WHERE critical AND damage>0 AND crit_eligible)
        OVER (PARTITION BY combat_id,author,missed) AS streak FROM authored
)
SELECT author AS hero_id,count(DISTINCT (combat_id,target)) FILTER(WHERE ko AND rank IS NOT NULL) AS killing_blows,
    count(DISTINCT (combat_id,target)) FILTER(WHERE ko AND rank='boss') AS boss_killing_blows,
    count(DISTINCT (combat_id,target)) FILTER(WHERE defeated AND NOT finisher AND damage>0 AND rank IS NOT NULL) AS assists,
    max(kills) AS max_kills_one_action,sum(damage) FILTER(WHERE rank IS NOT NULL) AS damage_dealt,
    max(damage) FILTER(WHERE rank IS NOT NULL) AS max_hit,max(dealt) AS max_action_damage,
    max(fight_damage) AS max_combat_damage,max(run_damage) FILTER(WHERE run_id IN (SELECT run_id FROM warehouse_detail_runs WHERE ended AND all_combats)) AS max_run_damage,
    sum(damage) FILTER(WHERE rank='boss') AS boss_damage,
    sum(damage) FILTER(WHERE rank IS NOT NULL AND command='attack') AS basic_attack_damage,
    sum(damage) FILTER(WHERE rank IS NOT NULL AND command='skill') AS skill_damage,
    count(*) FILTER(WHERE kind='damage' AND rank IS NOT NULL AND source_kind<>'periodic') AS hit_attempts,
    count(*) FILTER(WHERE kind='damage' AND rank IS NOT NULL AND applied AND source_kind<>'periodic') AS hits_landed,
    avg(applied::int) FILTER(WHERE kind='damage' AND rank IS NOT NULL AND source_kind<>'periodic') AS accuracy,
    count(*) FILTER(WHERE critical AND damage>0) AS critical_hits,
    sum(damage) FILTER(WHERE critical) AS critical_damage,
    avg(critical::int) FILTER(WHERE crit_eligible AND applied AND rank IS NOT NULL) AS critical_rate,
    max(streak) AS best_critical_streak,
    sum(healing) FILTER(WHERE recipient IS NOT NULL) AS healing_done,
    sum(healing) FILTER(WHERE recipient<>author) AS ally_healing,
    sum(healing) FILTER(WHERE recipient=author) AS self_healing,
    max(healing) FILTER(WHERE recipient IS NOT NULL) AS max_heal,max(helped) AS max_ally_healing_combat,
    count(DISTINCT recipient) FILTER(WHERE recipient<>author AND healing>0) AS allies_healed,
    count(*) FILTER(WHERE recipient<>author AND healing>0 AND hp_before<=hp_max::numeric/5) AS emergency_heals,
    count(DISTINCT combat_id) FILTER(WHERE won AND helped>0) AS support_wins,
    sum(greatest(0,potential-healing)) FILTER(WHERE recipient IS NOT NULL AND potential IS NOT NULL) AS overhealing,
    count(*) FILTER(WHERE kind IN ('buff','defend') AND applied) AS buffs_applied
FROM sequences GROUP BY author;

CREATE OR REPLACE VIEW warehouse_skill_statistics AS
WITH executions AS (
    SELECT s.*,p.effects_ok,i.damage,i.healing
    FROM warehouse_detail_skills s JOIN warehouse_fight_proof p USING(run_id,combat_id,hero_id)
    LEFT JOIN (SELECT combat_id,action_seq,sum(damage) FILTER(WHERE rank IS NOT NULL) AS damage,
        sum(healing) FILTER(WHERE recipient IS NOT NULL) AS healing
        FROM warehouse_detail_impacts GROUP BY combat_id,action_seq) i USING(combat_id,action_seq)
), per_run AS (
    SELECT hero_id,run_id,count(DISTINCT skill_id) AS n FROM executions GROUP BY hero_id,run_id
)
SELECT hero_id,count(*) AS skills_used,count(DISTINCT skill_id) AS distinct_skills_used,
    sum(applied) AS skill_targets_applied,sum(dodged) AS skill_targets_dodged,max(applied) AS max_skill_targets,
    count(*) FILTER(WHERE category='damage') AS offensive_skills,count(*) FILTER(WHERE category IN ('heal','defend')) AS support_skills,
    count(*) FILTER(WHERE target_mode='all_enemies') AS aoe_casts,max(n) AS max_distinct_skills_run,
    sum(damage) FILTER(WHERE effects_ok AND mana>0 AND category='damage')/
        nullif(sum(mana) FILTER(WHERE effects_ok AND category='damage'),0) AS damage_per_mana,
    sum(healing) FILTER(WHERE effects_ok AND mana>0 AND category='heal')/
        nullif(sum(mana) FILTER(WHERE effects_ok AND category='heal'),0) AS healing_per_mana
FROM executions JOIN per_run USING(hero_id,run_id) GROUP BY hero_id;

CREATE OR REPLACE FUNCTION warehouse_verify_fights() RETURNS void LANGUAGE sql AS $$
    -- One aggregate scan per stream. Verify the referenced actor and command
    -- as well as each total, even if an unrelated stream has a gap.
    WITH actions AS MATERIALIZED (SELECT * FROM warehouse_detail_actions),
    totals AS (
        SELECT run_id,combat_id,count(*) AS n,count(*) FILTER(WHERE hero_id IS NOT NULL) AS turns,
            count(*) FILTER(WHERE kind='skill') AS skills,count(*) FILTER(WHERE kind='item') AS items
        FROM actions GROUP BY run_id,combat_id
    ), resolved AS (
        SELECT a.run_id,a.combat_id,
            count(DISTINCT a.action_seq) FILTER(WHERE d.event='C09' AND a.hero_id IS NOT NULL) AS turns,
            count(DISTINCT a.action_seq) FILTER(WHERE d.event='C02' AND a.kind='skill'
                AND a.command_id=d.b->>'command_id' AND a.mana=(d.b->>'mana_spent')::bigint) AS skills,
            count(DISTINCT a.action_seq) FILTER(WHERE d.event='C04' AND a.kind='item'
                AND a.command_id=d.b->>'command_id' AND a.use_id=d.b->>'use_id') AS items
        FROM warehouse_details d JOIN actions a
          ON (d.run_id,d.scope_id,(d.b->>'action_seq')::bigint,d.b->>'actor_fighter_id')=
             (a.run_id,a.combat_id,a.action_seq,a.fighter_id)
        WHERE d.event IN ('C02','C04','C09') GROUP BY a.run_id,a.combat_id
    ), effects AS (
        SELECT run_id,combat_id,count(*) AS n FROM warehouse_detail_impacts GROUP BY run_id,combat_id
    ), links AS MATERIALIZED (
        SELECT r.run_id,r.combat_id,
            s.streams->>'C07'='true' AND coalesce(t.n,0)=(c.b->>'action_count')::bigint AS actions,
            s.streams->>'C08'='true' AND coalesce(e.n,0)=(c.b->>'effect_count')::bigint AS impacts,
            s.streams->>'C09'='true' AND coalesce(t.turns,0)=(c.b->>'turn_count')::bigint
                AND coalesce(v.turns,0)=coalesce(t.turns,0) AS turns,
            s.streams->>'C02'='true' AND coalesce(t.skills,0)=(c.b->>'skill_count')::bigint
                AND coalesce(v.skills,0)=coalesce(t.skills,0) AS skills,
            s.streams->>'C04'='true' AND coalesce(t.items,0)=(c.b->>'item_use_count')::bigint
                AND coalesce(v.items,0)=coalesce(t.items,0) AS items,
            r.encounter_id
        FROM warehouse_detail_rosters r
        LEFT JOIN totals t USING(run_id,combat_id) LEFT JOIN effects e USING(run_id,combat_id)
        LEFT JOIN resolved v USING(run_id,combat_id)
        JOIN warehouse_detail_status s ON s.run_id=r.run_id AND s.scope_id=r.combat_id
        JOIN warehouse_detail_closures c ON c.run_id=r.run_id AND c.scope_id=r.combat_id AND c.event='C10'
    )
    INSERT INTO warehouse_fight_proof
    SELECT l.run_id,l.combat_id,f.hero_id,f.credited,l.actions,l.actions AND l.skills,l.actions AND l.items,
        l.actions AND l.turns,l.actions AND l.impacts,f.hp_end,actor.hp_max
    FROM links l JOIN warehouse_ranking_fighters f ON f.run_id::text=l.run_id AND f.combat_id::text=l.combat_id
    JOIN combat_acceptances a ON a.combat_id=f.combat_id AND a.hero_id::text=f.hero_id AND l.encounter_id=a.encounter_id
    JOIN warehouse_detail_cast actor ON actor.run_id=l.run_id AND actor.combat_id=l.combat_id AND actor.hero_id=f.hero_id AND actor.kind='hero'
    WHERE f.confirmed;
$$;

CREATE OR REPLACE VIEW warehouse_wallet_sources AS
SELECT owner_kind,owner_id,wallet_id,currency,scale,source,sum(delta) AS gold_by_source
FROM warehouse_wallet_entries WHERE currency='gold' AND kind='credit' AND source='gameplay' AND NOT reversed
GROUP BY owner_kind,owner_id,wallet_id,currency,scale,source;

CREATE OR REPLACE VIEW warehouse_ranking_run_context AS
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

CREATE OR REPLACE VIEW warehouse_ranking_hero_progression AS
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

CREATE OR REPLACE VIEW warehouse_mob_breakdown AS
SELECT hero_id,m->>'kind' AS kind,count(DISTINCT (run_id,encounter_id,m->>'element_id')) AS mob_encounters_by_kind
FROM warehouse_encounters CROSS JOIN LATERAL jsonb_array_elements(mobs) m
WHERE initiated AND m->>'kind' IN ('zombie','mage','goblin','bat') AND m->>'element_id' IS NOT NULL
GROUP BY hero_id,m->>'kind';

CREATE OR REPLACE VIEW warehouse_gate_statistics AS
WITH eligible AS (
    SELECT r.run_id,r.hero_id FROM warehouse_detail_runs r JOIN warehouse_context_streams s USING(run_id)
    WHERE s.event='D10' AND s.complete AND r.streams->>'D03'='true' AND r.party_size>1
), arrivals AS (
    SELECT d.run_id,d.hero_id,d.b->>'transition_id' AS transition_id,d.b->>'floor_number' AS floor,
           (d.b->>'gate_seq')::bigint AS position,(d.b->>'party_size')::bigint AS party_size,
           d.b->>'is_ghost'='false' AS alive
    FROM warehouse_details d WHERE d.event='D10'
), valid AS (
    SELECT run_id,transition_id,min(a.hero_id) FILTER(WHERE position=1 AND party_size>1) AS first_hero
    FROM arrivals a JOIN warehouse_details t USING(run_id)
    WHERE t.event='D03' AND t.b->>'transition_id'=a.transition_id
    GROUP BY run_id,transition_id
    HAVING bool_and(alive AND a.floor=t.b->>'from_floor_number')
        AND min(position)=1 AND max(position)=count(*) AND count(DISTINCT position)=count(*)
        AND count(DISTINCT a.hero_id)=count(*)
)
SELECT e.hero_id,count(v.transition_id) AS gate_first FROM eligible e LEFT JOIN valid v
ON e.run_id=v.run_id AND v.first_hero=e.hero_id GROUP BY e.hero_id;

CREATE OR REPLACE VIEW warehouse_detail_runs AS
SELECT r.dungeon_id::text AS run_id,r.hero_id,r.game_session_id::text AS session_id,r.party_size,
    r.initial_floor,r.personal_outcome='victory' AS won,r.status='complete' AS ended,
    r.message_id,r.end_message_id,s.streams,close.b AS summary,close.closed,
    close.closed AND jsonb_array_length(close.b->'expected_combat_ids')=(
        SELECT count(DISTINCT combat_id) FROM combat_acceptances a WHERE a.run_id=r.dungeon_id AND a.published)
        AND NOT EXISTS (
            SELECT FROM combat_acceptances a WHERE a.run_id=r.dungeon_id AND a.published
            AND NOT (close.b->'expected_combat_ids' ? a.combat_id::text)
        ) AS all_combats
FROM warehouse_hero_runs r JOIN warehouse_detail_closures close
    ON close.run_id=r.dungeon_id::text AND close.event='D14'
JOIN warehouse_detail_status s ON s.run_id=close.run_id AND s.scope_id=close.run_id;

DROP VIEW warehouse_grants_for_review,warehouse_rank_records,warehouse_difficulty_records,warehouse_encounter_records;
DROP VIEW warehouse_verified_runs,warehouse_resource_statistics,warehouse_fight_integrity,warehouse_score_coverage;
ALTER TABLE warehouse_ranking_rules DROP CONSTRAINT supported_achievement_window;
ALTER TABLE warehouse_ranking_rules ADD CONSTRAINT warehouse_ranking_rules_retroactive_check CHECK(retroactive);
DROP INDEX ix_receipt_run,ix_detail_closure;
ALTER TABLE combat_acceptances DROP COLUMN hp_end,DROP COLUMN mana_end,DROP COLUMN started_at;
ALTER TABLE warehouse_detail_records DROP CONSTRAINT outside_run_equipment;
ALTER TABLE warehouse_detail_records ALTER COLUMN run_id SET NOT NULL;
