-- Keep the existing immutable definitions and all first grants. A class restriction is
-- part of a versioned hero rule. Account progress and awards have a separate owner key.
ALTER TABLE warehouse_ranking_rules
    DROP CONSTRAINT warehouse_ranking_rules_scope_check,
    DROP CONSTRAINT warehouse_ranking_rules_eligible_filter_check,
    ADD COLUMN hero_class text,
    ADD CONSTRAINT supported_achievement_owner CHECK (
        (scope='hero' AND eligible_filter='published_hero' AND
            (hero_class IS NULL OR hero_class IN ('mage','warrior','shaman')))
        OR (scope='player' AND eligible_filter='published_player' AND hero_class IS NULL AND retroactive)
    );

CREATE TABLE warehouse_achievement_text (
    achievement_id text NOT NULL, version int NOT NULL,
    label_en text NOT NULL, condition_fr text NOT NULL, condition_en text NOT NULL,
    PRIMARY KEY (achievement_id,version),
    FOREIGN KEY (achievement_id,version) REFERENCES warehouse_ranking_rules
);

-- No hero names or identifiers are needed to remember a player's progress.
-- Replays replace a contributor's totals instead of adding them a second time.
CREATE TABLE warehouse_achievement_accounts (player_id text PRIMARY KEY);
CREATE TABLE warehouse_erased_achievement_accounts (account_key bytea PRIMARY KEY);
CREATE TABLE warehouse_player_contributions (
    player_id text REFERENCES warehouse_achievement_accounts ON DELETE CASCADE,
    contributor bytea NOT NULL, measures jsonb NOT NULL,
    PRIMARY KEY (player_id,contributor)
);
CREATE TABLE warehouse_player_achievement_classes (
    player_id text REFERENCES warehouse_achievement_accounts ON DELETE CASCADE,
    achievement_id text NOT NULL, version int NOT NULL,
    class_code text NOT NULL CHECK(class_code IN ('mage','warrior','shaman')),
    verified_at timestamptz NOT NULL,
    PRIMARY KEY (player_id,achievement_id,version,class_code),
    FOREIGN KEY (achievement_id,version) REFERENCES warehouse_ranking_rules
);
CREATE TABLE warehouse_player_achievement_discoveries (
    player_id text REFERENCES warehouse_achievement_accounts ON DELETE CASCADE,
    kind text NOT NULL CHECK (kind IN ('item','monster','day','achievement')),
    entry text NOT NULL,
    PRIMARY KEY (player_id,kind,entry)
);
CREATE TABLE warehouse_player_evaluations (
    player_id text REFERENCES warehouse_achievement_accounts ON DELETE CASCADE,
    achievement_id text NOT NULL, version int NOT NULL,
    measured_value bigint, class_progress text[],
    PRIMARY KEY (player_id,achievement_id),
    FOREIGN KEY (achievement_id,version) REFERENCES warehouse_ranking_rules
);
CREATE TABLE warehouse_player_grants (
    player_id text REFERENCES warehouse_achievement_accounts ON DELETE CASCADE,
    achievement_id text NOT NULL, rule_version int NOT NULL,
    first_granted_at timestamptz NOT NULL, achieved_at timestamptz NOT NULL,
    observed_value bigint NOT NULL, class_progress text[], generation_id uuid NOT NULL,
    PRIMARY KEY (player_id,achievement_id),
    FOREIGN KEY (achievement_id,rule_version) REFERENCES warehouse_ranking_rules
);

-- Serialize erasure with publication. An old generation or a replay of archived
-- receipts must never repopulate the account journal after account deletion.
CREATE FUNCTION warehouse_erase_player_achievements(ids text[]) RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    PERFORM 1 FROM warehouse_state WHERE id=1 FOR UPDATE;
    INSERT INTO warehouse_erased_achievement_accounts
        SELECT sha256(convert_to(id,'UTF8')) FROM unnest(ids) AS id
        ON CONFLICT DO NOTHING;
    DELETE FROM warehouse_achievement_accounts WHERE player_id=ANY(ids);
END $$;
