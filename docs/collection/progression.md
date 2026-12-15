# Événements Progression

Exchange `progression.events` (topic durable); progression déjà persistée, sans calcul ni attribution d'XP par le collecteur. [Contrat commun](contrat-commun.md).

| Clé de routage / message | Déclencheur et champs | Fixture JSON |
|---|---|---|
| `progression.xp-awarded.v1` / `XpAwarded` | Attribution déjà persistée. `xp_award_id: string` GUID; `actor: Actor`; `amount: optional uint64` présent >0 XP entiers; `total_xp_after: optional uint64` présent >= amount; `source: RewardSource`. Réception ne réattribue pas XP. | [xp-awarded](../fixtures/us-collecte-01/xp-awarded.json) |
| `progression.level-up.v1` / `LevelUp` | Transition de niveau persistée. `actor: Actor`; `previous_level: optional uint32` présent >=1; `new_level: optional uint32` présent > précédent (peut franchir plusieurs niveaux); `xp_award_id: string` GUID. | [level-up](../fixtures/us-collecte-01/level-up.json) |


### Première attribution réelle

Progression crédite 100 XP par héros participant à une victoire confirmée par
`dungeon.dungeon-run-ended.v1`. Une défaite ou un abandon ne crée aucun crédit.
Le couple héros/run identifie le crédit, y compris si un même run arrive sous
plusieurs identifiants de message. Le registre PostgreSQL est conservé entre
les générations du Warehouse.

Après persistance, le publieur envoie `progression.xp-awarded.v1` sur
`progression.events` avec l'identifiant stable du crédit et attend la
confirmation de RabbitMQ. Le journal de collecte conserve ensuite ce fait
et la génération suivante projette le total. La consolidation consulte Player
par lots pour les noms et classes des héros classés.

Pour déployer, rendre disponible `POST /internal/hero-ranking-profiles` sur
Player, puis donner au compte RabbitMQ Leaderboard le droit d'écrire sur
`progression.events` et activer `RabbitMq__PublishXpAwards`. L'adresse HTTP
interne de Player vient de `PlayerApi__BaseAddress`. Un rejeu du journal peut
aussi attribuer l'XP pour les anciennes victoires qui y figurent déjà.
