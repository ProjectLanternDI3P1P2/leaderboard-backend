# Passation — classement réel, XP par combat et progression des donjons

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `leaderboard-progression-handoff.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../passation/README.md) pour reprendre le service.

## Suivi du 15 décembre 2026 après implémentation

Les sept PR ci-dessous sont ouvertes. Aucune fusion, publication NuGet ou mise en production n’a été effectuée. La passation initiale est conservée plus bas pour le contexte. Son crédit provisoire de 100 XP par donjon a été retiré.

| PR | HEAD testé | Contenu | Contrôles GitHub au dernier relevé |
|---|---|---|---|
| [Dungeon #108](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/108) | `7d2bc9f` | Niveau du run figé, quatre étages, résultat par combat et survivants du dernier boss | Verts |
| [Combat #74](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/74) | `a59b236` | Heure réelle de fin de combat, conservée sur les rejeux | Attend `Dungeon.Contracts` 9.0.0 |
| [Reward #85](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/85) | `25a2007` | Tirage unique par combat gagné, version du barème et publication confirmée | Attend `Dungeon.Contracts` 9.0.0 |
| [Player #96](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/96) | `3b294ba` | Profils, départs, contrôle de l’écart, historique et progression par héros, réplication du niveau | Attend `Dungeon.Contracts` 9.0.0 |
| [Leaderboard #51](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/51) | `a92cb8e` | Crédits de combat, niveaux, classement et barre d’XP | Erreur 403 à la lecture de `Reward.Contracts`, version 7.0.0 attendue |
| [GitOps #152](https://github.com/ProjectLanternDI3P1P2/platform-gitops/pull/152) | `0d42f8b` | Files, liaisons, permissions et activation des traitements | Verts |
| [Frontend Game #124](https://github.com/ProjectLanternDI3P1P2/frontend-game/pull/124) | `8bd48ba` | Pile Compose et contrats locaux | Verts |

### Décisions et fonctionnement

- **XP de combat.** Un héros tombé durant la victoire est éligible. Un départ enregistré dans Player avant la fin effective du combat l’exclut de ce combat et des suivants. Les gains antérieurs restent acquis. Une déconnexion SignalR ne constitue pas un départ. Le périmètre couvre les départs enregistrés, sans ajouter de commande de départ au jeu.
- **Victoire de donjon.** Seuls les héros vivants et encore présents à la mort du boss de l’étage 4 gagnent un niveau personnel. Dungeon signale les survivants. Player vérifie les départs à cet instant et conserve l’historique de tous les membres du groupe initial.
- **Historique.** Aucun crédit rétroactif. Les lignes éventuelles du prototype sont conservées et exclues des nouveaux calculs. La migration `CreditXpByCombat` complète celle de la première version de #51.
- **Livraison.** Dungeon envoie `dungeon.combat-resolved.v1` à Reward. Reward envoie `rewards.combat-xp.v1` à Progression. Ces deux trajets ont leurs propres exchanges. Le registre SQL et les événements de sortie sont écrits ensemble. Le classement est mis à jour à la consolidation suivante, indépendamment de la clôture du donjon.

### Vérifications

Les cinq suites .NET ont validé **2 683 tests** avec des contrats construits localement. Le contrôle de performance de Leaderboard a porté sur 100 000 événements. Les cinq images de développement ont été construites avec `docker compose -f compose.backend.dev.yaml build player reward leaderboard combat dungeon` depuis `frontend-game`. La configuration GitOps a été appliquée deux fois sur un broker jetable, puis les liaisons ont été testées avec les comptes de service distincts.

Trois parties sur les cinq services réels ont donné 44 combats, 43 victoires, 43 tirages conformes aux bornes et 88 crédits individuels distincts. Les six cumuls du classement concordaient avec le registre. Les héros de test, leurs attributs, le groupe multijoueur et le départ ont été préparés en SQL. Les actions de jeu ont été envoyées par SignalR.

- En solo, le premier combat a affiché 1 498 XP, niveau 2 et 498 / 2 200 avant la fin du donjon. Le profil, la classe et le snapshot du combat suivant concordaient. Après 20 victoires, le héros totalisait 42 447 XP et passait de 22 à 23 en donjon. Le rejeu des messages Dungeon, Reward et de clôture n’a rien ajouté.
- En groupe, les deux survivants sont passés de 3 à 4 et de 5 à 6 sur un run de niveau 5. Le héros tombé au dernier boss a obtenu les mêmes 7 683 XP et gardé son niveau de donjon 5. Le héros parti durant le deuxième combat a conservé 170 XP et son niveau de donjon 4.
- Une défaite après une victoire a laissé 81 XP et le niveau de donjon 1.

### Dépendances à lever avant intégration

1. Publier `Dungeon.Contracts` 9.0.0 via le processus de release du dépôt Dungeon puis relancer les contrôles de Player, Combat et Reward.
2. Vérifier l’accès GitHub Actions de `leaderboard-backend` en lecture au paquet `Reward.Contracts`. Le workflow a déjà `packages: read`, mais le registre retourne 403. La [release Reward #83](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/83) cible la v6 pour l’inventaire. La v7 est prévue pour l’XP. Relancer les contrôles de Leaderboard quand elle est disponible.
3. Provisionner la topologie RabbitMQ avant les producteurs, appliquer les migrations de chaque service et coordonner la mise en service. Les nouveaux appels Player et Combat dépendent de Dungeon pour le niveau et l’heure de fin. Les routes internes Player doivent être disponibles pour le consommateur Leaderboard.

---

## Reprise initiale avant implémentation

Les trois PR ouvertes implémentent une première version du classement réel. **Le crédit de 100 XP par victoire de donjon dans Leaderboard #51 est provisoire. Il faut remplacer ce déclencheur et son barème avant de merger cette PR.** Les règles validées ensuite attribuent l’XP à chaque combat gagné pendant le run. **L’XP acquise reste au héros s’il meurt, quitte le donjon ou si le groupe échoue ensuite.** Les items sont hors périmètre.

La passation du 15 décembre 2026 contient les règles validées, les changements déjà poussés et une proposition d’intégration pour reprendre l’implémentation. Les trois PR sont ouvertes, attendent une revue et ont tous leurs checks GitHub au vert, Sonar compris. Le nouveau flux précis décrit ci-dessous reste à implémenter.

## Règles validées

### Progression de donjon

- Une partie commence à l’**étage 1**. La difficulté monte jusqu’à l’étage **4**. Le donjon est gagné quand le **boss du quatrième étage est vaincu**.
- Le **niveau personnel de donjon** commence à 1. Chaque victoire éligible lui ajoute exactement **1**, indépendamment du niveau du run joué.
- Le matchmaking autorise un écart de niveau personnel de donjon de **2**. Le **niveau du donjon joué** est le maximum du groupe et reste fixé pour ce run.
- Exemple validé. Deux héros de niveaux personnels **3** et **5** jouent un donjon de niveau **5**. Après leur victoire, on enregistre pour chacun une victoire sur un run de niveau **5**. Ils passent respectivement aux niveaux personnels **4** et **6**.
- L’historique doit distinguer le niveau du run joué, son issue et le niveau personnel du héros. Le matchmaking se base sur le niveau personnel de donjon du héros, tandis que le barème de combat utilise le niveau du run joué et l’étage de ce combat.

### Gain d’XP par combat

- L’XP est créditée **à chaque victoire de combat**, pendant la partie. Le combat du quatrième boss suit la même règle et sa victoire clôture aussi le donjon.
- Reward calcule un montant unique et le conserve par `combat_id`. **Tous les héros participants au combat gagnant reçoivent le même montant**. Progression enregistre les crédits individuels et publie les événements d’XP. Un rejeu réutilise le montant déjà établi.
- L’XP acquise est définitive même en cas de mort, de départ ou de défaite plus tard dans le run. Une victoire de combat peut créditer un héros tombé pendant ce combat. La présence à la fin du donjon et les critères de distribution des items ne doivent pas conditionner son XP.
- En cas de combat perdu, aucun nouveau crédit. Les gains des combats précédents restent acquis.

Barème validé, avec `D` le niveau du donjon joué et `F` l’étage réel de l’affrontement, numéroté de 1 à 4.

```text
XP moyenne = 100 × 1,35^(F − 1) × (1 + 0,20 × (D − 1) + 0,02 × (D − 1)²)
Gain = un entier tiré entre arrondi(0,8 × XP moyenne) et arrondi(1,2 × XP moyenne), bornes incluses
```

Le tirage peut être uniforme. Figer le mode d’arrondi et tester les bornes, puis conserver le résultat avec la version du barème qui l’a produit.

| Niveau du donjon joué | Étage 1 | Étage 2 | Étage 3 | Étage 4 |
|---|---:|---:|---:|---:|
| 1 | 80–120 | 108–162 | 146–219 | 197–295 |
| 5 | 170–254 | 229–343 | 309–464 | 417–626 |

### Niveau du héros

Le héros commence au **niveau 1**. Pour passer de `N` à `N + 1`, il doit gagner **`1 000 + 1 100 × (N − 1) + 100 × (N − 1)²` XP supplémentaires**. L’excédent se reporte sur le niveau suivant. Un crédit assez important peut franchir plusieurs niveaux.

| Niveau atteint | XP supplémentaire | XP totale cumulée |
|---|---:|---:|
| 2 | 1 000 | 1 000 |
| 3 | 2 200 | 3 200 |
| 4 | 3 600 | 6 800 |
| 5 | 5 200 | 12 000 |
| 6 | 7 000 | 19 000 |

La valeur de 25 000 XP par niveau déjà visible dans Leaderboard servait aux données de démo et au calcul d’affichage de la barre d’XP. L’affichage réel doit utiliser les seuils calculés par Progression.

## Travail déjà poussé

Racine des trois worktrees existants, déjà attachés au chat. `/home/dev/.codex/worktrees/leaderboard-real-ranking/`

| PR | Branche et HEAD vérifié | Contenu |
|---|---|---|
| [Player #96](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/96) | `feat/leaderboard-hero-identity`, `d813618` | `POST /internal/hero-ranking-profiles` lit les noms et codes de classe de 100 héros actifs au plus, en un accès SQL. Dans k3s, Leaderboard appelle le service Player en interne. Le test couvre aussi les héros inconnus et supprimés. Ce lot est réutilisable tel quel. |
| [Leaderboard #51](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/51) | `feat/real-hero-ranking`, `acfa308` | Enrichissement de la génération du classement via Player, nom et classe dans `warehouse_hero_rankings`. Registre SQL `hero_xp_awards`, migration EF, publieur RabbitMQ avec confirmations et identité stable, projection du total depuis `progression.xp-awarded.v1`. Le crédit actuel est **100 XP après un `dungeon.dungeon-run-ended.v1` gagné**, dédupliqué par héros et run. C’est la partie à remplacer. |
| [GitOps #152](https://github.com/ProjectLanternDI3P1P2/platform-gitops/pull/152) | `feat/progression-xp-publishing`, `0528a25` | Donne au compte Leaderboard le droit d’écrire sur `progression.events` et active `RabbitMq__PublishXpAwards`. La liaison de l’exchange vers `leaderboard.raw-events` existe déjà. Reprendre ce lot et compléter la topologie si Reward ou un autre producteur publie un nouveau fait. |

Worktrees propres lors de la vérification. Les branches distantes ont avancé depuis la création des worktrees. Au dernier relevé, `player-backend/dev` était à `e68abde3f2`, `leaderboard-backend/dev` à `b3b13cf006`, et `platform-gitops/main` à `ddd9118677`. Les branches `dev` de Dungeon, Combat, Reward et Frontend Public étaient respectivement à `6fc8f7221e`, `21747efe54`, `84a1af6a38` et `37ae5fb736`. Rafraîchir les refs avant de reprendre. Les trois PR ci-dessus n’ont pas été mergées et ce lot n’a pas été déployé en production.

### Tests déjà exécutés

- **Player** — 220 tests passés avec PostgreSQL et RabbitMQ locaux isolés.
- **Leaderboard** — 204 tests passés sur PostgreSQL, MongoDB et RabbitMQ locaux isolés. Deux scénarios optionnels ont été sautés dans cet environnement, le test long de performance et le test de rôle Mongo avec authentification. EF a confirmé la cohérence du modèle et de la migration.
- Le test `DungeonVictories_PublishPersistedXpAndRankOnlyHeroesWithAPlayerProfile` a validé l’ancien trajet sur une vraie infrastructure de test. Il envoie des faits Dungeon de test, collecte et publie l’XP via RabbitMQ, simule la réponse du service de profils Player et contrôle le classement à **200 XP** après deux victoires. Il couvre la défaite, la rediffusion du même message et un message différent pour le même run. Remplacer ce scénario métier par des victoires **de combat**. Le test HTTP de Player vérifie les profils séparément sur PostgreSQL.
- **GitOps** — rendu Kustomize des overlays RabbitMQ et Leaderboard, validation des jobs de migration et checks GitHub verts.

## Points d’entrée et pièges dans l’existant

Les liens ci-dessous donnent le point de départ. Revalider les producteurs et consommateurs sur les branches rafraîchies avant de choisir une extension de contrat.

| Service | Point d’entrée et conséquence |
|---|---|
| **Player** | `StartSessionCommandHandler` établit le roster de départ et appelle Dungeon. `DungeonRunEndedConsumer` et `CloseEndedRunCommandHandler` ferment déjà la session au résultat terminal. Le modèle a `Player.NewGamePlusLevel` **au niveau du compte**, ainsi que des champs de matchmaking et `GameSession.ProgressionRecorded`. La règle validée est **par héros**. Vérifier les usages historiques de ces champs avant toute migration ou réutilisation. [Démarrage](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/dev/Player.Application/Features/GameSessionUseCase/StartSession/StartSessionCommandHandler.cs) · [Clôture](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/dev/Player.Application/Features/GameSessionUseCase/CloseEndedRun/CloseEndedRunCommandHandler.cs) · [NewGamePlus du compte](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/dev/Player.Domain/Entities/Player.cs) |
| **Dungeon** | `DungeonSettings` prévoit déjà quatre étages par défaut. `DungeonRun.ResolveEncounter` passe le run à `Won` lors de la victoire sur le boss du dernier étage. `RunEncounter.Floor` est à base **0** en interne. Utiliser l’étage figé de la rencontre, avec **+1** à la frontière de contrat. La requête gRPC `CreateDungeonRun` observée porte les participants et leurs propriétaires, la session et la graine. Ajouter le niveau de run validé par Player et le persister avec le run. [Contrat Dungeon](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/dev/Dungeon.Contracts/Protos/dungeon_run_v1.proto) · [Rencontre](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/dev/Dungeon.Domain/Entities/RunEncounter.cs) · [Résolution du run](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/dev/Dungeon.Domain/Entities/DungeonRun.cs) |
| **Combat** | `CombatResultReporter` lit un combat terminé, transmet le résultat à Dungeon et rejoue avec le même `combat_id` tant que Dungeon ne l’a pas accepté. Le report contient les héros combattants et leur état final. Le contrat Leaderboard définit `CombatCompleted`, mais sa présence dans le Protobuf ne prouve pas sa publication. Le report inspecté appelle Dungeon en gRPC. Vérifier et compléter le producteur de fin de combat selon le flux retenu. [Report Combat](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/dev/Combat.Application/Services/CombatResultReporter.cs) · [Contrat de collecte](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/dev/Leaderboard.Contracts/Protos/collection_events_v1.proto) |
| **Reward** | `GrantEnemyLoot` s’appuie sur un `enemy_id`, une table de loot et l’éligibilité à l’inventaire. L’XP est attribuée **une fois par combat**, y compris si plusieurs ennemis sont tués. Créer une opération ou un fait XP distinct avec sa propre idempotence. Les erreurs, refus et règles de distribution d’items ne doivent pas servir de condition à l’XP. [Contrat de butin](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/dev/Reward.Contracts/Protos/reward_enemy_loot_v1.proto) · [Traitement Reward](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/dev/Reward.Application/Features/RewardUseCase/GrantEnemyLoot/GrantEnemyLootCommandHandler.cs) |
| **Progression / Leaderboard** | Dans #51, `GameEventHeroRankingDecoder.DecodeDungeonVictories` et `WarehouseRebuildRunner` déclenchent `PostgresWarehouseBatch.AwardDungeonVictoryXpAsync`. Remplacer ces liens métier et la clé SQL `(hero_id, run_id)`, qui empêcherait plusieurs crédits légitimes pendant un run. Conserver l’enrichissement des profils, le classement, le principe du registre et l’outbox. Le contrat accepte déjà `XpAwarded` avec `RewardSourceType.Combat` et `LevelUp`. [Diff de la PR #51](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/51/files) · [Contrat Progression](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/dev/docs/collection/progression.md) |
| **Player et Combat pour le niveau héros** | Player stocke actuellement `hero.level`, initialise le héros au niveau 1 et expose son niveau dans son snapshot Combat. Ce niveau sert notamment à vérifier les compétences actives éligibles. Progression est propriétaire de la décision de niveau dans l’architecture. Le passage de niveau réel et le report dans Player restent à brancher. [Architecture](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/dev/docs/architecture/ARCHITECTURE_DES_COMMUNICATIONS_MICROSERVICES.fr.md) · [Snapshot Player](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/dev/Player.Application/Features/HeroUseCase/GetCombatantSnapshot/GetCombatantSnapshotQueryHandler.cs) |
| **Frontend Public** | Le classement existant rend déjà le nom, la classe, le niveau et l’XP. Le premier classement réel peut conserver ce contrat d’API. Les détails d’XP dans le niveau doivent, eux, utiliser les seuils de la vraie progression. Les tris par période, le taux de victoire et le score composite ont leurs propres travaux. [Ligne du classement](https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/v0.4.0/app/features/leaderboard/components/RankingRow.vue) |

## Proposition de reprise de l’implémentation

1. **Figer les données à l’entrée du run.** Player charge la progression de donjon du héros sélectionné, vérifie `max − min ≤ 2` et envoie le maximum du groupe à Dungeon. Dungeon fige ce niveau dans le run. Le passage du niveau dans un contrat gRPC doit suivre le mécanisme de packages du projet et prévoir le comportement des anciens appels.
2. **Produire un résultat de combat exploitable.** Partir du résultat final accepté par Dungeon. Transmettre au minimum `combat_id`, `run_id`, `game_session_id`, l’issue, le niveau du run, l’étage de la rencontre, l’heure et les identifiants héros/propriétaire des participants. Une possibilité est de faire porter ce contexte par un fait de combat accepté, puis de laisser Reward le traiter. Si le contrat `CombatCompleted` impose une confirmation de récompense en cas de victoire, donner à Reward un signal d’entrée utilisable avant cette confirmation. Garder ce trajet indépendant de la distribution des items.
3. **Persister le tirage dans Reward.** Dédupliquer par `combat_id` et conserver le contexte, le montant et la version du barème. Livrer le résultat persisté à Progression par le canal retenu. Un rejeu retrouve le tirage initial même après changement de configuration.
4. **Créditer l’XP pendant le run dans Progression.** Traiter le résultat Reward indépendamment de la clôture du donjon. Le crédit est unique par `(combat_id, hero_id)`. Écrire le crédit, le cumul et les événements de sortie dans une transaction qui les conserve ensemble. Gérer deux combats du même héros reçus en parallèle de façon à préserver le cumul. Publier `progression.xp-awarded.v1` après persistance, avec un identifiant stable et la source `Combat` liée au `combat_id`. Garder le recalcul du Warehouse reproductible et indépendant d’un nouveau tirage Reward.
5. **Calculer les niveaux réels dans Progression.** Calculer le niveau à partir de l’XP totale persistée et des seuils cumulés. Publier `progression.level-up.v1` uniquement lors d’un changement, avec le niveau avant et après. Côté Player, répliquer le niveau pour le snapshot de jeu avec une mise à jour idempotente et monotone. Définir séparément les effets de gameplay, comme le déblocage de compétences.
6. **Persister les victoires de donjon indépendamment de l’XP.** Réutiliser le signal terminal de Dungeon. Pour une victoire éligible, enregistrer une ligne unique `(run_id, hero_id)` avec le niveau du donjon joué, puis incrémenter d’un niveau la progression individuelle. Étudier l’intégration transactionnelle à la clôture Player existante. Les issues perdues et abandonnées ne progressent pas. Le quatrième boss donne son crédit de combat, sans second crédit au titre de la clôture.
7. **Reprendre les PR et déployer dans l’ordre des dépendances.** Conserver #96 pour les profils et les éléments utiles de #51 et #152. Remplacer les 100 XP et le test associé dans #51 avant son merge. Adapter la migration, après avoir confirmé qu’elle n’a été appliquée à aucun environnement partagé. Ajouter les PR nécessaires dans Reward, Dungeon, Combat et Player selon le découpage retenu. Déployer les contrats compatibles, les migrations et la topologie avant d’activer les producteurs et consommateurs correspondants. Promouvoir la projection Leaderboard avec ses dépendances et vérifier le classement `All time`.

### Cas limites à trancher

- **Départ pendant un combat en cours** — la conservation de l’XP déjà gagnée est certaine. Pour l’éligibilité au combat en cours, une règle simple à valider est de figer les participants au démarrage du combat, puis d’exclure des combats ultérieurs les héros déjà partis.
- **Mort ou départ avant la victoire du donjon** — la conservation de l’XP est validée. La conversation n’a pas fixé qui reçoit la **victoire de donjon** parmi les héros morts ou partis lorsque le reste du groupe gagne. Consigner ce cas avant de décider l’éligibilité de la progression de donjon.
- **Historique antérieur** — un ancien `DungeonRunEnded` peut prouver une victoire de run, mais ne permet pas de reconstruire les tirages par combat. Décider séparément d’une reprise des victoires historiques et d’une éventuelle attribution d’XP à partir de faits de combat complets.

## Scénarios de validation du nouveau flux

- Deux héros de niveaux personnels 3 et 5 produisent un run de niveau 5. Un groupe dont l’écart dépasse 2 est refusé. Le niveau du run reste stable sur ses quatre étages.
- Les quatre étages donnent les bornes attendues aux niveaux de donjon 1 et 5. Une rencontre stockée à l’index 0 est tarifée comme un combat d’étage 1.
- Un combat avec plusieurs ennemis déclenche un seul tirage. Les participants reçoivent le même montant. La rediffusion, deux messages différents pour le même combat et un rejeu du journal ne doublent ni le tirage ni les crédits.
- Plusieurs combats gagnés dans le même run donnent plusieurs crédits. Une défaite n’en donne pas. Un héros mort conserve ses crédits et l’XP déjà gagnée reste acquise après un départ, un abandon du groupe ou une défaite finale.
- La victoire contre le boss de l’étage 4 produit le crédit du combat et la victoire de donjon. Pour les deux héros de l’exemple, le niveau joué enregistré est 5 et leurs niveaux personnels passent à 4 et 6. Aucun bonus d’XP de fin de run ne vient s’ajouter.
- Des cumuls de 999, 1 000, 3 200 et 6 800 XP donnent respectivement les niveaux 1, 2, 3 et 4. Tester aussi le franchissement de plusieurs niveaux en un crédit, l’excédent d’XP et les événements rejoués dans Player.
- Un vrai combat gagné sur l’environnement intégré fait monter l’XP du héros dans le classement avant la fin du donjon. Vérifier le nom et le filtre par classe, puis le niveau du profil et le snapshot de Combat après passage de niveau.
