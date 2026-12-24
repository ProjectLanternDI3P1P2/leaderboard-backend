# Consulter les statistiques et les succès

Le site et le jeu partagent les mêmes lectures privées. Le [catalogue embarqué](../Leaderboard.Infrastructure/Statistics/Catalogue.json) reprend les numéros et clés du plan de collecte. Les 312 mesures comprennent 292 statistiques de héros, 14 de compte et 6 de portefeuille. Les numéros 226, 250, 251, 294 à 300 et 315 à 322 restent réservés aux 18 mesures hors périmètre.

## Accès

Un joueur connecté choisit un de ses héros actifs, même si ce héros n'est pas encore classé. La passerelle authentifie la requête. Leaderboard vérifie l’appartenance du héros auprès de Player et résout le compte pour l’explorateur. Le client ne fournit aucun identifiant de compte ou de portefeuille. Les réponses privées portent `Cache-Control: no-store`.

```http
GET /api/leaderboard/v1/players/me/heroes/{heroId}/statistics/explorer?category=2&locale=fr
GET /api/leaderboard/v1/players/me/heroes/{heroId}/achievements
```

La catégorie par défaut est 1. Les langues acceptées sont `en` par défaut et `fr`. Une catégorie ou une langue invalide produit une réponse 400. L’absence d’identité produit une réponse 401, un accès refusé une réponse 403 et une vérification Player indisponible une réponse 503.

## Catalogue et mesures

La réponse contient `heroId`, `category`, `asOf` et les 312 entrées `items` triées par `number`. Le catalogue complet permet de chercher dans toutes les familles dès la première requête. Le serveur lit uniquement les valeurs de la famille demandée. Chaque ligne donne sa clé `key`, son libellé `label`, son numéro de catégorie `category`, sa famille `family`, sa portée `scope`, son unité `unit`, son état `status` et ses relevés `values`.

| Catégorie | Famille | Portée | Mesures | Lecture |
| ---: | --- | --- | ---: | --- |
| 1 | Classement | `hero` | 26 | [01.sql](../Leaderboard.Infrastructure/Statistics/Queries/01.sql) |
| 2 | Donjons | `hero` | 29 | [02.sql](../Leaderboard.Infrastructure/Statistics/Queries/02.sql) |
| 3 | Progression | `hero` | 24 | [03.sql](../Leaderboard.Infrastructure/Statistics/Queries/03.sql) |
| 4 | Difficulté | `hero` | 10 | [04.sql](../Leaderboard.Infrastructure/Statistics/Queries/04.sql) |
| 5 | Coopération | `hero` | 23 | [05.sql](../Leaderboard.Infrastructure/Statistics/Queries/05.sql) |
| 6 | Lobbies | `hero` | 12 | [06.sql](../Leaderboard.Infrastructure/Statistics/Queries/06.sql) |
| 7 | Combat | `hero` | 22 | [07.sql](../Leaderboard.Infrastructure/Statistics/Queries/07.sql) |
| 8 | Bestiaire | `hero` | 20 | [08.sql](../Leaderboard.Infrastructure/Statistics/Queries/08.sql) |
| 9 | Actions et compétences | `hero` | 20 | [09.sql](../Leaderboard.Infrastructure/Statistics/Queries/09.sql) |
| 10 | Dégâts et survie | `hero` | 26 | [10.sql](../Leaderboard.Infrastructure/Statistics/Queries/10.sql) |
| 11 | Soins et soutien | `hero` | 13 | [11.sql](../Leaderboard.Infrastructure/Statistics/Queries/11.sql) |
| 12 | Exploration | `hero` | 23 | [12.sql](../Leaderboard.Infrastructure/Statistics/Queries/12.sql) |
| 13 | Butin et collection | `hero` | 17 | [13.sql](../Leaderboard.Infrastructure/Statistics/Queries/13.sql) |
| 14 | Équipement et objets | `hero` | 19 | [14.sql](../Leaderboard.Infrastructure/Statistics/Queries/14.sql) |
| 15 | Économie | `wallet` | 6 | [15.sql](../Leaderboard.Infrastructure/Statistics/Queries/15.sql) |
| 16 | Compte | `account` | 14 | [16.sql](../Leaderboard.Infrastructure/Statistics/Queries/16.sql) |
| 17 | Succès | `hero` | 8 | [17.sql](../Leaderboard.Infrastructure/Statistics/Queries/17.sql) |

| État | Affichage |
| --- | --- |
| `notRequested` | Demander la catégorie pour en obtenir les valeurs. |
| `unavailable` | Aucun relevé exploitable. Laisser la valeur inconnue. |
| `partial` | Montrer les valeurs connues en signalant que la couverture est incomplète. |
| `available` | Montrer les valeurs mesurées, y compris un zéro explicite. |

Un relevé contient un `label` de contexte, nul pour une mesure simple, et une `value` sous forme de chaîne. Les compteurs et montants restent exacts au-delà de la précision entière de JavaScript. Les unités sont `number`, `ratio` (0,125 représente 12,5 %), `seconds`, `date` (ISO 8601 UTC), `gold` (unité principale après application de l’échelle du registre) et `text`. Les valeurs par partie, étage, difficulté, origine ou version de collection sont séparées. Les listes par partie couvrent les 100 entrées les plus récentes et indiquent toute troncature. Les totaux portent sur l’historique consolidé disponible. En l’absence de nom dans les événements, les monstres, armes et objets sont numérotés dans le résultat. Ces numéros peuvent changer avec le contenu du catalogue.

`asOf` correspond à la borne de consolidation du warehouse. Les requêtes d’une même réponse utilisent une transaction PostgreSQL en lecture répétable. Les six compteurs du résumé conservent les zéros publiés selon la version de projection. Les mesures 301, 302, 307 et 308 utilisent le profil courant de Player. Si le profil manque ou ne contient plus le héros, ces quatre valeurs restent indisponibles. Un portefeuille incomplet ne fournit aucun solde estimé.

## Succès

La famille 17 regroupe huit indicateurs. La route `/achievements` fournit le détail des 36 règles actives et conserve les distinctions historiques. Avant la première évaluation, les seuils sont consultables, `value`, `grantedAt` et `unlockRate` sont nuls, et `complete` vaut faux. Seul `grantedAt` atteste une attribution. Conserver la version d’origine des distinctions retirées. Une règle de remplacement peut porter un autre seuil.

## Déploiement et recette

Déployer Leaderboard avant les interfaces. Cette lecture utilise les vues des lots précédents. Elle ne modifie ni les schémas Protobuf ni les règles de classement et ne demande aucune migration ou reconstruction supplémentaire. L’historique ne permet pas de retrouver une information jamais émise.

Avec les services de test du dépôt, exécuter `dotnet test --solution Leaderboard.Presentation.slnx --parallel none`. Les tests `StatisticsExplorerTests` vérifient les 17 lectures, la numérotation et le cas sans publication. Les scénarios de publication, de combat, de portefeuille et de collection contrôlent les valeurs à partir d’événements. Après déploiement, vérifier les temps de réponse sur un compte avec un historique important, puis comparer les valeurs entre le site et le jeu sur une même consolidation.
