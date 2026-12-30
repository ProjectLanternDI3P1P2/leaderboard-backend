# Événements Progression

Le topic durable `progression.events` transporte les gains déjà enregistrés. Le collecteur ne verse aucune XP. [Contrat commun](contrat-commun.md).

| Clé de routage / message | Déclencheur et champs | Fixture JSON |
|---|---|---|
| `progression.xp-awarded.v1` / `XpAwarded` | L’attribution conserve `xp_award_id`, `actor`, `amount` strictement positif, `total_xp_after` au moins égal au gain et `source`. | [xp-awarded](../fixtures/us-collecte-01/xp-awarded.json) |
| `progression.level-up.v1` / `LevelUp` | `actor` franchit un ou plusieurs niveaux en passant de `previous_level` à `new_level`. `xp_award_id` lie la transition au crédit. `curve_version` (champ 5) est un entier positif facultatif, absent sur les anciens crédits. | [level-up](../fixtures/us-collecte-01/level-up.json) |

## Du combat au classement

1. Dungeon accepte le rapport de Combat et enregistre `dungeon.combat-resolved.v1`.
   Reward effectue un seul tirage par victoire, quels que soient les ennemis et le butin.
2. Sur `rewards.progression`, la file `leaderboard.combat-xp` reçoit le Protobuf
   `CombatXp` de `Reward.Contracts`, à la version épinglée dans
   [contracts.json](../../contracts.json), sous la clé `rewards.combat-xp.v1`.
   Ces messages sont séparés du journal des événements de collecte.
3. Avant de créditer, Progression consulte Player par
   `GET /internal/game-sessions/{sessionId}/runs/{runId}/departures`.
   Seul un départ enregistré avant la fin effective du combat exclut le héros.
   La formule 2 de Reward exclut déjà les héros KO et applique la réduction
   de groupe au montant. Les anciens messages de formule 1 ne prouvent pas
   que tous les bénéficiaires sont restés debout. En cas d’indisponibilité de Player,
   la livraison reste à rejouer. Un résultat mal formé est rejeté vers la file de rejet.
4. Une transaction prend les verrous du message source et du combat, puis
   ceux des héros dans un ordre stable. Elle fige le contexte et les décisions
   individuelles indiqués ci-dessous, y compris si aucun héros ne reçoit d’XP.
   Le registre `hero_xp_awards` conserve le montant, le nouveau cumul, les niveaux et
   les identifiants des événements. Sa contrainte unique porte sur `(combat_id, hero_id)`.
   Chaque crédit indique la source `Combat` et le `combat_id`. Un changement de niveau
   crée un seul événement, même pour plusieurs niveaux franchis.
5. Le publieur attend les confirmations RabbitMQ. Après une interruption il réutilise
   les identifiants persistés. Player applique les hausses de niveau. Le collecteur
   conserve les événements et la génération suivante projette le cumul maximum.
   Les noms et les classes viennent de `POST /internal/hero-ranking-profiles`.

## Contexte et lecture statistique

- `combat_xp_receipts` identifie le premier message Reward accepté par combat.
  Les identifiants source et Dungeon distinguent le tirage du résultat de combat.
  Conserver séparément les versions de schéma et de formule, l’étage, la difficulté,
  le montant net, l’heure métier et l’heure de réception de la livraison validée.
  Une taille de groupe de zéro dans le message devient `NULL` en SQL. Pour
  distinguer solo et groupe, utiliser en priorité les participants du départ
  du même run et de la même session. D’anciens producteurs estimaient la taille
  d’une partie d’après le nombre de combattants.
- `combat_xp_decisions` conserve une ligne par bénéficiaire proposé, avant
  exclusion des départs. `left_at` est l’heure communiquée par Player et
  `checked_at` celle du contrôle. Un départ exactement à la fin reste éligible.
  Une rediffusion avec un autre identifiant de transport ne change rien aux
  décisions, même après un premier résultat sans crédit.
- `hero_xp_awards` fait foi pour les montants versés. Joindre les décisions
  sur `combat_id` et `hero_id`, et les messages de progression sur
  `xp_award_id = hero_xp_awards.id`. Sommer les montants du registre une
  seule fois. La date d’écriture `credited_at` et la version de courbe
  `curve_version` restent inconnues pour les anciens crédits. Ne pas déduire
  ces valeurs de la date de migration.

## Courbe de progression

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
