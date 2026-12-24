-- A verified C01 supplies both ends of each effect. Ignore technical access
-- permissions and do not infer a target from the author of an action.
CREATE VIEW warehouse_detail_actions AS
SELECT d.run_id,d.scope_id AS combat_id,d.seq AS action_seq,d.b->>'command_id' AS command_id,
       d.b->>'origin' AS origin,d.b->>'kind' AS kind,d.b->>'actor_fighter_id' AS fighter_id,
       CASE WHEN f.kind='hero' THEN f.hero_id END AS hero_id,(d.b->>'mana_spent')::bigint AS mana,d.b->>'use_id' AS use_id
FROM warehouse_details d JOIN warehouse_detail_cast f
    ON (f.run_id,f.combat_id,f.fighter_id)=(d.run_id,d.scope_id,d.b->>'actor_fighter_id')
WHERE d.event='C07' AND d.b->>'applied'='true';

CREATE VIEW warehouse_detail_impacts AS
SELECT d.run_id,d.scope_id AS combat_id,d.seq,(b->>'action_seq')::bigint AS action_seq,
    a.hero_id AS author,t.hero_id AS recipient,t.fighter_id AS target,t.rank,
    a.kind AS command,b->>'kind' AS kind,b->>'source_kind' AS source_kind,
    b->>'resolution'='dodged' AS dodged,b->>'critical'='true' AS critical,
    b->>'crit_eligible'='true' AS crit_eligible,b->>'dodge_eligible'='true' AS dodge_eligible,
    b->>'defending'='true' AS defending,b->>'caused_ko'='true' AS ko,
    (b->>'hp_before')::bigint AS hp_before,(b->>'hp_after')::bigint AS hp_after,(b->>'hp_max')::bigint AS hp_max,
    greatest(0,(b->>'hp_before')::bigint-(b->>'hp_after')::bigint) AS damage,
    greatest(0,(b->>'hp_after')::bigint-(b->>'hp_before')::bigint) AS healing,
    greatest(0,(b->>'mana_after')::bigint-(b->>'mana_before')::bigint) AS mana_gain,
    (b->>'heal_potential')::bigint AS potential,
    greatest(0,(b->>'before_guard')::bigint-(b->>'after_defense')::bigint) AS prevented,
    b->>'resolution'='applied' AS applied
FROM warehouse_details d
JOIN warehouse_detail_actions a ON (a.run_id,a.combat_id,a.action_seq,a.fighter_id)=
    (d.run_id,d.scope_id,(b->>'action_seq')::bigint,b->>'source_fighter_id')
JOIN warehouse_detail_cast t ON (t.run_id,t.combat_id,t.fighter_id)=(d.run_id,d.scope_id,b->>'target_fighter_id')
WHERE d.event='C08';

CREATE TABLE warehouse_fight_proof (
    run_id text,combat_id text,hero_id text,won boolean,actions_ok boolean,skills_ok boolean,
    items_ok boolean,turns_ok boolean,effects_ok boolean,hp_end bigint,hp_max bigint,
    PRIMARY KEY (combat_id,hero_id)
);
CREATE FUNCTION warehouse_verify_fights() RETURNS void LANGUAGE sql AS $$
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

CREATE VIEW warehouse_detail_skills AS
SELECT a.*,d.b->>'skill_id' AS skill_id,d.b->>'category' AS category,d.b->>'target_mode' AS target_mode,
    (SELECT count(DISTINCT target->>'target_fighter_id') FROM jsonb_array_elements(d.b->'targets') target WHERE target->>'resolution'='applied') AS applied,
    (SELECT count(DISTINCT target->>'target_fighter_id') FROM jsonb_array_elements(d.b->'targets') target WHERE target->>'resolution'='dodged') AS dodged
FROM warehouse_details d JOIN warehouse_detail_actions a
 ON (d.scope_id,d.b->>'command_id',d.b->>'actor_fighter_id',(d.b->>'action_seq')::bigint)=(a.combat_id,a.command_id,a.fighter_id,a.action_seq)
JOIN warehouse_fight_proof p ON (p.run_id,p.combat_id,p.hero_id)=(a.run_id,a.combat_id,a.hero_id)
WHERE d.event='C02' AND a.kind='skill' AND p.skills_ok;

