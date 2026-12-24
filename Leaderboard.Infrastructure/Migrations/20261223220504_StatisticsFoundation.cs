using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leaderboard.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StatisticsFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "credited_at",
                table: "hero_xp_awards",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<int>(
                name: "curve_version",
                table: "hero_xp_awards",
                type: "integer",
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "combat_xp_receipts",
                columns: table => new
                {
                    combat_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dungeon_message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dungeon_level = table.Column<int>(type: "integer", nullable: false),
                    floor = table.Column<int>(type: "integer", nullable: false),
                    party_size = table.Column<int>(type: "integer", nullable: true),
                    formula_version = table.Column<int>(type: "integer", nullable: false),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    received_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_combat_xp_receipts", x => x.combat_id);
                }
            );

            migrationBuilder.CreateTable(
                name: "combat_xp_decisions",
                columns: table => new
                {
                    combat_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hero_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    checked_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    left_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                    eligible = table.Column<bool>(type: "boolean", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_combat_xp_decisions", x => new { x.combat_id, x.hero_id });
                    table.ForeignKey(
                        name: "FK_combat_xp_decisions_combat_xp_receipts_combat_id",
                        column: x => x.combat_id,
                        principalTable: "combat_xp_receipts",
                        principalColumn: "combat_id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_combat_xp_decisions_hero_id",
                table: "combat_xp_decisions",
                column: "hero_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_combat_xp_receipts_run_id_session_id",
                table: "combat_xp_receipts",
                columns: new[] { "run_id", "session_id" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_combat_xp_receipts_source_message_id",
                table: "combat_xp_receipts",
                column: "source_message_id",
                unique: true
            );
            InstallFacts(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            DropFacts(migrationBuilder);
            migrationBuilder.DropTable(name: "combat_xp_decisions");

            migrationBuilder.DropTable(name: "combat_xp_receipts");

            migrationBuilder.DropColumn(name: "credited_at", table: "hero_xp_awards");

            migrationBuilder.DropColumn(name: "curve_version", table: "hero_xp_awards");
        }

        private static void InstallFacts(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql(
                """
                -- Only batches accepted by the warehouse write here. The history pointer hides pending work.
                CREATE TABLE warehouse_action_facts (
                    generation_id uuid NOT NULL,
                    message_id uuid NOT NULL,
                    transaction_id uuid NOT NULL,
                    schema_version integer NOT NULL,
                    received_at timestamptz NOT NULL,
                    occurred_at timestamptz NOT NULL,
                    player_id text NOT NULL,
                    hero_id text NOT NULL,
                    action_type text NOT NULL,
                    action_unit text NOT NULL,
                    value numeric NOT NULL,
                    inclusion_version integer NOT NULL DEFAULT 1,
                    game_session_id uuid,
                    dungeon_id uuid,
                    initial_floor bigint,
                    party_size integer,
                    is_creator boolean,
                    leave_reason integer,
                    award_id uuid,
                    won boolean,
                    abandoned boolean,
                    final_floor bigint,
                    PRIMARY KEY (generation_id, message_id, hero_id)
                );
                CREATE INDEX ix_fact_run ON warehouse_action_facts
                    (generation_id, dungeon_id, game_session_id) WHERE dungeon_id IS NOT NULL;
                CREATE INDEX ix_fact_player_session ON warehouse_action_facts
                    (generation_id, player_id, game_session_id, occurred_at) WHERE game_session_id IS NOT NULL;
                CREATE INDEX ix_fact_hero ON warehouse_action_facts (generation_id, hero_id, occurred_at);

                CREATE TABLE warehouse_score_rules (
                    generation_id uuid NOT NULL,
                    key text NOT NULL,
                    weight integer NOT NULL,
                    covered boolean NOT NULL,
                    rule_version text NOT NULL,
                    PRIMARY KEY (generation_id, key)
                );

                CREATE VIEW warehouse_score_components AS
                SELECT h.generation_id, h.hero_id, r.rule_version, r.key, c.value, r.weight,
                       c.value * r.weight AS points, r.covered
                FROM warehouse_hero_rankings h
                JOIN warehouse_state s ON s.active_generation_id = h.generation_id
                LEFT JOIN warehouse_hero_dungeon_statistics d ON (d.generation_id,d.hero_id)=(h.generation_id,h.hero_id)
                LEFT JOIN warehouse_hero_lobby_statistics l ON (l.generation_id,l.hero_id)=(h.generation_id,h.hero_id)
                CROSS JOIN LATERAL (VALUES
                    ('total-xp', h.total_xp), ('level', h.level),
                    ('dungeons_completed', coalesce(d.dungeons_completed,0)),
                    ('dungeons_started', coalesce(d.dungeons_started,0)),
                    ('games_completed', coalesce(d.games_completed,0)),
                    ('bosses_killed', coalesce(d.bosses_killed,0)),
                    ('secondary_bosses_killed', coalesce(d.secondary_bosses_killed,0)),
                    ('lobbies_joined', coalesce(l.lobbies_joined,0)),
                    ('runs_solo', coalesce(d.runs_solo,0)), ('runs_in_party', coalesce(d.runs_in_party,0))
                ) c(key,value)
                JOIN warehouse_score_rules r ON r.generation_id=h.generation_id AND r.key=c.key;

                CREATE VIEW warehouse_active_facts AS
                SELECT f.generation_id,f.message_id,f.transaction_id,f.schema_version,f.received_at,f.occurred_at,
                       CASE WHEN x.hero_id IS NULL THEN f.player_id END AS player_id,
                       f.hero_id,f.action_type,f.action_unit,f.value,f.inclusion_version,f.game_session_id,f.dungeon_id,
                       f.initial_floor,f.party_size,f.is_creator,f.leave_reason,f.award_id,f.won,f.abandoned,f.final_floor
                FROM warehouse_action_facts f JOIN warehouse_state s ON f.generation_id=s.history_generation_id
                LEFT JOIN warehouse_excluded_heroes x ON x.hero_id=f.hero_id;

                CREATE VIEW warehouse_observed_streams AS
                SELECT generation_id,action_type,schema_version,hero_id,min(occurred_at) AS first_observed_at,
                    max(occurred_at) AS last_observed_at,max(received_at) AS last_received_at,count(*) AS observed
                FROM warehouse_active_facts GROUP BY generation_id,action_type,schema_version,hero_id;

                -- A matching terminal proves the result only. It cannot certify any absent damage or consumption.
                CREATE VIEW warehouse_run_evidence AS
                WITH scope AS (
                    SELECT dungeon_id, game_session_id,
                        count(DISTINCT message_id) FILTER (WHERE won IS NULL) AS starts,
                        count(DISTINCT message_id) FILTER (WHERE won IS NOT NULL) AS terminals,
                        min(occurred_at) FILTER (WHERE won IS NULL) AS started_at,
                        max(occurred_at) FILTER (WHERE won IS NOT NULL) AS ended_at,
                        min(received_at) AS first_received_at,
                        max(received_at) AS verified_at,
                        max(party_size) AS party_size,
                        max(final_floor) AS final_floor,
                        bool_or(abandoned) AS abandoned, bool_or(won) AS team_won,
                        array_agg(DISTINCT hero_id) FILTER (WHERE won IS NULL) AS starters,
                        array_agg(DISTINCT hero_id) FILTER (WHERE won IS NOT NULL) AS finishers,
                        count(DISTINCT (hero_id,player_id)) <> count(DISTINCT hero_id) AS owner_mismatch,
                        min(message_id::text) FILTER (WHERE won IS NOT NULL) AS end_message_id
                    FROM warehouse_active_facts WHERE dungeon_id IS NOT NULL
                    GROUP BY dungeon_id, game_session_id
                )
                SELECT *, CASE
                    WHEN starts > 1 OR terminals > 1 THEN 'incomplete'
                    WHEN starts = 0 THEN 'unknown'
                    WHEN terminals = 0 THEN 'pending'
                    WHEN owner_mismatch OR ended_at < started_at OR NOT finishers <@ starters OR cardinality(starters) <> party_size THEN 'incomplete'
                    ELSE 'complete' END AS status,
                    CASE WHEN terminals > 1 THEN 'multiple_terminals' WHEN starts > 1 THEN 'multiple_rosters'
                         WHEN starts = 0 THEN 'missing_roster' WHEN terminals = 0 THEN 'missing_terminal'
                         WHEN owner_mismatch THEN 'owner_mismatch' WHEN ended_at < started_at THEN 'clock_order'
                         WHEN NOT finishers <@ starters OR cardinality(starters) <> party_size THEN 'roster_mismatch'
                    END AS reason
                FROM scope;

                -- A later stream can supply an explicit expected count (including zero) and one-based sequences.
                -- V1 has no such proof. Unknown is never inferred as a successful negative challenge.
                CREATE TABLE warehouse_stream_evidence (
                    scope text NOT NULL, scope_id uuid NOT NULL, hero_id text NOT NULL, stream text NOT NULL,
                    revision integer NOT NULL CHECK (revision > 0),
                    rules_version integer NOT NULL,
                    coverage_from timestamptz NOT NULL, verified_at timestamptz NOT NULL,
                    expected bigint CHECK (expected >= 0),
                    actual bigint NOT NULL CHECK (actual >= 0),
                    gaps bigint NOT NULL CHECK (gaps >= 0),
                    closed boolean NOT NULL, reason text,
                    status text GENERATED ALWAYS AS (CASE
                        WHEN NOT closed THEN 'pending' WHEN expected IS NULL THEN 'unknown'
                        WHEN gaps > 0 OR actual <> expected OR reason IS NOT NULL THEN 'incomplete'
                        ELSE 'complete' END) STORED,
                    PRIMARY KEY(scope,scope_id,hero_id,stream,revision)
                );
                -- Each evaluation is an immutable revision. Check the actual one-based identities,
                -- so duplicates or out-of-range events cannot compensate for missing events.
                CREATE FUNCTION warehouse_check_stream(
                    p_scope text, p_id uuid, p_hero text, p_stream text, p_revision integer,
                    p_rules integer, p_from timestamptz, p_expected bigint, p_sequences bigint[], p_closed boolean
                ) RETURNS void LANGUAGE sql AS $check$
                    INSERT INTO warehouse_stream_evidence
                        (scope,scope_id,hero_id,stream,revision,rules_version,coverage_from,verified_at,
                         expected,actual,gaps,closed,reason)
                    SELECT p_scope,p_id,p_hero,p_stream,p_revision,p_rules,p_from,statement_timestamp(),
                           p_expected,count(DISTINCT seq),
                           coalesce(p_expected-count(DISTINCT seq) FILTER (WHERE seq BETWEEN 1 AND p_expected),0),
                           p_closed, CASE WHEN p_sequences IS NULL THEN 'missing_observation'
                                         WHEN bool_or(seq IS NULL OR seq<1 OR seq>p_expected) THEN 'invalid_sequence' END
                    FROM unnest(p_sequences) AS f(seq)
                    ON CONFLICT (scope,scope_id,hero_id,stream,revision) DO NOTHING;
                $check$;
                CREATE VIEW warehouse_latest_evidence AS
                SELECT DISTINCT ON (scope,scope_id,hero_id,stream) * FROM warehouse_stream_evidence
                ORDER BY scope,scope_id,hero_id,stream,revision DESC;

                CREATE VIEW warehouse_hero_runs AS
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

                CREATE VIEW warehouse_combat_context AS
                SELECT c.*, CASE WHEN r.starts=1 THEN r.party_size END AS initial_party_size,
                       CASE WHEN r.starts=1 THEN 'roster' WHEN c.party_size IS NOT NULL THEN 'reported' ELSE 'unknown' END AS party_size_source,
                       CASE WHEN r.starts=1 THEN r.party_size ELSE c.party_size END AS effective_party_size,
                       CASE WHEN r.starts=1 THEN r.party_size <> c.party_size END AS party_size_mismatch
                FROM combat_xp_receipts c LEFT JOIN warehouse_run_evidence r
                ON (c.run_id,c.session_id)=(r.dungeon_id,r.game_session_id);

                CREATE VIEW warehouse_run_statistics AS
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

                CREATE VIEW warehouse_run_starts AS
                SELECT hero_id, min(started_at) AS first_run_at, count(*) AS dungeons_started,
                    count(*) FILTER (WHERE status='pending') AS runs_awaiting_result,
                    count(*) FILTER (WHERE status='incomplete') AS disputed_runs,
                    count(*) FILTER (WHERE party_size=1) AS runs_solo,
                    count(*) FILTER (WHERE party_size>1) AS runs_in_party,
                    sum(run_xp) FILTER (WHERE party_size=1) AS solo_xp,
                    sum(run_xp) FILTER (WHERE party_size>1) AS party_xp,
                    min(run_ended_at) FILTER (WHERE personal_outcome='victory') - min(started_at) AS time_to_first_win
                FROM warehouse_hero_runs GROUP BY hero_id;

                CREATE VIEW warehouse_wins_by_party_size AS
                SELECT hero_id,party_size,count(*) FILTER (WHERE personal_outcome='victory') AS wins_by_party_size
                FROM warehouse_hero_runs WHERE status='complete' GROUP BY hero_id,party_size;

                CREATE VIEW warehouse_teammate_pairs AS
                WITH runs AS (SELECT * FROM warehouse_hero_runs WHERE party_size>1)
                SELECT a.hero_id, a.player_id, b.hero_id AS teammate_id, b.player_id AS teammate_owner,
                       count(*) FILTER (WHERE a.personal_outcome='victory' AND b.personal_outcome='victory') AS shared_wins
                FROM runs a JOIN runs b USING (dungeon_id,game_session_id)
                WHERE a.hero_id <> b.hero_id GROUP BY a.hero_id,a.player_id,b.hero_id,b.player_id;

                CREATE VIEW warehouse_teammate_statistics AS
                SELECT hero_id, count(DISTINCT teammate_id) AS distinct_teammates,
                    count(DISTINCT teammate_id) FILTER (WHERE shared_wins>0) AS winning_teammates,
                    max(shared_wins) AS wins_with_same_teammate
                FROM warehouse_teammate_pairs GROUP BY hero_id;

                CREATE VIEW warehouse_lobby_entries AS
                WITH transitions AS (
                    SELECT *, count(*) OVER (PARTITION BY player_id,game_session_id,occurred_at) AS peers,
                        lag(leave_reason) OVER history AS previous_exit,
                        lag(occurred_at) OVER history AS previous_at,
                        min(occurred_at) FILTER (WHERE is_creator IS NOT NULL)
                            OVER (PARTITION BY player_id,hero_id,game_session_id) AS first_entry
                    FROM warehouse_active_facts
                    WHERE player_id IS NOT NULL AND (is_creator IS NOT NULL OR leave_reason IS NOT NULL)
                    WINDOW history AS (PARTITION BY player_id,game_session_id ORDER BY occurred_at,message_id)
                )
                SELECT t.message_id,t.game_session_id,t.player_id,t.hero_id,t.is_creator,t.occurred_at,
                       CASE WHEN t.peers=1 AND t.previous_at IS DISTINCT FROM t.occurred_at
                                 AND NOT EXISTS (SELECT 1 FROM warehouse_active_facts a
                                    WHERE a.game_session_id=t.game_session_id AND a.player_id=t.player_id
                                      AND a.occurred_at=t.previous_at AND a.is_creator IS NOT NULL)
                                 AND NOT EXISTS (SELECT 1 FROM warehouse_active_facts a
                                    WHERE a.game_session_id=t.game_session_id AND a.party_size IS NOT NULL
                                      AND a.occurred_at<=t.occurred_at)
                            THEN t.previous_exit IS NOT NULL AND t.first_entry<t.previous_at END AS rejoined
                FROM transitions t WHERE t.is_creator IS NOT NULL;

                CREATE VIEW warehouse_lobby_statistics AS
                SELECT hero_id,count(*) AS lobbies_joined,count(*) FILTER (WHERE is_creator) AS lobbies_created,
                    count(*) FILTER (WHERE NOT is_creator) AS lobbies_as_guest,
                    count(DISTINCT game_session_id) AS distinct_lobbies,
                    count(*) FILTER (WHERE rejoined) AS lobby_rejoins
                FROM warehouse_lobby_entries GROUP BY hero_id;

                -- A selection change preserves waiting time, but the replacement is not the creator.
                CREATE VIEW warehouse_lobby_runs AS
                SELECT r.hero_id,r.dungeon_id,r.game_session_id,
                    CASE WHEN e.entries=1 AND e.joined THEN r.started_at-e.occurred_at END AS lobby_wait_time,
                    r.personal_outcome='victory' AND EXISTS (
                        SELECT 1 FROM warehouse_lobby_entries l
                        WHERE l.game_session_id=r.game_session_id AND l.player_id=r.player_id AND l.hero_id=r.hero_id
                          AND l.is_creator AND l.occurred_at<=r.started_at) AS hosted_win
                FROM warehouse_hero_runs r
                LEFT JOIN LATERAL (
                    SELECT occurred_at,count(*) AS entries,bool_or(is_creator IS NOT NULL) AS joined
                    FROM warehouse_active_facts f
                    WHERE f.player_id=r.player_id AND f.game_session_id=r.game_session_id
                      AND (is_creator IS NOT NULL OR leave_reason IS NOT NULL) AND occurred_at<=r.started_at
                    GROUP BY occurred_at ORDER BY occurred_at DESC LIMIT 1
                ) e ON true;

                CREATE VIEW warehouse_xp_statistics AS
                WITH credits AS (
                    SELECT *,greatest(0,new_level-previous_level) AS gained,
                        sum(amount) OVER (PARTITION BY hero_id,(occurred_at AT TIME ZONE 'UTC')::date) AS day_total,
                        sum(greatest(0,new_level-previous_level)) OVER (PARTITION BY hero_id,session_id,run_id) AS run_levels,
                        row_number() OVER (PARTITION BY hero_id ORDER BY occurred_at DESC,id DESC) AS recency
                    FROM hero_xp_awards WHERE combat_id IS NOT NULL
                )
                SELECT hero_id::text AS hero_id, max(amount) FILTER (WHERE recency=1) AS last_combat_xp,
                       max(amount) AS best_combat_xp, avg(amount) AS avg_combat_xp, count(*) AS rewarded_combats,
                       max(day_total) AS best_day_xp, sum(gained) AS levels_gained,
                       max(gained) AS max_levels_per_award, max(run_levels) AS max_levels_per_run
                FROM credits GROUP BY hero_id;

                CREATE VIEW warehouse_activity_statistics AS
                WITH days AS (
                    SELECT hero_id, (occurred_at AT TIME ZONE 'UTC')::date AS day
                    FROM warehouse_active_facts WHERE dungeon_id IS NOT NULL
                    UNION
                    SELECT hero_id,(run_ended_at AT TIME ZONE 'UTC')::date FROM warehouse_hero_runs WHERE status='complete'
                    UNION
                    SELECT hero_id::text,(occurred_at AT TIME ZONE 'UTC')::date FROM hero_xp_awards WHERE combat_id IS NOT NULL
                ), ordered AS (
                    SELECT *, day-row_number() OVER (PARTITION BY hero_id ORDER BY day)::int AS island FROM days
                ), streaks AS (
                    SELECT hero_id, island, max(day) AS last_day, count(*) AS n FROM ordered GROUP BY hero_id,island
                )
                SELECT hero_id,sum(n) AS active_days,max(n) AS best_active_day_streak,
                       coalesce(max(n) FILTER (WHERE last_day >= (now() AT TIME ZONE 'UTC')::date-1),0) AS active_day_streak
                FROM streaks GROUP BY hero_id;

                CREATE VIEW warehouse_rank_statistics AS
                WITH ranked AS (
                    SELECT h.hero_id,h.player_id,h.hero_class_id,h.total_xp,h.level,h.last_activity_at,
                        coalesce(h.score,h.total_xp) AS score,
                        row_number() OVER overall AS rank,
                        row_number() OVER (PARTITION BY h.hero_class_id ORDER BY coalesce(h.score,h.total_xp) DESC,h.hero_id COLLATE "C") AS class_rank,
                        count(*) OVER () AS ranked_heroes,
                        lag(coalesce(h.score,h.total_xp)) OVER overall AS previous,
                        nth_value(coalesce(h.score,h.total_xp),50) OVER overall AS fiftieth
                    FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id=s.active_generation_id
                    WHERE h.total_xp>0 OR h.score>0
                    WINDOW overall AS (ORDER BY coalesce(h.score,h.total_xp) DESC,h.hero_id COLLATE "C")
                )
                SELECT hero_id,player_id,hero_class_id,total_xp,level,last_activity_at,score,rank,class_rank,ranked_heroes,
                    100.0*(ranked_heroes-rank)/nullif(ranked_heroes-1,0) AS share_outranked,
                    previous::numeric-score+1 AS points_to_next,
                    CASE WHEN rank<=50 THEN 0 ELSE fiftieth::numeric-score+1 END AS points_to_top_50
                FROM ranked;

                -- Player supplies the current roster. Do not copy display fields or infer membership from a party.
                CREATE VIEW warehouse_account_statistics AS
                WITH heroes AS (
                    SELECT h.player_id,h.hero_id,h.hero_class_id,h.total_xp,r.rank
                    FROM warehouse_hero_rankings h JOIN warehouse_state s ON h.generation_id=s.active_generation_id
                    LEFT JOIN warehouse_rank_statistics r ON h.hero_id=r.hero_id
                    WHERE h.player_id IS NOT NULL
                ), accounts AS (
                    SELECT player_id,min(rank) AS account_best_rank,sum(total_xp) AS account_total_xp
                    FROM heroes GROUP BY player_id
                ), activity AS (
                    SELECT h.player_id, count(DISTINCT h.hero_class_id) AS classes_played,
                        count(DISTINCT h.hero_class_id) FILTER (WHERE personal_outcome='victory') AS classes_with_win,
                        count(DISTINCT (game_session_id,dungeon_id)) FILTER (WHERE personal_outcome='victory') AS account_won_runs
                    FROM heroes h JOIN warehouse_hero_runs r USING (player_id,hero_id) GROUP BY h.player_id
                ), peers AS (
                    SELECT player_id,count(DISTINCT teammate_owner) AS account_teammates FROM warehouse_teammate_pairs
                    WHERE teammate_owner<>player_id GROUP BY player_id
                )
                SELECT a.*,coalesce(b.classes_played,0) AS classes_played,coalesce(b.classes_with_win,0) AS classes_with_win,
                       coalesce(b.account_won_runs,0) AS account_won_runs,coalesce(p.account_teammates,0) AS account_teammates
                FROM accounts a LEFT JOIN activity b USING(player_id) LEFT JOIN peers p USING(player_id);


                -- Internal diagnostic views. No names or public handles are materialised.
                CREATE VIEW warehouse_hero_progress AS
                WITH levels AS (
                    SELECT h.hero_id,h.total_xp,h.level,
                        h.total_xp - 100::numeric*(h.level-1)*h.level*(h.level+13)/3 AS xp_into_level,
                        100::numeric*h.level*(h.level+9) AS xp_for_next_level
                    FROM warehouse_hero_rankings h JOIN warehouse_state s ON s.active_generation_id=h.generation_id
                )
                SELECT *,xp_for_next_level-xp_into_level AS xp_remaining,
                       xp_into_level/xp_for_next_level AS level_progress FROM levels;

                CREATE VIEW warehouse_level_dates AS
                SELECT a.hero_id::text AS hero_id,l.target_level,min(a.occurred_at) AS level_reached_at
                FROM hero_xp_awards a
                CROSS JOIN LATERAL generate_series(a.previous_level+1,a.new_level) AS l(target_level)
                WHERE a.combat_id IS NOT NULL GROUP BY a.hero_id,l.target_level;

                CREATE VIEW warehouse_host_statistics AS
                SELECT hero_id,count(*) FILTER (WHERE hosted_win) AS hosted_wins FROM warehouse_lobby_runs GROUP BY hero_id;
                """
            );

        private static void DropFacts(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql(
                """
                DROP VIEW warehouse_host_statistics;
                DROP VIEW warehouse_level_dates;
                DROP VIEW warehouse_hero_progress;
                DROP VIEW warehouse_account_statistics;
                DROP VIEW warehouse_rank_statistics;
                DROP VIEW warehouse_activity_statistics;
                DROP VIEW warehouse_xp_statistics;
                DROP VIEW warehouse_lobby_runs;
                DROP VIEW warehouse_lobby_statistics;
                DROP VIEW warehouse_lobby_entries;
                DROP VIEW warehouse_teammate_statistics;
                DROP VIEW warehouse_teammate_pairs;
                DROP VIEW warehouse_wins_by_party_size;
                DROP VIEW warehouse_run_starts;
                DROP VIEW warehouse_run_statistics;
                DROP VIEW warehouse_combat_context;
                DROP VIEW warehouse_hero_runs;
                DROP VIEW warehouse_latest_evidence;
                DROP FUNCTION warehouse_check_stream(text,uuid,text,text,integer,integer,timestamptz,bigint,bigint[],boolean);
                DROP TABLE warehouse_stream_evidence;
                DROP VIEW warehouse_run_evidence;
                DROP VIEW warehouse_observed_streams;
                DROP VIEW warehouse_active_facts;
                DROP VIEW warehouse_score_components;
                DROP TABLE warehouse_score_rules;
                DROP TABLE warehouse_action_facts;
                """
            );
    }
}
