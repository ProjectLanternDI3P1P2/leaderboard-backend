# Événements Progression

Exchange `progression.events` (topic durable); progression déjà persistée, sans calcul ni attribution d'XP par le collecteur. [Contrat commun](contrat-commun.md).

| Clé de routage / message | Déclencheur et champs | Fixture JSON |
|---|---|---|
| `progression.xp-awarded.v1` / `XpAwarded` | Attribution déjà persistée. `xp_award_id: string` GUID; `actor: Actor`; `amount: optional uint64` présent >0 XP entiers; `total_xp_after: optional uint64` présent >= amount; `source: RewardSource`. Réception ne réattribue pas XP. | [xp-awarded](../fixtures/us-collecte-01/xp-awarded.json) |
| `progression.level-up.v1` / `LevelUp` | Transition de niveau persistée. `actor: Actor`; `previous_level: optional uint32` présent >=1; `new_level: optional uint32` présent > précédent (peut franchir plusieurs niveaux); `xp_award_id: string` GUID. | [level-up](../fixtures/us-collecte-01/level-up.json) |

## Du combat au classement

1. Dungeon accepte le rapport de Combat et enregistre `dungeon.combat-resolved.v1`.
   Reward effectue un seul tirage par victoire, quels que soient les ennemis et le butin.
2. Sur `rewards.progression`, la file `leaderboard.combat-xp` reçoit le Protobuf
   `CombatXp` de `Reward.Contracts` 7 sous la clé `rewards.combat-xp.v1`.
   Ces messages sont séparés du journal des événements de collecte.
3. Avant de créditer, Progression consulte Player par
   `GET /internal/game-sessions/{sessionId}/runs/{runId}/departures`.
   Seul un départ enregistré avant la fin effective du combat exclut le héros.
   Un héros tombé durant le combat reste éligible. En cas d’indisponibilité de Player,
   la livraison reste à rejouer. Un résultat mal formé est rejeté vers la file de rejet.
4. Une transaction prend un verrou par combat, puis par héros dans un ordre stable.
   Le registre `hero_xp_awards` conserve le montant, le nouveau cumul, les niveaux et
   les identifiants des événements. Sa contrainte unique porte sur `(combat_id, hero_id)`.
   Chaque crédit indique la source `Combat` et le `combat_id`. Un changement de niveau
   crée un seul événement, même pour plusieurs niveaux franchis.
5. Le publieur attend les confirmations RabbitMQ. Après une interruption il réutilise
   les identifiants persistés. Player applique les hausses de niveau. Le collecteur
   conserve les événements et la génération suivante projette le cumul maximum.
   Les noms et les classes viennent de `POST /internal/hero-ranking-profiles`.

Le coût pour passer du niveau N au suivant vaut `100 × N × (N + 9)` XP.
Après n passages, le seuil cumulé vaut `100 × n × (n + 1) × (n + 14) / 3`.
La barre d’XP du classement réel montre l’excédent dans le niveau courant et son coût.
Les 25 000 XP fixes restent réservés aux données de démonstration.

Une victoire contre le dernier boss suit le même traitement. La clôture du donjon
ne verse aucun bonus et n’annule aucun crédit. Rejouer le journal ne modifie jamais
le registre et ne relance aucun tirage. Aucune reprise historique des victoires
de donjon n’est effectuée.

## Activation

- Appliquer les migrations EF dans l’ordre. `CreditXpByCombat` conserve les éventuelles
  lignes du prototype sans identifiant de combat et les exclut des cumuls et envois.
  Ne pas revenir à la contrainte par run après les premiers crédits de combat.
- Provisionner les files et liaisons GitOps, les droits de lecture sur
  `leaderboard.combat-xp` et `leaderboard.raw-events` et l’écriture sur `progression.events`.
- Configurer `PlayerApi__BaseAddress` avec l’adresse interne de Player et activer
  `RabbitMq__Enabled`, `RabbitMq__ConsumeCombatXp`, `RabbitMq__PublishXpAwards`
  et `RawEventConsumer__Enabled`. Les files de rejet doivent être surveillées.
- La pile de développement de frontend-game construit les contrats depuis les sources.
  Pour la restauration standard, configurer la source NuGet GitHub Packages et fournir
  `GITHUB_PACKAGES_CREDENTIALS` au secret BuildKit de Compose.
