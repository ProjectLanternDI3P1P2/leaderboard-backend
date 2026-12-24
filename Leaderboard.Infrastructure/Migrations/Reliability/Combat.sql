-- Match each target's HP across consecutive effects, including untouched fighters.
-- Combat independently verifies resource changes and expected effect counts.
CREATE VIEW warehouse_fight_integrity AS
WITH chain AS (
    SELECT i.run_id,i.combat_id,i.target,i.hp_before,i.hp_after,i.seq,
        lag(i.hp_after) OVER target_order AS prior,
        lead(i.seq) OVER target_order IS NULL AS last_hit
    FROM warehouse_detail_impacts i
    WINDOW target_order AS (PARTITION BY i.run_id,i.combat_id,i.target ORDER BY i.seq)
)
SELECT c.run_id,c.combat_id,
    bool_and(c.hp_start IS NOT NULL AND c.hp_max>0 AND c.hp_start BETWEEN 0 AND c.hp_max
        AND (i.seq IS NULL OR (i.hp_before=coalesce(i.prior,c.hp_start) AND i.hp_after>=0))
        AND (c.kind<>'hero' OR (f.confirmed IS TRUE AND f.hp_end IS NOT NULL
            AND (i.last_hit IS FALSE OR coalesce(i.hp_after,c.hp_start)=f.hp_end)
            AND (a.hp_end IS NULL OR a.hp_end=f.hp_end)))) AS coherent
FROM warehouse_detail_cast c
LEFT JOIN chain i ON (i.run_id,i.combat_id,i.target)=(c.run_id,c.combat_id,c.fighter_id)
LEFT JOIN warehouse_ranking_fighters f ON f.combat_id::text=c.combat_id AND f.hero_id=c.hero_id
LEFT JOIN combat_acceptances a ON a.combat_id=f.combat_id AND a.hero_id::text=f.hero_id
GROUP BY c.run_id,c.combat_id;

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
            s.streams->>'C08'='true' AND coalesce(e.n,0)=(c.b->>'effect_count')::bigint
                AND c.b->>'effects_verified'='true' AND coalesce(e.n,0)=(c.b->>'expected_effect_count')::bigint
                AND integrity.coherent AS impacts,
            s.streams->>'C09'='true' AND coalesce(t.turns,0)=(c.b->>'turn_count')::bigint
                AND coalesce(v.turns,0)=coalesce(t.turns,0) AS turns,
            s.streams->>'C02'='true' AND coalesce(t.skills,0)=(c.b->>'skill_count')::bigint
                AND coalesce(v.skills,0)=coalesce(t.skills,0) AS skills,
            s.streams->>'C04'='true' AND coalesce(t.items,0)=(c.b->>'item_use_count')::bigint
                AND coalesce(v.items,0)=coalesce(t.items,0) AS items,
            r.encounter_id
        FROM warehouse_detail_rosters r LEFT JOIN warehouse_fight_integrity integrity USING(run_id,combat_id)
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

CREATE VIEW warehouse_verified_runs AS
SELECT r.hero_id,r.run_id,
    bool_and(p.effects_ok IS TRUE) AS effects_ok, bool_and(p.skills_ok IS TRUE) AS skills_ok
FROM warehouse_detail_runs r
CROSS JOIN LATERAL jsonb_array_elements_text(r.summary->'expected_combat_ids') expected(combat)
LEFT JOIN warehouse_fight_proof p ON (p.run_id,p.hero_id,p.combat_id)=(r.run_id,r.hero_id,expected.combat)
WHERE r.ended AND r.all_combats
GROUP BY r.hero_id,r.run_id;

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
    count(*) FILTER(WHERE target_mode='all_enemies') AS aoe_casts,max(n) FILTER(WHERE (hero_id,run_id) IN
        (SELECT hero_id,run_id FROM warehouse_verified_runs WHERE skills_ok)) AS max_distinct_skills_run,
    sum(damage) FILTER(WHERE effects_ok AND mana>0 AND category='damage')/
        nullif(sum(mana) FILTER(WHERE effects_ok AND category='damage'),0) AS damage_per_mana,
    sum(healing) FILTER(WHERE effects_ok AND mana>0 AND category='heal')/
        nullif(sum(mana) FILTER(WHERE effects_ok AND category='heal'),0) AS healing_per_mana
FROM executions JOIN per_run USING(hero_id,run_id) GROUP BY hero_id;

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
    max(fight_damage) AS max_combat_damage,max(run_damage) FILTER(WHERE (author,run_id) IN (SELECT hero_id,run_id FROM warehouse_verified_runs WHERE effects_ok)) AS max_run_damage,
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

CREATE OR REPLACE VIEW warehouse_defense AS
SELECT p.hero_id,sum(coalesce(damage_taken,0)) AS damage_taken,sum(coalesce(healing_received,0)) AS healing_received,
    count(*) FILTER(WHERE won AND coalesce(damage_taken,0)=0) AS flawless_combat_wins,
    sum(dodges) AS dodges,sum(dodges)/nullif(sum(attempts),0) AS dodge_rate,max(coalesce(best_dodge_streak,0)) AS best_dodge_streak,
    sum(defended_hits) AS defended_hits,sum(damage_prevented) AS damage_prevented,max(max_survived_hit) AS max_survived_hit,
    min(least(c.hp_start::numeric/nullif(c.hp_max,0),min_ratio,p.hp_end::numeric/nullif(p.hp_max,0))) FILTER(WHERE won) AS min_hp_win_ratio,
    sum(mana_restored) AS mana_restored,count(*) AS covered_fights
FROM warehouse_fight_proof p LEFT JOIN warehouse_incoming USING(run_id,combat_id,hero_id)
JOIN warehouse_detail_cast c USING(run_id,combat_id,hero_id) WHERE effects_ok GROUP BY p.hero_id;

CREATE OR REPLACE VIEW warehouse_damage_ratios AS
WITH dealt AS (
    SELECT run_id,combat_id,author AS hero_id,sum(damage) FILTER(WHERE rank IS NOT NULL) AS damage
    FROM warehouse_detail_impacts GROUP BY run_id,combat_id,author
), turns AS (
    SELECT run_id,combat_id,hero_id,count(*) AS turns
    FROM warehouse_detail_actions WHERE hero_id IS NOT NULL GROUP BY run_id,combat_id,hero_id
)
SELECT hero_id,
        sum(coalesce(damage,0)) FILTER(WHERE turns_ok)/nullif(sum(turns) FILTER(WHERE turns_ok),0) AS damage_per_turn,
        sum(coalesce(damage,0))/nullif(count(*),0) AS damage_per_combat
FROM warehouse_fight_proof LEFT JOIN dealt USING(run_id,combat_id,hero_id)
LEFT JOIN turns USING(run_id,combat_id,hero_id)
WHERE effects_ok GROUP BY hero_id;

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
    AND (r.summary->>'expected_effect_count')::bigint=(
        SELECT count(*) FROM warehouse_details d WHERE d.run_id=r.run_id AND d.event='D11')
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
