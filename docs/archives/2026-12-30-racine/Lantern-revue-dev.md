# Lantern · Revue du classement et de la collecte au 23 décembre 2026

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `Lantern-revue-dev.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../passation/README.md) pour reprendre le service.

[Catalogue des 330 statistiques](Lantern-statistiques.xlsx) · [Inventaire par squad](Lantern-inventaire-collecte.xlsx) · [Catalogue en texte](Lantern-statistiques.md) · [Inventaire en texte](Lantern-inventaire-collecte.md) · [JSON](Lantern-inventaire-collecte.json)

**102 des 330 statistiques ont déjà leurs données de départ accessibles** selon les définitions retenues et sous réserve de couverture de l’historique. 84 reposent sur SQL ou une API et 18 demandent une projection du brut. Ces chiffres mesurent la disponibilité des entrées. Le catalogue recense 31 indicateurs existants et 79 calculables, dont quatre mesures de score incomplètes et quatre agrégats qui demandent un calendrier.

**Priorité proposée** — Enregistrer les faits détaillés à la réception avant de modifier les compteurs. Cela permettra de calculer de nouveaux ratios, séries et succès à partir des tables de faits. Un champ jamais émis, une période sans historique ou un défaut de collecte peut encore imposer une reprise ou empêcher tout calcul rétroactif.

## Ce qui change après vérification des branches

Le passage à [Leaderboard v2.7.0](../../../CHANGELOG.md) et à ses contrats v4 a modifié les versions et les journaux de changements depuis la révision précédemment examinée. Les changements qui affectent le calcul viennent surtout des autres services.

| Cas | Observation vérifiée | Conséquence pour les statistiques |
|---|---|---|
| Départ en cours de partie | [Player](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/LeaveRun/LeaveRunCommand.cs) autorise un membre hors combat à quitter une partie active ou en pause. Le propriétaire passe par l’abandon collectif. [Dungeon](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Entities/DungeonRun.cs) retire le participant et garde le groupe initial pour la réduction d’XP. | P02 sert aussi au lobby. Ajouter phase, run, date effective et ordre. P14 documente le retrait. Le solo/groupe reste déterminé par D01. |
| Résultat individuel | [L’historique](../../../Leaderboard.Infrastructure/Persistence/Repositories/HeroRankingQueries.Profiles.cs) et [la projection](../../../Leaderboard.Infrastructure/Persistence/Warehouse/PostgresWarehouseStore.cs) rapprochent départ et fin. Le héros sorti peut donc recevoir une défaite lorsque les autres gagnent. | Décision produit à prendre pour `games_completed`. La [documentation de groupe](../../group-ranking.md) suppose encore le groupe verrouillé. L’[ADR-GLOB-015 proposé](../../adr/ADR-GLOB-015-group-rewards-and-ranking.md) exclut le sortant. Garder issue collective, issue personnelle et présence séparées pour pouvoir appliquer les deux règles. |
| Crédit d’XP | [Player](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Infrastructure/Persistence/Repositories/GameSessionRepository.cs) distingue les sorties des clôtures. Le [registre](../../../Leaderboard.Infrastructure/Persistence/CombatXpLedger.cs) écarte les départs strictement antérieurs à la fin du combat. | Une sortie postérieure ne retire pas les crédits acquis. Conserver l’instant de référence, l’éligibilité, sa raison et la version de formule. |
| Changement de héros | [Player](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/ChangeSessionHero/ChangeSessionHeroCommandHandler.cs) garde l’heure d’arrivée du joueur. | Créditer l’entrée au héros sélectionné à l’arrivée et le lancement au héros présent au départ. Calculer l’attente par joueur et session. P15 permettrait de détailler les sélections. |
| KO et spectateur | [Dungeon](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Services/EncounterCombatStarter.cs) envoie les joueurs spectateurs séparément des combattants à [Combat](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/Entities/CombatInstance.cs). | C12 décrit une autorisation de regarder. Un spectateur du combat suivant ne compte ni dans son effectif, ni dans ses victoires ou son XP. Exclure les pas de fantôme de la découverte. |
| Fioles et piles | [Fioles](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Flasks.cs) rechargées à l’entrée du run. [Inventaire](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Inventory.cs) avec une pile de 32 unités au maximum par objet empilable. [Reward](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Reward.cs) enregistre la quantité ajoutée. | Distinguer une recharge R15, une demande R16 ou R17, un débit R07, un effet et une attribution R02. Identifier chaque ligne de gain et chaque usage. Une instance peut recevoir plusieurs crédits. |
| Interface | Le [site](https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/37a3509a47d7f6b09f549cabb13b7e469932d6bb/app/features/leaderboard/api/leaderboardApi.ts) utilise le profil connecté de Leaderboard. Quatre des six compteurs du héros correspondent aux quinze clés du [catalogue statique](https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/37a3509a47d7f6b09f549cabb13b7e469932d6bb/app/features/leaderboard/statisticsCatalogue.ts). | Afficher aussi `runs_solo` et `runs_in_party`. Exploiter les informations de groupe de l’historique. Dans le jeu, le lien vers le classement public et l’XP ne couvrent pas encore les trois demandes de classement intégré. |

### Effet sur le catalogue

Les 330 clés et leurs numéros sont conservés. Deux statistiques sortent du groupe précédemment estimé à 104. La nº 106 `last_survivor_wins` demande la preuve des KO et l’absence de sorties. La nº 118 `lobby_departures` demande la phase exacte. La nº 119 `lobby_start_rate` est également corrigée dans le catalogue. L’inventaire exigeait déjà la fermeture de chaque lobby, y compris sans lancement.

## Collecte à mettre en place

**Sept des dix-sept messages du [contrat commun](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto) ont un producteur compatible identifié**. Il s’agit des entrées et sorties de session, suppressions de compte, débuts et fins de donjon, crédits d’XP et montées de niveau. Les dix autres restent à activer ou à adapter. Un appel entre deux services ne constitue pas un événement reçu par Leaderboard.

| Responsabilité | Fiches | Messages communs câblés / prévus | Statistiques liées directement | Dont P0 | Données à traiter en premier |
|---|---:|---:|---:|---:|---|
| Player | 15 | 3 / 4 | 77 | 14 | Phase et run des sorties, classe et niveau au lancement, clôture du lobby. |
| Dungeon | 14 | 2 / 3 | 167 | 38 | Date et composition au départ, état final de chaque héros, résolution du combat et découverte individuelle. |
| Combat | 12 | 0 / 5 | 97 | 5 | Combattants et monstres éligibles, actions, tours et effets avec leur ordre. |
| Reward | 17 | 0 / 3 | 46 | 0 | Quantités attribuées, débits et recharges, historique d’équipement et contexte du gain. |
| Progression | 3 | 2 / 2 | 36 | 12 | Décisions de crédit, contexte du combat et version de la formule. |
| Leaderboard | 8 | — | 57 | 10 | Faits normalisés, contrôles de couverture, périodes, relevés et registre des succès. |

Une statistique peut mobiliser plusieurs squads. Progression est dans le service Leaderboard. Les 69 fiches couvrent contrats, échanges, lectures, tables et propositions. Les 794 lignes du dictionnaire incluent 433 champs à ajouter ou matérialiser. Certains sont déjà connus du producteur et des champs communs sont repris dans plusieurs messages. Les 902 liens comprennent les dépendances directes et les sources de contrôle.

1. **Conserver les détails déjà reçus.** Enregistrer les transitions de session et la date de départ, le joueur, le héros et l’effectif initial par partie. Reprendre le brut disponible une fois pour ces champs. Garder le lien au message, une clé métier unique, la version de schéma, la date métier UTC et la date de réception. Reprendre la lecture au dernier lot validé avec les faits dans la même transaction.
2. **Fiabiliser les résultats et le score.** Conserver les intervalles de présence, les KO et les résolutions de combat, défaites incluses. D04 circule vers Reward. Fournir une copie indépendante à Leaderboard et relier C05 aux monstres et héros éligibles. La formule par défaut est XP + 50 × victoires + 5 × boss + 2 × mini-boss. Les deux termes de boss restent sans producteur C05 identifié. La projection réelle sert le cumul historique.
3. **Préparer les succès.** Garder actions, cibles et effets ordonnés, inventaire et visites à leur niveau de détail utile. Réconcilier les bilans attendus D14, C10 et R13 avec L08. Si la couverture est incomplète, conserver un état inconnu. Séparer les succès acquis des agrégats recalculables avec une attribution unique par héros et succès, datée et liée à la version de règle.
4. **Réduire les relectures du datalake.** Agréger à partir des faits normalisés. Lors d’une correction, recalculer la partie, la période et les séries concernées. L’implémentation actuelle peut reconstruire la projection depuis MongoDB lors d’un changement de version. Les tables de faits indépendantes proposées restent à développer. Conserver le brut pour reprise, audit et nouveaux décodages.

### Cas de recette proposés

| Scénario | Résultat attendu |
|---|---|
| Deux héros entrent, B quitte, A gagne | Victoire en groupe pour A. Aucun succès « Dernier debout ». Avec la règle actuelle, B a une partie terminée et une défaite. |
| B est KO au premier combat, observe le second, A finit seul | B a joué un combat. Si le KO final est confirmé et les présences complètes, A peut recevoir le succès. |
| Un joueur arrive avec A, sélectionne B et démarre | Une seule entrée pour A et un départ pour B. Le temps d’attente commence à l’entrée du joueur. |
| Une pile passe de 5 à 8, puis le même message est relivré | Trois unités gagnées. Un crédit refusé sur une pile de 32 ajoute zéro. |
| Une fiole est rechargée puis une charge est utilisée et la commande rejouée | Zéro butin et une seule consommation. Sans bilan de couverture, suspendre toute attribution « sans consommable ». |

## Azure Boards et vérifications

Relecture de 1 253 titres et états du [projet Azure Boards](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project), avec consultation détaillée de 49 éléments. Aucun wiki retourné pour le projet. Un ticket fermé ne garantit pas la disponibilité des données en production.

| Besoin | État Azure | Tickets |
|---|---|---|
| Collecte, consolidation, reconstruction, profil | Closed | [#354](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/354) · [#358](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/358) · [#359](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/359) · [#361](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/361) |
| Classement, tris, profil public et historique | Closed | [#368](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/368) · [#369](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/369) · [#1314](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1314) · [#1319](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1319) |
| Règles, attribution et conservation des succès | New | [#363](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/363) · [#364](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/364) · [#365](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/365) · [#366](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/366) |
| Classement intégré au jeu | New | [#375](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/375) · [#376](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/376) · [#377](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/377) |
| Clan à la date du fait | New | [#650](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/650) |

Le contrôle de code couvre également les définitions RabbitMQ et les versions souhaitées dans GitOps. [Leaderboard](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/f1f112944b986ee7e17c7928f05a797749ea601e/apps/leaderboard/overlays/k3s/kustomization.yaml) cible v2.7.0. [Combat](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/f1f112944b986ee7e17c7928f05a797749ea601e/apps/combat/overlays/k3s/kustomization.yaml) cible v1.10.0 alors que [son journal sur dev](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/CHANGELOG.md) inclut v1.10.1. La version réellement déployée et les volumes reçus dans MongoDB, RabbitMQ ou PostgreSQL restent à vérifier en environnement.

La compilation du service Leaderboard a réussi. 237 tests .NET ont réussi et un test de capacité optionnel a été ignoré. Les 71 tests unitaires ciblés de la fonctionnalité Leaderboard du site ont réussi. Les tests d’intégration et de performance sont hors du contrôle effectué. Les cas de recette ci-dessus sont des scénarios à couvrir.

## Révisions contrôlées

Après récupération depuis GitHub, chaque branche cible locale a été comparée à sa référence distante. Les branches de travail antérieures ont été conservées. Aucun envoi vers les dépôts distants. Les gabarits figurent dans le contrôle de synchronisation.

| Dépôt | Branche | Commit vérifié sur GitHub |
|---|---|---|
| combat-backend | `dev` | [`4680b905eefb2d9556fe7240310d4cc8ccc45003`](https://github.com/ProjectLanternDI3P1P2/combat-backend/commit/4680b905eefb2d9556fe7240310d4cc8ccc45003) |
| dotnet-backend-template | `dev` | [`d64ddf75e1bcdab337bcf2ed21a1e529b983b270`](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/d64ddf75e1bcdab337bcf2ed21a1e529b983b270) |
| dungeon-backend | `dev` | [`d31cb53ea89932000a65c5e9839efaf79e1e5fda`](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/commit/d31cb53ea89932000a65c5e9839efaf79e1e5fda) |
| frontend-game | `dev` | [`ef6c4226e16c531a86e5d439ab9d92dc7795923f`](https://github.com/ProjectLanternDI3P1P2/frontend-game/commit/ef6c4226e16c531a86e5d439ab9d92dc7795923f) |
| frontend-public | `dev` | [`695cc0663b046a86ce5767573823b46ae0d302fb`](https://github.com/ProjectLanternDI3P1P2/frontend-public/commit/695cc0663b046a86ce5767573823b46ae0d302fb) |
| frontend-template | `dev` | [`381f52ed9aaffb9b4f03a156dbaf9d34a7937767`](https://github.com/ProjectLanternDI3P1P2/frontend-template/commit/381f52ed9aaffb9b4f03a156dbaf9d34a7937767) |
| leaderboard-backend | `dev` | [`01b18287fb4a2b0d5badf668723a2d41159f231f`](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/01b18287fb4a2b0d5badf668723a2d41159f231f) |
| platform-gitops | `main` | [`d22c99231c7e4e842d213790fe517e261bc52d61`](https://github.com/ProjectLanternDI3P1P2/platform-gitops/commit/d22c99231c7e4e842d213790fe517e261bc52d61) |
| player-backend | `dev` | [`2fce6b085a1a0f6a2491d9a99c0ad1b067dfd936`](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/2fce6b085a1a0f6a2491d9a99c0ad1b067dfd936) |
| reward-backend | `dev` | [`017d6ef5480fe520c09f2c6efccdcf18b2292fee`](https://github.com/ProjectLanternDI3P1P2/reward-backend/commit/017d6ef5480fe520c09f2c6efccdcf18b2292fee) |
