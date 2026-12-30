# XP credited during one expedition

The existing authenticated progress endpoint accepts an optional run filter:

```text
GET /api/leaderboard/v1/heroes/progress?heroId={heroId}&runId={runId}
```

One to ten hero IDs can be requested, in their original order. Without `runId`,
the response is unchanged. With a nonempty run ID, each entry additionally exposes:

- `runXp`: the sum of confirmed combat XP awards for that hero and that run.
- `runCombatIds`: the distinct combat IDs behind those credits.
- `runSettledCombatIds`: settled combat IDs, including confirmed exclusions that
  award no XP. These prevent the report from waiting for a credit that cannot arrive.

The current level, XP into the level and XP threshold retain their existing live
meaning. They can include later expeditions when an older run is reopened.
Legacy rows without a combat ID do not contribute to these run fields. Awards
from other runs are excluded. The query reads the existing indexed XP ledger;
no schema migration or new gRPC package is required.

Credits arrive asynchronously. A zero run total means no combat award has been
credited yet; it is not evidence that every pending award is settled. The game
compares `runSettledCombatIds` with Combat's victorious-combat IDs and waits until
every expected decision is settled. The report appears only after this check and
a fresh final loot read. The settlement query precedes the award query so a new
decision cannot certify completeness against an older XP total in the same response.

`HeroProgressEndpointTests` checks isolation between runs and legacy rows, current
progress, validation and the unchanged response without the optional filter.
