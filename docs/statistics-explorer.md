# API HTTP et gRPC

Le site affiche l'explorateur de statistiques et les journaux de succès. Le jeu
renvoie vers ces écrans du site et conserve la lecture d'XP en direct via
`GET /api/leaderboard/v1/heroes/progress` ; ses anciens panneaux intégrés ont été retirés.
Le [catalogue embarqué](../Leaderboard.Infrastructure/Statistics/Catalogue.json)
reprend les clés du plan de collecte. Les 312 mesures comprennent 292 statistiques
de héros, 14 de compte et 6 de portefeuille. Les numéros historiques 226, 250, 251,
294 à 300 et 315 à 322 restent réservés aux
[18 mesures hors périmètre](avancement.md).

## Classement et profils

Toutes les routes HTTP ci-dessous sont préfixées par `/api/leaderboard/v1`.
La passerelle fournit l'identité authentifiée pour les routes privées.

| Route GET | Accès et contenu |
| --- | --- |
| `/public` | Classement anonyme, podium, top et leaders de classe ; pas d'identifiant privé de compte. |
| `/heroes` | Classement connecté, avec héros personnels même hors page. |
| `/public/players/{reference}` | Profil public par handle ou UUID, héros actifs et historique. La référence `me` est refusée. |
| `/players/{playerId}/profile` | Compatibilité authentifiée, accepte `me`. |
| `/heroes/progress?heroId=…` | XP live de 1 à 10 identifiants distincts, sans attendre la publication. |
| `/players/me/heroes/{heroId}/statistics/explorer` | Catalogue complet et valeurs d'une famille pour le héros possédé. |
| `/players/me/heroes/{heroId}/achievements` | Objectifs et premières attributions du héros. |
| `/players/me/achievements` | Objectifs de compte, accessibles sans héros actif. |
| `/players/me/wallet-statistics` | Agrégats des portefeuilles vérifiés du compte résolu. |
| `/players/{playerId}/statistics`, `/leaderboard` | Lectures de compatibilité des agrégats d'actions de la génération publiée. |

Le classement accepte `class=warrior|mage|shaman`, `period=all-time|week|season`,
`search`, `page` et `pageSize` (50 par défaut, au plus 100). Tris : `score`,
`total-xp`, `level`, `win-rate`, `last-activity`, `dungeons_completed`.
Un filtre ou tri invalide produit 400. La recherche intervient après le calcul des
rangs et avant pagination ; elle conserve les rangs. Les réponses précisent
`catalogue`, les coefficients et `periodInfo` avec bornes et couverture.

Les profils acceptent `heroId`, `outcome=victory|defeat|abandoned`,
`party=solo|group` et `page` ; l'historique comporte 20 runs par page. Un héros hors
du roster actif donne 404 ; Player indisponible donne 503. `profileRef` et les
handles publics servent aux liens. Les champs de carrière restent distincts des
statistiques de la période sélectionnée. `includeVisuals=true` ajoute les apparences
optionnelles aux lectures qui le proposent.

La lecture XP exige `X-User-Id`. Un identifiant mal formé ou un nombre hors bornes
donne 400, l'absence d'identité 401. La réponse contient `level`, `xpIntoLevel`,
`xpForNextLevel`, `lastCombatId`, `lastCombatXp`. Sans crédit connu : niveau 1,
0/1000 XP et les deux derniers champs nuls. Aucun cache HTTP.

Les contrôleurs sont la référence des paramètres et codes :
[HeroRankingController](../Leaderboard.Presentation/Controllers/HeroRankingController.cs),
[StatisticsController](../Leaderboard.Presentation/Controllers/StatisticsController.cs).

## Accès à l'explorateur

Le journal du compte reste accessible sans héros actif. Pour les lectures par héros, le joueur connecté choisit un de ses héros, même si celui-ci n’est pas encore classé. La passerelle authentifie la requête. Leaderboard vérifie l’appartenance du héros auprès de Player et résout le compte pour l’explorateur. Le client ne fournit aucun identifiant de compte ou de portefeuille. Les réponses privées portent `Cache-Control: no-store`.

```http
GET /api/leaderboard/v1/players/me/heroes/{heroId}/statistics/explorer?category=2
GET /api/leaderboard/v1/players/me/heroes/{heroId}/achievements
GET /api/leaderboard/v1/players/me/achievements
```

