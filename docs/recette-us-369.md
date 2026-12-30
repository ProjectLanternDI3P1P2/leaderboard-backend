# US 369 · Recette du classement par score

Les six critères d’acceptation ont été vérifiés le 16 décembre 2026 avec les tâches [1165](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1165) et [1166](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1166). Le site utilise [frontend-public #41](https://github.com/ProjectLanternDI3P1P2/frontend-public/pull/41).

## Périmètre et données

L’environnement local associe MongoDB 8 en replica set, PostgreSQL 17, le worker et les API de Leaderboard, Nuxt et Chromium. Le test écrit des enveloppes Protobuf v1 valides via `MongoRawEventStore.AppendAsync`. Il simule les noms et classes fournis par Player ainsi que l’en-tête d’identité de la passerelle. La collecte RabbitMQ et la résolution du compte Keycloak relèvent de recettes distinctes.

1. Appliquer la migration `PublishRankingScores` sur une base vide. Pour la recette, fixer `Warehouse__Rebuild__AutomaticInterval=00:00:04` et la période de réveil à 500 ms.
2. Préparer les trois héros du tableau. Créer un départ et un résultat par partie. Pour Aldric, créer aussi un troisième départ qui recevra son résultat plus tard. Fournir les compteurs d’XP par `XpAwarded`. Pour chaque victoire, envoyer le résultat du combat puis sa confirmation par `CombatCompleted`. Réémettre la confirmation de Brenna avec le même identifiant.
3. Vérifier 30 reçus au départ, 29 messages distincts et un doublon ignoré. Lire `/api/leaderboard/v1/public`, puis `/api/leaderboard/v1/heroes?pageSize=1` avec l’identifiant Player d’Aldric. Comparer les rangs, scores et coefficients avec la page `/leaderboard` rendue par Nuxt.
4. Ajouter la troisième défaite d’Aldric. Pour les deux changements de règles suivants, conserver les mêmes bases. Redémarrer le service avec les [paramètres indiqués dans le README](../README.md#scoring-rules), d’abord le coefficient des victoires seul, puis les trois paramètres. Relever les réponses avant et après chaque publication automatique.

| Héros | XP | Parties au départ | Donjons gagnés | Boss vaincus | Mini-boss vaincus | Score initial |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Aldric | 1 010 | 2 | 0 | 0 | 0 | 1 010 |
| Brenna | 980 | 1 | 1 | 1 | 1 | 1 037 |
| Corvin | 910 | 2 | 2 | 2 | 0 | 1 020 |

## Résultats par critère

| Critère | Résultat observé |
| --- | --- |
| 1. Choisir une statistique triable | Le score classe Brenna, Corvin et Aldric. Le tri par XP donne Aldric, Brenna et Corvin. Le tri par victoires donne Corvin, Brenna et Aldric avec 2, 1 et 0. Les six choix du catalogue sont acceptés par les deux API. |
| 2. Refuser une clé inconnue | `sort=invalid` donne HTTP 400 et `Unknown sort.` sur les deux API. Le site affiche un message explicite. |
| 3. Refuser une statistique non triable | `sort=games_completed` produit le même refus. La statistique existe dans le catalogue et reste absente du sélecteur. |
| 4. Modifier un multiplicateur | À 100 points par victoire, Corvin prend la tête avec 1 120, devant Brenna à 1 087 et Aldric à 1 010. |
| 5. Augmenter une statistique exclue | Avant le changement de coefficients, la troisième défaite d’Aldric porte son total à trois parties. Son score reste à 1 010 et son rang reste troisième. |
| 6. Activer une statistique à la prochaine consolidation | Avec les victoires à 100 points et les parties à 50 points, Corvin obtient 1 220, Aldric 1 160 et Brenna 1 137. Aldric devient deuxième et retrouve ce rang dans `me` même avec une page limitée à un héros. |

Pour chaque changement de règles, la réponse a conservé le classement et la formule précédents jusqu’à la publication. Chacun des deux incréments a appliqué zéro nouvel événement. Le score affiché, l’XP brute et la formule ont été contrôlés dans Chromium. La clé de déduplication et la distinction entre la fin et la confirmation du combat empêchent de compter plusieurs fois le même résultat.

## Contrôles complémentaires

Pour Corvin, le détail du héros renvoie les deux boss vaincus utilisés pour son score. Les demandes de classement hebdomadaire et saisonnier gardent les listes vides en l’absence de données pour ces périodes. Un calcul repris avec les anciens compteurs conserve la formule fondée sur l’XP jusqu’à la publication de la première génération complète en version 5.

## Régressions automatisées

- [RankingCatalogueTests](../Leaderboard.Test/HeroRanking/RankingCatalogueTests.cs) vérifie les valeurs par défaut, le chargement de la configuration et le rejet des règles non prises en charge.
- [ScorePublicationTests](../Leaderboard.Test/Integration/HeroRanking/ScorePublicationTests.cs) vérifie le changement de rang, la stabilité des valeurs avant publication, le tri explicite et le rang hors page avec des bases réelles.
- [BossContributionTests](../Leaderboard.Test/Integration/HeroRanking/BossContributionTests.cs) couvre deux héros d’un joueur, les monstres survivants, la déduplication, les incréments et le passage à la version 5.
