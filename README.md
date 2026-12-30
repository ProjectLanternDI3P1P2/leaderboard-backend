# Leaderboard Backend

[Avancement actuel et reste à faire](docs/avancement.md)

[Architecture des communications](docs/architecture/ARCHITECTURE_DES_COMMUNICATIONS_MICROSERVICES.fr.md) · [Décisions architecturales](docs/adr)

[Catalogue actuel des statistiques et succès — XLSX](docs/catalogue-statistiques.xlsx).
Le classeur distingue les 312 clés exposées, les 18 réservées et les 100 règles de succès,
avec les priorités et les sources du code. Sa régénération est décrite dans l'avancement.

[Automatisation des contrats et contrôles de livraison](docs/contract-lifecycle.md)

[Consulter les 312 statistiques et les 100 succès de héros et de compte](docs/statistics-explorer.md)

[Sessions, collections et économie du lot D](docs/statistics-context.md)

[Exploration, combat, inventaire et succès du lot C](docs/statistics-advanced.md)

[Classement, périodes et succès du lot B](docs/statistics-ranking.md)

**Démarrage local : [guide rapide en français](docs/demarrage-local.md).**

**Collecte d'événements et contrats producteurs : [index collection](docs/collection/README.md).**

**Variables RabbitMQ et MongoDB pour l'OPS : [exemples de configuration](docs/ops/README.md).**

Deployment parameters and target service communications are documented in
[deployment configuration](docs/deployment-configuration.md).

The Leaderboard microservice: a .NET 10 Clean Architecture solution, its CI
pipeline, and its release flow. Player owns player profiles and heroes.
Leaderboard stores event-derived player statistics and a hero ranking table.
In Development only, an idempotent seed adds 220 demonstration heroes. Three
belong to the local Keycloak `demo` account configured in
`appsettings.Development.json` and use the same hero IDs as Player's Development
roster. Other accounts do not inherit them. Three heroes simulate deleted
accounts, leaving 217 visible heroes with 15 demonstration statistics each.

Vocabulary is defined in [CONTEXT.md](./CONTEXT.md). Shared technical choices are
recorded in [BACKEND_TECHNICAL_DECISIONS.md](./docs/BACKEND_TECHNICAL_DECISIONS.md),
and the decisions behind this repository's own shape in [docs/adr](./docs/adr).

## Structure

```text
Leaderboard.Domain/          entities, enums, domain services, repository interfaces
Leaderboard.Application/     commands, queries, handlers, validators, pipeline behaviours
Leaderboard.Infrastructure/  EF Core, repository implementations, external services
Leaderboard.Presentation/    HTTP API: controllers, DTOs, middleware
Leaderboard.Contracts        owned Protobuf contracts for Leaderboard events
Leaderboard.Test/             xUnit tests for all of the above
```

`Presentation` is the Clean Architecture layer name for the HTTP API. There is no
user interface.

## Commands

```powershell
dotnet tool restore
dotnet restore Leaderboard.Presentation.slnx
dotnet build Leaderboard.Presentation.slnx
dotnet test --solution Leaderboard.Presentation.slnx
dotnet run --project Leaderboard.Presentation/Leaderboard.Presentation.csproj
```

## Dependencies

`NuGet.config` maps `Player.Contracts`, `Dungeon.Contracts` and `Reward.Contracts`
to GitHub Packages. Their exact versions are declared in `contracts.json`; the
other dependencies restore from nuget.org. Configure package read access before
restoring. Host builds use `NuGetPackageSourceCredentials_github`; Compose passes
`GITHUB_PACKAGES_CREDENTIALS` through a BuildKit secret. See the
[local setup guide](docs/demarrage-local.md) for both modes.
The central collection contract is defined in `leaderboard.collection.v1`; it is
independent of the legacy `leaderboard.events.v1`. See the five producer guides
under [docs/collection](docs/collection/README.md). The format is available here;
external squad adoption is not asserted.

## Running the stack

```bash
docker compose up -d --build
```

The API listens on <http://localhost:8080>, Postgres on host port 5433, and the
RabbitMQ management UI on <http://localhost:15672> (`leaderboard` / `leaderboard`). Because
`ASPNETCORE_ENVIRONMENT` is `Development`, the OpenAPI document is served at
`/openapi/v1.json` and the Scalar UI at `/scalar`.

```bash
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
docker compose down
```

Apply the EF Core migrations before calling endpoints that persist data:

