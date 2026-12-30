# Lot B · Classement et succès

Cette fiche présente les mécanismes du lot B. Les 23 règles de départ sont
historiques ; le [catalogue actif](statistics-explorer.md) comprend désormais
100 règles. Les contrôles de preuve ci-dessous sont complétés par la
[fiabilisation du lot E](statistics-reliability.md).

## Déploiement et reprise

1. Provisionner les trois files de preuve, leurs files de rejet et les permissions définies dans GitOps. Vérifier les échanges existants. La file brute conserve sa liaison à chaque échange de collecte.
2. Appliquer la migration EF `RankingAndAchievements` dans le schéma habituel du service et installer le lecteur Leaderboard. Activer `RabbitMq__ConsumeCombatAcceptances=true` et `RabbitMq__AcceptanceQueueName=leaderboard.dungeon-acceptance` avec RabbitMQ et le client Player configurés.
3. Migrer et déployer Reward et Combat avec leurs abonnements. Activer les confirmations de Reward. Installer ensuite Dungeon avant Player pour que la date de départ et le groupe initial traversent les RPC. La commande de reprise de Player reste une opération explicite à exécuter une fois les lecteurs prêts.
4. Contrôler une génération sur un environnement isolé avant publication des clients. Vérifier les files de rejet, les refus et les doublons. Après une clôture complètement reçue, mesurer le temps jusqu’à la première publication qui l’inclut. La cible est inférieure à cinq minutes. Un test local ne garantit pas cette latence sur le cluster.

La projection v9 repart des faits SQL de la v8. La première publication réconcilie les compteurs sans exiger une relecture complète de MongoDB. Les générations antérieures à la v8 ont encore besoin de la reprise du [lot A](statistics-foundation.md). Pour chaque nouvelle action, `warehouse_action_facts.evidence` conserve le contenu métier Protobuf sous forme JSON, y compris les résultats des autres participants. La copie binaire originale reste dans MongoDB. Les champs absents, les événements invalides et les faits jamais observés ne peuvent pas être reconstruits à partir de cette projection.

Préférer un retour applicatif en gardant les tables. Sauvegarder les décisions de présence, périodes, règles, évaluations et attributions avant toute descente de schéma. La migration descendante les supprime.

## Attribution des points

- D04 est lu sur `dungeon.progression` indépendamment des crédits XP. Une ligne de `combat_acceptances` correspond à un héros admis. La défaite compte même sans XP. Le premier contrôle Player réussi est conservé sous le même verrou que la décision XP. Le départ doit précéder strictement la fin pour exclure le héros. Une indisponibilité laisse la livraison en attente.
- Seul C05 apporte les monstres. Combat attend la preuve R18 pour une victoire et conserve le résultat en interne entre les deux confirmations. Leaderboard exige une correspondance avec D04, le même héros, le même propriétaire, le même combat, la même rencontre, la même heure et le même résultat. Un KO, un départ anticipé ou une preuve incomplète excluent les points. Un observateur ne figure pas parmi les combattants.
- La règle initiale accorde un point par XP, 50 par victoire de donjon, 5 par boss et 2 par mini-boss. Les coefficients publiés restent consultables dans `warehouse_score_rules`. Une rencontre sans rang explicite de mini-boss ne donne aucun crédit de mini-boss.
- La couverture des boss exige des combats observés et confirmés. Une fenêtre sans
  preuve ne certifie pas un zéro. Les bilans du lot C et la fiabilisation E
  rapprochent aussi les combats attendus de D14 avec D04 et C05 : une absence des
  deux preuves peut ainsi rendre la couverture incomplète. Les archives sans bilan
  attendu ne prouvent pas qu'aucun combat n'a manqué.

## Tables de contrôle

Les noms de la colonne de gauche portent le préfixe `warehouse_ranking_`. Les tables internes contiennent des identifiants privés. Les réponses publiques résolvent les identités depuis la génération active.

| Vues ou tables | Utilisation |
| --- | --- |
| `hero_progression`, `run_context`, `difficulty_statistics`, `difficulty_breakdown`, `lobby_departures` | Date de création confirmée, niveau personnel, difficulté, origine, classes, état final, départs avant lancement. |
| `fighters`, `combat_statistics`, `combat_floors` | Combats et victoires personnels, KO, séries, durée, tours et victoires à un PV. |
| `monsters`, `kills`, `bestiary`, `monster_statistics`, `fastest_boss` | Instances et types vaincus, groupes, rangs et durée à difficulté et taille de groupe comparables. |
| `contributions`, `run_scores`, `current_periods` | Gain au crédit, victoire à la clôture du run et boss à la fin acceptée. La ventilation du cumul est dans `warehouse_score_components`. |
| `periods`, `entries`, `snapshots`, `trends`, `honours` | Bornes UTC, révisions, population, rang global et par classe selon le tri, variations et podiums. |
| `rules`, `evaluations`, `grants`, `achievement_rates`, `achievements`, `achievement_statistics` | Règles versionnées, changements mesurés, journal des premières attributions, cohortes et rareté. |

La semaine commence le lundi à 00 h UTC. Une saison correspond à un trimestre civil UTC. La borne finale est exclue. La première publication après cette borne clôt la période. Une arrivée tardive crée une révision avec les coefficients déjà publiés. Le classement par période accepte les quatre composantes du barème initial. Une configuration de cumul ajoutant d’autres composantes ne produit pas de nouveau classement périodique avec ces poids. Un podium officiel exige une saison close et couverte avec au moins trois héros. Le classement garde la dernière observation quotidienne et permet de comparer deux publications du même périmètre.

## Lecture et succès

Le champ `createdAt` du détail d’un héros est nul tant que Player n’a pas transmis de date de création vérifiée. Le premier crédit d’XP ne sert jamais de date de création.

`GET /api/leaderboard/v1/public` et `GET /api/leaderboard/v1/heroes` acceptent `period=all-time|week|season`. La réponse indique les bornes et la couverture dans `periodInfo`. Une période sans ligne reste vide. La recherche et la pagination interviennent après les rangs.

`GET /api/leaderboard/v1/players/me/heroes/{heroId}/achievements` vérifie le propriétaire auprès de Player. La réponse contient `asOf` et `items`. Chaque élément expose la règle, le seuil, la valeur mesurée, la couverture, la première date d’attribution et la part de détenteurs de la cohorte entre 0 et 1. Les preuves individuelles restent privées.

Les 23 règles initiales sont des seuils cumulatifs par héros, rétroactifs sur les données prouvées. Le journal d’attribution est indépendant de la génération. Pour changer un seuil, retirer la règle en renseignant `retired_at` et insérer une version supérieure avec le même identifiant dans une transaction. Une règle déjà acquise conserve sa première définition. Une mesure inconnue reste indisponible. Les éligibles sans succès restent dans le dénominateur. Une cohorte vide ne produit aucun taux.

## Recette

Les tests `PublicationTests` vérifient les sources des 54 priorités, la frontière du lundi, les corrections, le rang hors page et la conservation des attributions. Les deux compteurs de compte proviennent du profil Player. `BossContributionTests` vérifie le barème sur une génération isolée, y compris un départ à égalité, un KO, une récompense manquante et un rejeu. `CollectionIntegrationTests` exerce RabbitMQ, MongoDB et PostgreSQL. Effectuer une [recette de capacité](../scripts/collection/README.md) séparée pour qualifier la charge cible.
