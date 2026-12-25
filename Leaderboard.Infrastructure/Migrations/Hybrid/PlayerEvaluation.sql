-- One row per account and rule, independent of how many heroes the account owns.
CREATE FUNCTION warehouse_evaluate_players(g uuid, cutoff timestamptz, observed timestamptz)
RETURNS void LANGUAGE plpgsql SET jit=off AS $$
BEGIN
    DELETE FROM warehouse_player_evaluations e WHERE NOT EXISTS (
        SELECT FROM warehouse_ranking_rules r WHERE r.achievement_id=e.achievement_id AND r.version=e.version
        AND r.active_from<=cutoff AND (r.retired_at IS NULL OR cutoff<r.retired_at)
    );

    WITH totals AS (
        SELECT player_id,
            max((measures->>'level')::bigint) AS best_level,
            sum((measures->>'total_xp')::bigint) AS lifetime_xp,
            sum((measures->>'games_completed')::bigint) AS total_runs,
            sum((measures->>'dungeons_completed')::bigint) AS total_wins,
            sum((measures->>'solo_wins')::bigint) AS total_solo,
            sum((measures->>'party_wins')::bigint) AS total_party,
            sum((measures->>'bosses_killed')::bigint) AS total_bosses,
            sum((measures->>'monsters_defeated')::bigint) AS total_monsters,
            sum((measures->>'critical_hits')::bigint) AS total_criticals,
            sum((measures->>'combats_won')::bigint) AS total_combats_won,
            sum((measures->>'chests_opened')::bigint) AS total_chests,
            sum((measures->>'legendary_items')::bigint) AS total_legendary,
            sum((measures->>'mastered')::bigint) AS mastered_heroes,
            sum((measures->>'hosted_wins')::bigint) AS total_hosted,
            max((measures->>'champion')::bigint) AS season_titles,
            max((measures->>'best_win_streak')::bigint) AS longest_streak,
            sum((measures->>'one_hp_wins')::bigint) AS total_one_hp,
            max((measures->>'highest_difficulty_won')::bigint) AS best_difficulty,
            sum((measures->>'full_party_wins')::bigint) AS total_full_party,
            sum((measures->>'mixed_class_wins')::bigint) AS total_mixed,
            sum((measures->>'no_damage_wins')::bigint) AS total_clean,
            sum((measures->>'no_consumable_wins')::bigint) AS total_no_items,
            sum((measures->>'secret_rooms')::bigint) AS total_secrets,
            sum((measures->>'flawless_combat_wins')::bigint) AS total_flawless
        FROM warehouse_player_contributions GROUP BY player_id
    ), roster AS (
        SELECT player_id,count(*) FILTER(WHERE level>=20) AS heroes_level_20
        FROM warehouse_hero_rankings WHERE generation_id=g GROUP BY player_id
    ), peers AS (
        SELECT player_id,count(DISTINCT teammate_owner) AS account_teammates,
            count(DISTINCT teammate_owner) FILTER(WHERE shared_wins>0) AS winning_players
        FROM warehouse_teammate_pairs WHERE player_id<>teammate_owner GROUP BY player_id
    ), catalogues AS MATERIALIZED (
        SELECT 'monster' AS kind,m->>'monster_type_id' AS entry FROM warehouse_catalogues c
        CROSS JOIN LATERAL jsonb_array_elements(c.b->'monsters') m WHERE c.event='C11'
            AND c.valid_from<=cutoff AND (c.valid_to IS NULL OR cutoff<c.valid_to) AND m->>'accessible'='true'
        UNION
        SELECT 'item',item_id FROM warehouse_item_definitions
            WHERE accessible AND valid_from<=cutoff AND (valid_to IS NULL OR cutoff<valid_to)
    ), required AS (
        SELECT nullif(count(*) FILTER(WHERE kind='monster'),0) AS monsters,
            nullif(count(*) FILTER(WHERE kind='item'),0) AS items FROM catalogues
    ), discoveries AS (
        SELECT player_id,count(*) FILTER(WHERE d.kind='day') AS active_days,
            count(*) FILTER(WHERE d.kind='achievement') AS distinct_hero_awards,
            count(*) FILTER(WHERE c.kind='monster') AS monsters,
            count(*) FILTER(WHERE c.kind='item') AS items
        FROM warehouse_player_achievement_discoveries d LEFT JOIN catalogues c USING(kind,entry)
        GROUP BY player_id
    ), classes AS (
        SELECT player_id,achievement_id,version,array_agg(class_code ORDER BY class_code) AS codes
        FROM warehouse_player_achievement_classes GROUP BY player_id,achievement_id,version
    ), measures AS MATERIALIZED (
        SELECT a.player_id,coalesce(to_jsonb(t)-'player_id','{}'::jsonb) ||
            jsonb_build_object('heroes_level_20',coalesce(h.heroes_level_20,0),
                'account_teammates',coalesce(p.account_teammates,0),'winning_players',coalesce(p.winning_players,0),
                'active_days',coalesce(d.active_days,0),
                'distinct_hero_awards',coalesce(d.distinct_hero_awards,0),
                'full_bestiary',(coalesce(d.monsters,0)=c.monsters)::int,
                'full_collection',(coalesce(d.items,0)=c.items)::int) AS data
        FROM warehouse_achievement_accounts a CROSS JOIN required c
        LEFT JOIN totals t USING(player_id) LEFT JOIN roster h USING(player_id)
        LEFT JOIN peers p USING(player_id)
        LEFT JOIN discoveries d USING(player_id)
    )
    INSERT INTO warehouse_player_evaluations AS current(player_id,achievement_id,version,measured_value,class_progress)
    SELECT m.player_id,r.achievement_id,r.version,
           CASE WHEN r.unit='classes' THEN coalesce(cardinality(c.codes),0)
                WHEN m.data->>r.stat_key IS NOT NULL THEN least((m.data->>r.stat_key)::numeric,9223372036854775807)::bigint END,
           CASE WHEN r.unit='classes' THEN coalesce(c.codes,'{}'::text[]) END
    FROM measures m CROSS JOIN warehouse_ranking_rules r
    LEFT JOIN classes c ON c.player_id=m.player_id AND c.achievement_id=r.achievement_id AND c.version=r.version
    WHERE r.scope='player' AND r.active_from<=cutoff AND (r.retired_at IS NULL OR cutoff<r.retired_at)
        AND r.required_versions='{1}'::int[] AND r.evidence_policy='verified'
    ON CONFLICT(player_id,achievement_id) DO UPDATE SET version=excluded.version,
        measured_value=excluded.measured_value,class_progress=excluded.class_progress
    WHERE (current.version,current.measured_value,current.class_progress)
        IS DISTINCT FROM (excluded.version,excluded.measured_value,excluded.class_progress);

    INSERT INTO warehouse_player_grants(player_id,achievement_id,rule_version,first_granted_at,
        achieved_at,observed_value,class_progress,generation_id)
    SELECT e.player_id,e.achievement_id,e.version,observed,cutoff,e.measured_value,e.class_progress,g
    FROM warehouse_player_evaluations e JOIN warehouse_ranking_rules r USING(achievement_id,version)
    WHERE e.measured_value>=r.target
    ON CONFLICT DO NOTHING;

    -- A holder of a previous version cannot earn this ID again.
    -- Only owners eligible for this version enter its denominator.
    INSERT INTO warehouse_ranking_achievement_rates
    SELECT g,e.achievement_id,e.version,count(*),count(holder.player_id)::float8/nullif(count(*),0)
    FROM warehouse_player_evaluations e LEFT JOIN warehouse_player_grants holder
        ON holder.player_id=e.player_id AND holder.achievement_id=e.achievement_id
    WHERE (holder.rule_version IS NULL OR holder.rule_version=e.version)
    GROUP BY e.achievement_id,e.version ON CONFLICT DO NOTHING;
END $$;