La catégorie par défaut est 1. Les langues acceptées sont `en` par défaut et `fr`. Une catégorie ou une langue invalide produit une réponse 400. L’absence d’identité produit une réponse 401, un accès refusé une réponse 403 et une vérification Player indisponible une réponse 503.

## Catalogue et mesures

La réponse contient `heroId`, `category`, `asOf` et les 312 entrées `items` dans l’ordre du catalogue. Le catalogue complet permet de chercher dans toutes les familles dès la première requête. Le serveur lit uniquement les valeurs de la famille demandée. Chaque ligne donne sa clé `key`, son libellé `label`, son numéro de catégorie `category`, sa famille `family`, sa portée `scope`, son unité `unit`, son état `status` et ses relevés `values`.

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

An `unavailable` statistic can include `notOccurred: true` when verified records establish that there was no qualifying activity. For example, a confirmed defeat can leave the first victory date empty while the wins counter shows zero. An unavailable statistic without this flag has missing data.

Un relevé contient un `label` de contexte, nul pour une mesure simple, et une `value` sous forme de chaîne. Les compteurs et montants restent exacts au-delà de la précision entière de JavaScript. Les unités sont `number`, `ratio` (0,125 représente 12,5 %), `seconds`, `date` (ISO 8601 UTC), `gold` (unité principale après application de l’échelle du registre) et `text`. Les valeurs par partie, étage, difficulté, origine ou version de collection sont séparées. Les listes par partie couvrent les 100 entrées les plus récentes et indiquent toute troncature. Les totaux portent sur l’historique consolidé disponible. En l’absence de nom dans les événements, les monstres, armes et objets sont numérotés dans le résultat. Ces numéros peuvent changer avec le contenu du catalogue.

`asOf` correspond à la borne de consolidation du warehouse. Les requêtes d’une même réponse utilisent une transaction PostgreSQL en lecture répétable. Les six compteurs du résumé conservent les zéros publiés selon la version de projection. Les mesures `account_sessions`, `account_ng_plus`, `account_max_level` et `active_heroes` utilisent le profil courant de Player. Si le profil manque ou ne contient plus le héros, ces quatre valeurs restent indisponibles. Un portefeuille incomplet ne fournit aucun solde estimé.

## Succès

Il existe **100 règles actives**. Un héros dont la classe est connue voit 44 objectifs personnels. Le joueur voit les mêmes 40 objectifs de compte quel que soit le héros sélectionné. Les huit statistiques de la famille 17 portent uniquement sur les succès du héros.

| Journal | Objectifs actifs | Qui entre dans le taux de déblocage |
| --- | ---: | --- |
| Héros, communs | 36 | Tous les héros publiés |
| Héros, guerrier | 8 | Les guerriers publiés |
| Héros, mage | 8 | Les mages publiés |
| Héros, chaman | 8 | Les chamans publiés |
| Compte | 40 | Chaque compte observé une seule fois, même avec plusieurs héros |

Les [règles de héros](../Leaderboard.Infrastructure/Migrations/Hybrid/HeroCatalogue.sql) et les [règles de compte](../Leaderboard.Infrastructure/Migrations/Hybrid/PlayerCatalogue.sql) associent chaque identifiant à un titre et à une condition en anglais. Le paramètre historique `locale` reste accepté par l’explorateur, qui renvoie le catalogue anglais. Quatre anciens objectifs de héros exigeaient des mini-boss, des éliminations multiples en une seule action ou des soins aux alliés. Le catalogue actif les remplace par 100 monstres vaincus, 50 combats gagnés, 5 victoires en combat de suite et 3 combats dans un donjon terminé. Les anciennes règles et leurs éventuelles attributions restent dans l’historique.

### Lire la réponse

Chaque réponse contient `asOf` et `items`. La portée `scope` vaut `hero` ou `player`. `heroClass` est renseigné uniquement pour les objectifs de classe. Avant la première consolidation, la classe reçue de Player pendant le contrôle de propriété permet de présenter les bons seuils. Si la classe est inconnue, seules les 36 règles communes s’affichent. Les champs `label` et `conditionEn` donnent le titre et la condition en anglais. `labelEn` reprend le titre pour les clients existants.

