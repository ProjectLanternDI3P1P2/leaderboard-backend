-- Called inside the publication transaction after hero grants. achievement_heroes
-- is the verified, per-hero batch computed by warehouse_ranking_evaluate.
CREATE FUNCTION warehouse_collect_player_progress(g uuid, cutoff timestamptz, observed timestamptz)
RETURNS void LANGUAGE plpgsql SET jit=off AS $$
BEGIN
    INSERT INTO warehouse_achievement_accounts(player_id)
    SELECT player_id FROM (
        SELECT player_id FROM achievement_heroes
        UNION SELECT player_id FROM warehouse_player_statistics WHERE generation_id=g
        UNION SELECT owner_id FROM warehouse_wallet_statistics WHERE owner_kind='player'
    ) owners
    WHERE player_id IS NOT NULL AND NOT EXISTS (
        SELECT FROM warehouse_erased_achievement_accounts
        WHERE account_key=sha256(convert_to(owners.player_id,'UTF8'))
    ) ON CONFLICT DO NOTHING;

    -- The class played is the player's own slot in the starting roster. Never copy
    -- a teammate's class. Missing legacy codes can use the immutable Player class.
    CREATE TEMP TABLE player_runs ON COMMIT DROP AS
    SELECT r.player_id,r.hero_id,r.started_at,r.personal_outcome='victory' AS won,r.party_size,
           CASE WHEN slot.code IS NULL THEN h.hero_class_id
                WHEN h.hero_class_id IS NULL OR h.hero_class_id NOT IN ('mage','shaman','warrior')
                     OR h.hero_class_id=slot.code THEN slot.code END AS code
    FROM warehouse_hero_runs r
    JOIN achievement_heroes h USING(player_id,hero_id)
    JOIN warehouse_achievement_accounts a USING(player_id)
    JOIN warehouse_state s ON s.active_generation_id=g
    JOIN warehouse_action_facts f ON f.generation_id=s.history_generation_id
        AND f.message_id=r.message_id AND f.hero_id=r.hero_id
    LEFT JOIN LATERAL (
        SELECT x->>'classCode' AS code FROM jsonb_array_elements(f.evidence->'roster') x
        WHERE x->>'heroId'=r.hero_id
    ) slot ON true
    WHERE r.status IN ('complete','pending') AND r.started_at<=cutoff;

    -- Distinct account discoveries never contain a hero or teammate identifier.
    INSERT INTO warehouse_player_achievement_discoveries(player_id,kind,entry)
    SELECT d.player_id,d.kind,d.entry FROM (
        SELECT player_id,'day' AS kind,(started_at AT TIME ZONE 'UTC')::date::text AS entry
            FROM player_runs
        UNION ALL
        SELECT h.player_id,'achievement',x.achievement_id
            FROM achievement_heroes h JOIN warehouse_ranking_grants x USING(hero_id)
        UNION ALL
        SELECT h.player_id,'monster',m.monster_type
            FROM achievement_heroes h JOIN warehouse_ranking_monsters m USING(hero_id) WHERE m.killed
        UNION ALL
        SELECT h.player_id,'item',l.item_id
            FROM achievement_heroes h JOIN warehouse_grant_lines l USING(hero_id)
    ) d JOIN warehouse_achievement_accounts USING(player_id)
    WHERE d.entry IS NOT NULL ON CONFLICT DO NOTHING;

    -- A verified completion requires all active, applicable rules on a single
    -- known-class hero. A grant survives a later revision of the same achievement.
    CREATE TEMP TABLE completed_heroes ON COMMIT DROP AS
    SELECT h.hero_id,h.player_id,h.hero_class_id
    FROM achievement_heroes h JOIN warehouse_achievement_accounts a USING(player_id)
    JOIN warehouse_ranking_evaluations e ON e.hero_id=h.hero_id AND e.superseded_by IS NULL
    LEFT JOIN warehouse_ranking_grants x ON x.hero_id=h.hero_id AND x.achievement_id=e.achievement_id
    WHERE h.hero_class_id IN ('mage','warrior','shaman')
    GROUP BY h.hero_id,h.player_id,h.hero_class_id
    HAVING bool_and(x.hero_id IS NOT NULL);

    -- Persist each proven class once, even if its hero is removed before the
    -- player earns the remaining classes. Different versions have separate proofs.
    INSERT INTO warehouse_player_achievement_classes(player_id,achievement_id,version,class_code,verified_at)
    WITH milestones AS (
        SELECT p.player_id,p.code,v.metric
        FROM player_runs p CROSS JOIN LATERAL (VALUES
            ('classes_played',true),('classes_with_win',p.won),
            ('classes_solo',p.won AND p.party_size=1),('classes_party',p.won AND p.party_size>1)
        ) v(metric,met) WHERE v.met
        UNION
        SELECT h.player_id,h.hero_class_id,v.metric
        FROM achievement_heroes h CROSS JOIN LATERAL (VALUES
            ('classes_level_50',(h.measures->>'level')::bigint>=50),
            ('classes_ten_bosses',(h.measures->>'bosses_killed')::bigint>=10)
        ) v(metric,met) WHERE v.met
        UNION
        SELECT player_id,hero_class_id,'classes_mastered' FROM completed_heroes
    )
    SELECT m.player_id,r.achievement_id,r.version,m.code,observed
    FROM milestones m JOIN warehouse_achievement_accounts USING(player_id)
    JOIN warehouse_ranking_rules r ON r.scope='player' AND r.stat_key=m.metric
        AND r.active_from<=cutoff AND (r.retired_at IS NULL OR cutoff<r.retired_at)
    WHERE m.code IN ('mage','warrior','shaman') ON CONFLICT DO NOTHING;

    -- Only numerical contributions are kept, with a stable account-specific
    -- deduplication key. Removal cannot erase past totals or inflate them on restore.
    INSERT INTO warehouse_player_contributions AS totals(player_id,contributor,measures)
    WITH champions AS (
        SELECT DISTINCT s.hero_id FROM warehouse_ranking_snapshots s
        JOIN warehouse_ranking_latest l USING(snapshot_id)
        WHERE s.scope='global' AND s.kind='season' AND s.final AND s.complete
            AND s.sort_key='score' AND s.rank=1 AND s.population>=3
    )
    SELECT h.player_id,sha256(convert_to(h.player_id||'/'||h.hero_id,'UTF8')),
        h.measures || jsonb_build_object('mastered',(c.hero_id IS NOT NULL)::int,
                                        'champion',(w.hero_id IS NOT NULL)::int)
    FROM achievement_heroes h JOIN warehouse_achievement_accounts a USING(player_id)
    LEFT JOIN completed_heroes c ON h.hero_id=c.hero_id
    LEFT JOIN champions w ON h.hero_id=w.hero_id
    ON CONFLICT (player_id,contributor) DO UPDATE SET measures=excluded.measures
        WHERE totals.measures IS DISTINCT FROM excluded.measures;
    DROP TABLE completed_heroes;
    DROP TABLE player_runs;
END $$;
