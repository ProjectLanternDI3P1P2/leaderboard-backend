# Make the Sonar quality gate block merges into `dev`

A pull request into `dev` cannot be merged while its SonarQube Cloud quality gate
fails. The gate was only informative until now, and pull requests were merged with
a failing one. It is the built-in "Sonar way" gate, which requires at least 80%
coverage on new code.

The required check is our own `SonarQube Cloud scan` job, run with
`sonar.qualitygate.wait=true` so that it fails when the gate fails. This applies to
the five backend services.

## Considered Options

Requiring `SonarCloud Code Analysis`, the check published by SonarQube Cloud itself,
needs no workflow change. It is never published on Dependabot pull requests, because
they skip the scan, so it would block them forever. GitHub reports a job skipped by
its `if:` condition as successful, so requiring our job lets them through.

## Exclusions

`**/Migrations/**` is excluded from the analysis in every service: EF Core generates
these files and nobody tests them, so they would fail the coverage condition for no
good reason. Business logic is never excluded.

`**/DTO/**` is excluded from coverage only. DTOs carry data and hold no business logic,
so testing them for the sake of the threshold is worthless, but they are still analysed.

Two services keep a path of their own:

- Dungeon excludes its room templates, which are static layouts without logic.
- Leaderboard excludes `scripts/**` from coverage only. It is real code and is still
  analysed.

## Consequences

A false positive is resolved in SonarQube Cloud, or with a `NOSONAR` comment that
targets a single line and states its reason. `NOSONAR` is not a way to get a pull
request through.

Administrators can still bypass the check, through a deliberate manual action. It is
meant for emergencies, such as a SonarQube Cloud outage, which now blocks merges.

See [ADR-0004](./0004-sonarqube-cloud-as-shared-static-analysis.md) for the choice of
the tool and [ADR-0005](./0005-sonar-treats-dev-as-the-reference-branch.md) for the
reference branch.