- `complete` indique si la mesure a pu être établie. Une valeur inconnue reste nulle. **Seul `grantedAt` confirme le déblocage.**
- `classProgress` contient les codes validés pour les sept objectifs par classe. Un tableau vide signifie qu’aucune classe n’est validée. Les autres objectifs renvoient une valeur nulle.
- `unlockRate` exprime la part des titulaires parmi les participants éligibles à cette version. Les titulaires d’une version antérieure conservent le seuil, la valeur et la date du premier déblocage. Ils ne peuvent pas gagner à nouveau le même identifiant et restent hors du calcul de rareté de la nouvelle version. Un succès retiré sort du dénominateur de progression.

### Quelques exemples

- Gagner avec un chaman aux côtés d’un mage et d’un guerrier peut débloquer **L’équipe parfaite** sur ce chaman. Pour **Maître des trois classes**, seul le chaman est validé. Le joueur doit aussi gagner en jouant lui-même le mage puis le guerrier, dans l’ordre de son choix. Le calcul part du résultat individuel et de la place du héros dans le groupe initial. Une défaite ou une partie sans fin confirmée ne donne aucune victoire.
- Deux héros à 6 000 et 5 000 XP débloquent **Première récolte** pour leur compte. Chaque héros reste sous son seuil personnel de 10 000 XP. Les séries utilisent le meilleur résultat d’un héros. Les objets, monstres et jours UTC distincts sont dédupliqués entre héros.
- La suppression d’un héros conserve les contributions déjà publiées, les classes validées et les succès de compte. Les objectifs explicitement liés aux héros actifs, comme posséder trois héros de niveau 20, se recalculent sur les héros restants. Les preuves jamais consolidées avant la disparition d’un héros ne sont pas garanties.
- La suppression du compte efface le journal du compte et ses contributions. Une empreinte du compte supprimé empêche de le recréer au rejeu. Les événements de suppression sont revalidés à l’ingestion et pendant une reconstruction depuis l’archive.

## Déploiement et recette

Appliquer la migration EF `20261225000000_HybridAchievements` et déployer Leaderboard avant les interfaces. Laisser passer une consolidation du warehouse pour publier les progrès et vérifier `asOf`. Le calcul utilise les preuves disponibles dans les projections existantes. Les contrats Protobuf et le calcul du score restent inchangés. Le retour arrière de la migration est réservé à une installation sans progression ni effacement. Après utilisation, conserver la sauvegarde PostgreSQL pour retrouver les dates et les progrès historiques.

Avec les services de test du dépôt, exécuter `dotnet test --solution Leaderboard.Presentation.slnx --parallel none`. Les tests `StatisticsExplorerTests` vérifient les 17 lectures, la numérotation et le cas sans publication. `HybridVictoryTests`, `PlayerAchievementTests` et `MatchEndTriggerTests` couvrent les classes, les totaux, la rareté, les suppressions, les versions et le rejeu.

## Portefeuilles

`/players/me/wallet-statistics` résout le propriétaire depuis l'identité ; le client
ne choisit ni compte ni portefeuille. Une liste vide signifie qu'aucun portefeuille
vérifié n'est disponible. Les montants sont des chaînes en unités mineures :
`"1234"` pour `gold` à l'échelle 2 signifie 12,34. La réponse précise début de
couverture et dernière séquence ; elle n'expose pas le journal des transactions.
L'unité `gold` de l'explorateur est, elle, déjà exprimée en unité principale.

## Rang interne par gRPC

`leaderboard.v1.LeaderboardRankService.GetHeroRank` écoute sur le port interne
HTTP/2 8081. Le [contrat](../Leaderboard.Contracts/Protos/leaderboard_rank_v1.proto)
retourne `ranked`, `rank` et `ranked_heroes`, sur la génération active.
Un héros inconnu ou sans score/XP est non classé, avec rang 0 ; un identifiant mal
formé donne `INVALID_ARGUMENT`. Player utilise ce résultat pour le matchmaking.
Le routage et les politiques réseau de plateforme doivent limiter cet accès interne.

## Opérations

Les routes de reconstruction sont décrites dans l'[exploitation](deployment-configuration.md).
Les invariants d'XP, score, groupe, couverture et suppression sont regroupés dans
l'[architecture](architecture.md).
