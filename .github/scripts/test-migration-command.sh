#!/usr/bin/env bash
set -euo pipefail

# Only the disposable PostgreSQL service declared by _test.yaml is used.
export PGHOST=localhost PGPORT=5432 PGUSER=leaderboard PGDATABASE=postgres
database=leaderboard_migration_smoke
psql -v ON_ERROR_STOP=1 -c "CREATE DATABASE ${database}"
export PGDATABASE="${database}"
psql -v ON_ERROR_STOP=1 -c 'CREATE SCHEMA leaderboard AUTHORIZATION leaderboard'

output="${RUNNER_TEMP}/leaderboard-migration-smoke"
dotnet publish Leaderboard.Presentation/Leaderboard.Presentation.csproj \
  --configuration Debug --no-build --no-restore --output "${output}"

export ASPNETCORE_ENVIRONMENT=Production
export CONNECTIONSTRINGS__DEFAULTCONNECTION="Host=localhost;Port=5432;Database=${database};Username=leaderboard;Search Path=leaderboard"
printf 'ci-only-password' > "${output}/password"
export CONNECTIONSTRINGS__PASSWORDFILE="${output}/password"

timeout 120s dotnet "${output}/Leaderboard.Presentation.dll" --migrate

expected=$(find Leaderboard.Infrastructure/Migrations -name '*.cs' ! -name '*.Designer.cs' ! -name '*Snapshot.cs' | wc -l)
applied=$(psql -At -c 'SELECT count(*) FROM leaderboard."__EFMigrationsHistory"')
[[ "${expected}" -gt 0 ]]
[[ "${applied}" -eq "${expected}" ]]

# A repeat migration must exit successfully and preserve the same history.
timeout 120s dotnet "${output}/Leaderboard.Presentation.dll" --migrate
[[ "$(psql -At -c 'SELECT count(*) FROM leaderboard."__EFMigrationsHistory"')" -eq "${applied}" ]]

# The migration creates the warehouse state singleton before any events exist.
[[ "$(psql -At -c 'SELECT count(*) FROM leaderboard.warehouse_state')" -eq 1 ]]
[[ "$(psql -At -c 'SELECT count(*) FROM leaderboard.warehouse_state WHERE id = 1 AND active_generation_id IS NULL AND previous_generation_id IS NULL AND activated_at IS NULL AND consolidated_until IS NULL')" -eq 1 ]]

# The production achievement definitions are versioned reference data. A fresh
# install and a repeated migration must leave exactly one active v1 per rule.
[[ "$(psql -At -c 'SELECT count(*) FROM leaderboard.warehouse_ranking_rules WHERE retired_at IS NULL')" -eq 100 ]]
[[ "$(psql -At -c 'SELECT count(DISTINCT achievement_id) FROM leaderboard.warehouse_ranking_rules WHERE version = 1 AND retired_at IS NULL AND target > 0')" -eq 100 ]]

[[ "$(psql -At -c "SELECT count(*) FROM leaderboard.warehouse_ranking_rules WHERE scope='hero' AND hero_class IS NULL AND retired_at IS NULL")" -eq 36 ]]
[[ "$(psql -At -c "SELECT count(*) FROM leaderboard.warehouse_ranking_rules WHERE scope='player'")" -eq 40 ]]
[[ "$(psql -At -c 'SELECT count(*) FROM leaderboard.warehouse_achievement_text JOIN leaderboard.warehouse_ranking_rules USING(achievement_id,version) WHERE retired_at IS NULL')" -eq 100 ]]

# Migrate-only must not create heroes, grants, evaluations or any development data.
counts=$(psql -At -v ON_ERROR_STOP=1 <<'SQL'
SELECT format('SELECT count(*) FROM %I.%I;', schemaname, tablename)
FROM pg_tables WHERE schemaname = 'leaderboard' AND tablename NOT IN ('__EFMigrationsHistory', 'warehouse_state', 'warehouse_ranking_rules', 'warehouse_achievement_text')
\gexec
SQL
)
if grep -Eq '[1-9]' <<< "${counts}"; then
  echo "Migration command unexpectedly inserted application data." >&2
  exit 1
fi

# Missing mounted credentials must fail instead of reporting success or starting HTTP.
set +e
timeout 15s env CONNECTIONSTRINGS__PASSWORDFILE="${output}/missing-password" \
  dotnet "${output}/Leaderboard.Presentation.dll" --migrate > "${output}/failure.log" 2>&1
status=$?
set -e
if [[ "${status}" == 0 || "${status}" == 124 ]]; then
  echo "Migration command did not fail promptly for missing credentials." >&2
  exit 1
fi
echo "Migration command passed: apply, repeat, no development seed, failure exit."
