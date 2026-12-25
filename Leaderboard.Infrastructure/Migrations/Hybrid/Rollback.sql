-- Only undo an unused installation. Never silently destroy progress or erasure history.
DO $$
BEGIN
    IF EXISTS (SELECT FROM warehouse_achievement_accounts)
        OR EXISTS (SELECT FROM warehouse_erased_achievement_accounts)
        OR EXISTS (SELECT FROM warehouse_ranking_evaluations e JOIN warehouse_ranking_rules r
            USING(achievement_id,version) WHERE r.hero_class IS NOT NULL)
    THEN RAISE EXCEPTION 'Hybrid achievements already in use. Restore a backup to roll back safely.';
    END IF;
END $$;
DROP FUNCTION warehouse_achievement_journal(text,text,text);
DROP FUNCTION warehouse_ranking_evaluate(uuid,timestamptz,timestamptz);
ALTER FUNCTION warehouse_ranking_evaluate_v1(uuid,timestamptz,timestamptz) RENAME TO warehouse_ranking_evaluate;
DROP FUNCTION warehouse_collect_player_progress(uuid,timestamptz,timestamptz);
DROP FUNCTION warehouse_evaluate_players(uuid,timestamptz,timestamptz);
DROP FUNCTION warehouse_erase_player_achievements(text[]);
DROP TABLE warehouse_player_grants,warehouse_player_evaluations,warehouse_player_achievement_discoveries,
    warehouse_player_achievement_classes,warehouse_player_contributions,warehouse_achievement_accounts,
    warehouse_erased_achievement_accounts,warehouse_achievement_text;

ALTER TABLE warehouse_ranking_rules DISABLE TRIGGER immutable_rule;
DELETE FROM warehouse_ranking_rules WHERE scope='player' OR hero_class IS NOT NULL
    OR achievement_id IN ('monsters_defeated','combats_won','best_combat_streak','max_combats_in_run');
UPDATE warehouse_ranking_rules SET retired_at=NULL WHERE version=1 AND retired_at='epoch'
    AND achievement_id IN ('secondary_bosses_killed','max_kills_one_action','emergency_heals','ally_healing');
ALTER TABLE warehouse_ranking_rules ENABLE TRIGGER immutable_rule;
ALTER TABLE warehouse_ranking_rules
    DROP CONSTRAINT supported_achievement_owner, DROP COLUMN hero_class,
    ADD CONSTRAINT warehouse_ranking_rules_scope_check CHECK(scope='hero'),
    ADD CONSTRAINT warehouse_ranking_rules_eligible_filter_check CHECK(eligible_filter='published_hero');