```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project Leaderboard.Infrastructure --startup-project Leaderboard.Infrastructure
```

## Toolchain

The SDK version is pinned in `global.json`; `dotnet tool restore` installs the
coverage collector, EF Core Tools, CSharpier, and the git-hook runner declared in
`.config/dotnet-tools.json`.
Run `dotnet husky install` once per clone to enable the pre-commit hook — git
hook paths are local configuration and cannot be committed.

## Configuration

PostgreSQL is configured through the `ConnectionStrings` section.

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=leaderboard;Username=leaderboard",
    "PasswordFile": "/run/secrets/postgres_password"
  }
}
```

`PasswordFile` is optional. It injects the password from a Docker or Kubernetes
secret instead of storing it in the configuration file.

## Database migrations

`Leaderboard.Infrastructure` owns both the migrations and the design-time
`LeaderboardDbContextFactory`, including the EF Core Design dependency. The factory
loads the Presentation configuration from the repository root and lets
`ConnectionStrings__DefaultConnection` override it.

```powershell
dotnet tool restore
dotnet tool run dotnet-ef migrations add <MigrationName> --project Leaderboard.Infrastructure --startup-project Leaderboard.Infrastructure
dotnet tool run dotnet-ef database update --project Leaderboard.Infrastructure --startup-project Leaderboard.Infrastructure
```

Development startup applies them. Production-like deployments must
run migrations as a controlled rollout step, never by every application instance.

For host-based development, `appsettings.Development.json` targets the Compose
PostgreSQL port `5433`. The Compose API uses its own `postgres:5432` connection.

## Asynchronous messaging

The canonical ingestion contract is `leaderboard.collection.v1.GameEventEnvelope`,
with 27 typed event routes documented in [the catalogue](docs/collection/README.md).
The consumer and immutable MongoDB journal come from PR #10; the warehouse comes from PR #14.
The complete AMQP body is archived before ACK, including invalid/unknown envelopes.
See [integration decisions](docs/collection/integration-pr-10-14.md),
[deployment configuration](docs/deployment-configuration.md) and [OPS notes](docs/ops/README.md).

For the opt-in [k6 collector capacity test](scripts/collection/README.md), use a dedicated test stack. It checks 30,000 broker confirmations and stored messages over ten minutes.

## Warehouse rebuild

The warehouse publishes player statistics, league tables and hero rankings as atomic
generations. Projection v9 reuses the SQL fact history introduced in v8 and applies
increments. A full rebuild or a new decoding of older receipts may still need the
retained MongoDB bodies. The generation model is described in
[ADR-0038](./docs/adr/0038-rebuild-the-warehouse-into-a-new-generation-from-the-raw-event-store.md).
The rebuild endpoints require a trusted `X-User-Id` and the `operator` role in
`X-Roles`. The gateway derives both from the validated Keycloak token. In local
direct calls, `X-Roles` may be comma-separated; the gateway sends Keycloak's
`realm_access` JSON object.

The worker checks for new valid raw events every minute
(`Warehouse__Rebuild__AutomaticInterval`). A missing Player profile, updated scoring rules or a counter
backfill can also trigger a rebuild without new game events. Only one rebuild
can be pending or running at a time. Reads keep using the current generation
until the new one is complete.

| Endpoint | Does |
| --- | --- |
| `POST /api/leaderboard/v1/warehouse/rebuilds` | Requests a full rebuild (202, or 409 if one is pending or running) |
| `POST /api/leaderboard/v1/warehouse/rebuilds/{id}/resume` | Resumes an interrupted or failed rebuild from its checkpoint |
| `GET /api/leaderboard/v1/warehouse/rebuilds/{id}` | Report: status, events processed, applied, deduplicated, ignored, most recent one |
| `GET /api/leaderboard/v1/players/me/heroes/{heroId}/statistics/explorer?category=1&locale=en` | Private catalogue and measurements for one family |
| `GET /api/leaderboard/v1/players/me/heroes/{heroId}/achievements` | Private hero targets, progress and confirmed grants |
| `GET /api/leaderboard/v1/players/me/achievements` | Private account targets, shared across heroes |
| `GET /api/leaderboard/v1/players/me/wallet-statistics` | Private wallet aggregates for the resolved account |
| `GET /api/leaderboard/v1/players/{playerId}/statistics` | Statistics of a player, from the last consolidated generation |
| `GET /api/leaderboard/v1/leaderboard?page=1&pageSize=20` | League table, from the last consolidated generation |
| `GET /api/leaderboard/v1/public?page=1&pageSize=50` | Public hero ranking, 50 heroes per page by descending score, with stable hero-ID ties |
| `GET /api/leaderboard/v1/heroes/progress?heroId={id}&heroId={id}` | Live level and XP of 1 to 10 heroes, with their last credited combat |

### Player profiles and run history

Anyone can request `GET /api/leaderboard/v1/public/players/{reference}` with a
Player UUID or public handle. The public ranking supplies `profileRef` on linked
rows while keeping `playerId` null. Only the authenticated compatibility route
`GET /api/leaderboard/v1/players/{playerId}/profile` resolves `me`.

Deploy Player's batch handle support first. Apply the `PublicProfileHandle`
migration before rolling out Leaderboard. The periodic worker detects missing
or changed handles even without new events. Existing links appear on publication.
Development seed rows use the demo reference while demo mode is active.

 Optional filters are `heroId`, `outcome` (victory,
defeat or abandoned) and `page` (starting at 1). The response includes all
active heroes, their all-time ranks and statistics, and 20 runs per page in
descending order of completion. A missing player or a hero outside their active
roster returns 404. An unavailable Player service returns 503.

Deploy Player with hero IDs in public profiles before applying the
`PlayerRunHistory` migration and updating Leaderboard. The warehouse scheduler
replays retained events once for version 6. Until publication, old facts without
completion times are omitted. Each hero gets one entry per distinct terminal
message. A starting hero absent from a winning roster receives a defeat.
The XP shown is the sum of recorded combat credits for that hero, session and run.
The preview uses the same query for its four rows. Both views use `finalFloor`
from Dungeon. This replaces the simulated room and boss fields in the preview.
Development seed history is labelled with `isDemo`.

### Live hero progress

`GET /api/leaderboard/v1/heroes/progress` reads the XP ledger instead of the
published ranking, so it is exact as soon as a combat is credited. It requires
`X-User-Id` (401) and 1 to 10 valid `heroId` values (400). The response has one
entry per distinct hero, in the order asked, and is never cached:

```json
[
  {
    "heroId": "1f1e7721-e9bc-4ac4-a53c-86952e8a889f",
    "level": 2,
    "xpIntoLevel": 340,
    "xpForNextLevel": 2200,
    "lastCombatId": "0b0f4f0e-3c1d-4a53-9d0a-6f1f8f1f2a11",
    "lastCombatXp": 118
  }
]
```

A hero without credited XP, or an unknown one, is level 1 with 0 of 1000 XP and
both `last…` fields null.

### Ranking queries

The public ranking accepts the same query controls as the authenticated hero
ranking. `class` accepts `warrior`, `shaman` or `mage`. `period` accepts
`all-time` (default), `season` or `week`. `search` matches hero and player
names without regard to case. Both `/public` and `/heroes` return the same
`catalogue` with key, label, sortable, counted and multiplier for each statistic.
`sort` accepts `score` (default), `total-xp`, `level`, `win-rate`, `last-activity`
and `dungeons_completed`. Both unknown and non-sortable keys return HTTP 400.
Entries keep `totalXp` and `score` separate. For the dungeon sort, `sortValue`
contains the win count. Ties in other sort modes use the published score,
then hero ID. Name search filters the ranked results before pagination and
preserves their ranks. The podium, top heroes and class leaders describe the full
filtered and sorted result. Anonymous responses include display names and omit
player account IDs.

The warehouse publishes all-time, weekly and seasonal rankings. Weeks start on
Monday at 00:00 UTC; seasons are UTC calendar quarters. Responses include
`periodInfo` with boundaries and coverage. A period without data remains empty.
Closed periods can receive revisions for late facts under their published rules.
See [periods and ranking](docs/statistics-ranking.md).

The hero ranking projection reads validated `HeroCreated`, `XpAwarded` and `LevelUp`
events. A rebuild publishes hero scores only when its generation completes; an
interrupted rebuild leaves the previous generation visible. After publication, even an empty
generation takes precedence over the Development seed. Before the first
publication, Development shows seeded heroes with an owner.

For a presentation, set `DevelopmentSeed__UseDemoRanking=true` in Development
to keep the public and personal rankings, hero details and statistics on the
seed across rebuilds. Event processing and publication continue in the background.
The setting defaults to false and is ignored outside Development.

### Scoring rules

The default score adds XP, 50 points per dungeon won, 5 per defeated boss and 2
per defeated mini-boss. Monster credits require the matching Dungeon acceptance
and `combat.combat-completed.v1` result for an eligible hero; a KO, an early
departure or incomplete proof prevents those credits. Victory confirmations also
require Reward proof. The preceding `combat.combat-ended.v1` earns no points.
A dungeon victory alone never implies a boss kill. New statistics are excluded
by default and their multiplier defaults to one.

Apply the complete EF migration history before deploying the current application.
`PublishRankingScores` introduced scoring in projection v5; the current projection
is v9. The [foundation guide](docs/statistics-foundation.md) explains the replay
required for generations predating SQL facts. Rule changes can trigger a publication
without new game events. Scores and their rules become visible in the same
PostgreSQL transaction; readers keep the previous generation until then.

Use identical `Ranking:Statistics` settings on every worker replica. For example,
these environment overrides give 100 points per win and count completed matches
at 50 points each. Omit the overrides to return to the default formula.

```sh
Ranking__Statistics__dungeons_completed__Multiplier=100
Ranking__Statistics__games_completed__Counted=true
Ranking__Statistics__games_completed__Multiplier=50
```

The supported score inputs are `total-xp`, `level`, `lobbies_joined`,
`dungeons_started`, `games_completed`, `dungeons_completed`, `bosses_killed`
and `secondary_bosses_killed`. Multipliers are non-negative integers.
Display-only fields and unprojected demo statistics cannot be enabled.
See the [acceptance results](docs/recette-us-369.md).

### Hero deletion

Apply the `ExcludeUnlinkedHeroes` migration and set `PlayerApi__BaseAddress` to
Player's internal API. The worker checks `POST /internal/hero-ranking-profiles`
in batches of 100 IDs, including heroes without XP. Player returns names and
classes for active heroes and omits deleted or unknown IDs. A failed request
prevents publication. Without a configured Player API, event-only rebuilds
cannot detect new deletions.

At publication, missing heroes leave public and personal rankings and detail
views. The same transaction removes their snapshots from every generation
and clears matching seed owner IDs and names. The table
`warehouse_excluded_heroes` stores only hero IDs so that even a partial replay
cannot recreate an owner link. A fresh rebuild can lift an exclusion if Player
explicitly returns an active profile for a previously unknown ID.

The rebuild still counts historical matches in player action totals. It never
rewrites the MongoDB receipts or the separate [combat XP ledger](docs/collection/progression.md).
The [integration tests](Leaderboard.Test/Integration/HeroRanking/HeroDeletionTests.cs)
exercise deletion, replay and Player outages against PostgreSQL and MongoDB.

To request an immediate rebuild locally, run

```bash
curl -X POST -H "X-User-Id: local-operator" -H "X-Roles: operator" http://localhost:8080/api/leaderboard/v1/warehouse/rebuilds
```

The performance test seeds millions of events, so it only runs on demand:

```powershell
$env:LEADERBOARD_PERF_EVENT_COUNT = "5000000"
dotnet test --solution Leaderboard.Presentation.slnx --filter-class "*WarehouseRebuildPerformanceTests"
```

## Branching flow

```text
feature/xxx --merge commit--> dev --merge commit--> main --> tag + CHANGELOG
                         ^                      |
                         +----- back-merge -----+