CREATE VIEW warehouse_action_statistics AS
WITH actions AS (
    SELECT a.hero_id,combat_id,count(*) AS n,count(*) FILTER(WHERE kind='attack') AS attacks,
        count(*) FILTER(WHERE kind='defend') AS defends,count(*) FILTER(WHERE kind='pass') AS passes,sum(mana) AS mana
    FROM warehouse_detail_actions a JOIN warehouse_fight_proof p USING(run_id,combat_id,hero_id)
    WHERE origin='human' AND actions_ok GROUP BY a.hero_id,combat_id
), turns AS (
    SELECT a.hero_id,a.combat_id,count(*) AS turns,count(*) FILTER(WHERE d.b->>'resolution'='timeout') AS expired
    FROM warehouse_details d JOIN warehouse_detail_actions a
        ON d.scope_id=a.combat_id AND (d.b->>'action_seq')::bigint=a.action_seq AND d.b->>'actor_fighter_id'=a.fighter_id
    WHERE d.event='C09' GROUP BY a.hero_id,a.combat_id
)
SELECT p.hero_id,sum(n) AS actions_performed,sum(attacks) AS basic_attacks,sum(defends) AS defend_actions,
       sum(passes) AS passes,sum(mana) AS mana_spent,max(mana) AS max_mana_per_combat,
       sum(turns) FILTER(WHERE turns_ok) AS hero_turns,sum(expired) FILTER(WHERE turns_ok) AS timed_out_turns,
       sum(expired) FILTER(WHERE turns_ok)/nullif(sum(turns) FILTER(WHERE turns_ok),0) AS timeout_rate,
       count(*) FILTER(WHERE won AND turns_ok AND turns>0 AND expired=0) AS no_timeout_wins,
       count(*) FILTER(WHERE won AND hp_end>0 AND hp_end<=hp_max::numeric/10) AS low_hp_wins,
       count(*) FILTER(WHERE won AND skills_ok AND attacks>0 AND NOT EXISTS
           (SELECT FROM warehouse_detail_actions z WHERE z.combat_id=p.combat_id AND z.hero_id=p.hero_id AND z.kind='skill')) AS no_skill_combat_wins,
       count(*) FILTER(WHERE won AND items_ok AND NOT EXISTS
           (SELECT FROM warehouse_detail_actions z WHERE z.combat_id=p.combat_id AND z.hero_id=p.hero_id AND z.kind='item')) AS no_item_combat_wins
FROM warehouse_fight_proof p LEFT JOIN actions USING(hero_id,combat_id) LEFT JOIN turns USING(hero_id,combat_id)
GROUP BY p.hero_id;

CREATE VIEW warehouse_turn_response AS
SELECT p.hero_id,percentile_cont(0.5) WITHIN GROUP (ORDER BY
    (d.b->>'command_received_at')::timestamptz-(d.b->>'started_at')::timestamptz) AS turn_response_time
FROM warehouse_details d JOIN warehouse_fight_proof p ON p.combat_id=d.scope_id AND p.hero_id=d.hero_id
WHERE d.event='C09' AND p.turns_ok AND d.b->>'resolution'<>'timeout'
  AND (d.b->>'command_received_at')::timestamptz >= (d.b->>'started_at')::timestamptz
GROUP BY p.hero_id;
CREATE VIEW warehouse_skill_breakdown AS
SELECT hero_id,skill_id,count(*) AS skill_uses_by_id FROM warehouse_detail_skills GROUP BY hero_id,skill_id;

-- Pay a skill's cost once, even when it resolves against several targets.
CREATE VIEW warehouse_skill_statistics AS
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

CREATE VIEW warehouse_offense AS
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

CREATE VIEW warehouse_incoming AS
WITH hits AS (
    SELECT *,count(*) FILTER(WHERE kind='damage' AND NOT dodged)
        OVER(PARTITION BY combat_id,recipient ORDER BY seq) AS breaks FROM warehouse_detail_impacts
), streaks AS (
    SELECT *,count(*) FILTER(WHERE dodged AND dodge_eligible) OVER(PARTITION BY combat_id,recipient,breaks) AS streak FROM hits
)
SELECT run_id,combat_id,recipient AS hero_id,sum(damage) AS damage_taken,sum(healing) AS healing_received,
    count(*) FILTER(WHERE dodged AND dodge_eligible) AS dodges, count(*) FILTER(WHERE dodge_eligible) AS attempts,
    max(streak) AS best_dodge_streak,count(*) FILTER(WHERE kind='damage' AND defending AND applied) AS defended_hits,
    sum(prevented) FILTER(WHERE kind='damage' AND defending AND applied) AS damage_prevented,
    max(damage) FILTER(WHERE hp_after>0) AS max_survived_hit,min(hp_after::numeric/nullif(hp_max,0)) FILTER(WHERE hp_after>0) AS min_ratio,
    sum(mana_gain) AS mana_restored
FROM streaks WHERE recipient IS NOT NULL GROUP BY run_id,combat_id,recipient;

CREATE VIEW warehouse_defense AS
SELECT p.hero_id,sum(coalesce(damage_taken,0)) AS damage_taken,sum(coalesce(healing_received,0)) AS healing_received,
    count(*) FILTER(WHERE won AND coalesce(damage_taken,0)=0) AS flawless_combat_wins,
    sum(dodges) AS dodges,sum(dodges)/nullif(sum(attempts),0) AS dodge_rate,max(coalesce(best_dodge_streak,0)) AS best_dodge_streak,
    sum(defended_hits) AS defended_hits,sum(damage_prevented) AS damage_prevented,max(max_survived_hit) AS max_survived_hit,
    min(least(min_ratio,p.hp_end::numeric/nullif(p.hp_max,0))) FILTER(WHERE won) AS min_hp_win_ratio,
    sum(mana_restored) AS mana_restored,count(*) AS covered_fights
FROM warehouse_fight_proof p LEFT JOIN warehouse_incoming USING(run_id,combat_id,hero_id)
WHERE effects_ok GROUP BY p.hero_id;
CREATE VIEW warehouse_damage_ratios AS
SELECT hero_id,damage_dealt::numeric/nullif(hero_turns,0) AS damage_per_turn,
    damage_dealt::numeric/nullif(covered_fights,0) AS damage_per_combat
FROM warehouse_offense JOIN warehouse_defense USING(hero_id) JOIN warehouse_action_statistics USING(hero_id);
