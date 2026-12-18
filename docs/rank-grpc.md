# Rang d'un héros par gRPC

Player a besoin de savoir où se trouve un héros au classement pour réunir des joueurs de niveau
proche (ADR-GLOB-012). Leaderboard l'expose en gRPC interne, pas en REST : les services se parlent en
gRPC (ADR-GLOB-001).

| | |
|---|---|
| Service | `leaderboard.v1.LeaderboardRankService` |
| Méthode | `GetHeroRank { hero_id }` → `{ ranked, rank, ranked_heroes }` |
| Port | **8081**, HTTP/2 sans TLS, interne au cluster (comme les ports gRPC des autres services). Le port HTTP 8080 ne change pas. |
| Contrat | `Leaderboard.Contracts`, `Protos/leaderboard_rank_v1.proto`, clients et serveur générés |

- `rank` : 1 pour le meilleur héros, **même ordre que le classement public** (score, sinon XP, puis
  identifiant du héros). 0 quand `ranked` est faux.
- `ranked_heroes` : héros qui ont un score ou de l'XP dans la génération active. Un héros sans
  score ni XP, inconnu, ou une base sans génération publiée, répond `ranked: false` : c'est une
  réponse, pas une erreur.
- `hero_id` mal formé : `INVALID_ARGUMENT`.
- Lecture seule, sur la génération active : un recalcul en cours ne change pas la réponse avant sa
  publication.
- Aucune identité d'utilisateur : le port n'est joignable que depuis le cluster.

## À faire côté déploiement

Le code ouvre le port. Il reste à le **déclarer** : le Service Kubernetes et les politiques réseau de
`platform-gitops` doivent exposer le port 8081 de Leaderboard aux seuls appels de Player, et Player
doit recevoir `Grpc__Leaderboard__Address` (par défaut `http://localhost:8083`, valable seulement en
local).