```

- `dev` is the default branch. Open every feature pull request against it and
  merge it with a **merge commit**: every commit keeps its author and its own
  line in the history.
- Promote by opening a pull request from `dev` to `main`, also merged with a
  **merge commit**. Never squash or rebase — release-please reads the individual
  commits ([ADR-0002](./docs/adr/0002-merge-strategy-depends-on-the-target-branch.md)).
- release-please then maintains independent release pull requests on `main` for
  the application and the Protocol Buffer contracts. Merging one writes its
  changelog, bumps only its version and tags it (`vX.Y.Z` for the application,
  `leaderboard-contracts-vN.0.0` for contracts).
- A back-merge from `main` to `dev` follows automatically
  ([ADR-0003](./docs/adr/0003-automatic-back-merge-from-main-to-dev.md)).

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org):
`feat:` and `fix:` appear in the changelog and move the version, everything else
(`chore:`, `ci:`, `refactor:`, `test:`, `docs:`, `build:`, `style:`) is hidden and
moves nothing. Since every commit reaches `main`, every commit message is checked:
by a `commit-msg` hook locally and by the `Commitlint` job in CI. The full rules
are in [docs/GIT_RULES.md](./docs/GIT_RULES.md).

## Continuous integration

| Workflow | Runs on | Does |
| --- | --- | --- |
| `ci.yaml` | PR to `dev` / `main`, push to `main` | Calls the reusable lint, test and build workflows |
| `commitlint.yaml` | PR to `dev` / `main` | Checks every commit message of the pull request |
| `sonar.yaml` | PR and push to `dev`, except Dependabot | Builds and tests under the SonarScanner for .NET, uploads coverage |
| `security.yml` | PR to `dev` / `main`, push to `main` | Trivy filesystem scan, zizmor workflow audit |
| `release-please.yaml` | push to `main` | Maintains the release pull request |
| `publish-contracts.yaml` | `leaderboard-contracts-v*` tags | Checks the package and publishes it to GitHub Packages |
| `back-merge.yaml` | after a release | Opens and merges `main` → `dev` |

Formatting is enforced by `dotnet csharpier check .`. CSharpier runs locally on
staged C# files through Husky.Net, alongside a `commit-msg` hook checking the
Conventional Commits format. Run `dotnet tool restore` then `dotnet husky install`
once per clone.

## Integration tests

The suite covers HTTP reads, MongoDB receipts, RabbitMQ collection, PostgreSQL
projections, XP, periods and achievements. Start the three dependencies, then run:

```bash
docker compose up -d --wait postgres mongo rabbitmq
dotnet test --solution Leaderboard.Presentation.slnx --parallel none
```

The append-only role checks require authenticated MongoDB as configured in CI.
See [local tests and connection settings](docs/demarrage-local.md).

Each fixture creates and drops a unique database, then applies the service
migrations. Set
`LEADERBOARD_TEST_DATABASE_CONNECTION` to use another administrative PostgreSQL
connection; it is never reset itself.

## Setting up a new repository from this template

1. Create the repository **public** (SonarQube Cloud's free tier requires it).
2. Import the organisation into SonarQube Cloud and create the project, then:
   - **Branches**: delete the `dev` entry SonarQube Cloud created on its own,
     then rename the main branch from `main` to `dev` — the rename is refused
     while a branch of that name already exists. The free plan covers one
     long-lived branch, and `dev` is the one that matters (ADR-0005).
   - **Administration → Analysis method**: switch **Automatic Analysis off**.
     Left on, it competes with the scanner and every CI analysis fails.
   - **Administration → New code**: previous version (ADR-0005).
3. Add `SONAR_TOKEN` and `BOT_TOKEN` as secrets. `BOT_TOKEN`, not the default
   `GITHUB_TOKEN`: a pull request opened by the latter triggers no workflow, so
   the release pull request would never get a CI run.
4. Set `dev` as the default branch and protect both `dev` and `main`. Required
   checks: `Lint / CSharpier`, `Test / dotnet test`, `Build / dotnet build`,
   `Trivy Security Scan`, `GitHub Actions audit`, `Commitlint`,
   `SonarQube Cloud scan` (ADR-0039). The last one is skipped on Dependabot pull
   requests, which GitHub counts as a success. Keep "require linear history" **off**, or the merge
   commits this flow depends on become impossible.
5. Add one ruleset on `dev` and `main` allowing **merge commits** only, so the
   merge strategy is enforced rather than merely written down (ADR-0007). No
   bypass is needed. Disable squash and rebase merging in the repository
   settings too.
6. Enable auto-merge on the repository; the back-merge workflow uses it.
7. Rename the template projects to your service name, and update `/k:` and
   `/o:` in `.github/workflows/sonar.yaml`.

## Contrats et intégration des événements

Le format de référence est `leaderboard.collection.v1.GameEventEnvelope` :
[contrat et fiches producteurs](docs/collection/README.md).
Les cinq services .NET 10 utilisent le package partagé `Leaderboard.Contracts` :
[installation et publication](docs/collection/package-nuget.md).
Le consommateur et le stockage MongoDB proviennent de la PR #10 ; la projection
PostgreSQL et sa reconstruction proviennent de la PR #14.
Voir [décisions de fusion](docs/collection/integration-pr-10-14.md) et
[configuration](docs/deployment-configuration.md).

## Statistics and evidence (projection v9)

The current explorer contains 312 statistics in 17 families. There are 100 active
achievement rules across heroes, classes and accounts. Unknown or partial proof
must remain visible; the catalogue size does not certify production coverage.
See the [API guide](docs/statistics-explorer.md),
[proof reconciliation](docs/statistics-reliability.md) and
[remaining work](docs/avancement.md).
