# Lantern · Livraison des backends

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `Lantern-production-backends-2026-12-25.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../passation/README.md) pour reprendre le service.

Le [relevé GitOps](https://github.com/ProjectLanternDI3P1P2/platform-gitops/actions/runs/51784949056) utilise les notifications d’Argo CD. Les heures du tableau correspondent aux notifications, en UTC. Une ligne « Synced / Healthy » avec le statut « Up to date » confirme que le tag publié et l’empreinte déclarée dans GitOps correspondent à l’image rapportée par Argo CD.

| Service | Version GitOps | PR de version | PR GitOps | Dernier état Argo CD | Branche dev |
|---|---|---|---|---|---|
| Leaderboard | [v2.10.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/releases/tag/v2.10.0) | [#105](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/105) | [#295](https://github.com/ProjectLanternDI3P1P2/platform-gitops/pull/295) | Synced / Healthy · 2026-12-25 12:10 UTC | [48e9fa84](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/48e9fa8443bfcdd8203ac82ec5a76f44eeca59ed) |
| Player | [v1.17.0](https://github.com/ProjectLanternDI3P1P2/player-backend/releases/tag/v1.17.0) | [#156](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/156) | [#296](https://github.com/ProjectLanternDI3P1P2/platform-gitops/pull/296) | Synced / Healthy · 2026-12-25 12:11 UTC | [9e1d1e8d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/9e1d1e8df7c22daa0ce9a55a17c095447f031bae) |
| Reward | [v1.14.0](https://github.com/ProjectLanternDI3P1P2/reward-backend/releases/tag/v1.14.0) | [#129](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/129) | [#297](https://github.com/ProjectLanternDI3P1P2/platform-gitops/pull/297) | Synced / Healthy · 2026-12-25 12:10 UTC | [40c762eb](https://github.com/ProjectLanternDI3P1P2/reward-backend/commit/40c762eb8abf28a3ec94df575e1fb6f4ec1364d1) |
| Combat | [v1.13.0](https://github.com/ProjectLanternDI3P1P2/combat-backend/releases/tag/v1.13.0) | [#124](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/124) | [#298](https://github.com/ProjectLanternDI3P1P2/platform-gitops/pull/298) | Synced / Degraded · 2026-12-25 12:12 UTC | [ad6a7e0c](https://github.com/ProjectLanternDI3P1P2/combat-backend/commit/ad6a7e0c3e8b88498885b43c9b90838ef538182f) |
| Dungeon | [v2.20.0](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/releases/tag/v2.20.0) | [#178](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/178) ouverte | En attente | Synced / Healthy · 2026-12-25 12:12 UTC | [efa5c4e2](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/commit/efa5c4e283151e0601445de093255f8f41254af4) |

## Contrôles de livraison

La CD vérifie les versions des contrats et les DLL de chaque image avant publication. Le contrôle Harbor, la signature et la vérification de provenance ont réussi pour les images listées ci-dessous. Les liens permettent de comparer le commit du tag et l’empreinte à la configuration déployée.

Sur Player, [#155](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/155) a intégré les dépendances stables et [#151](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/151) a intégré le code applicatif. Release Please a renvoyé une erreur 422 en voulant recréer [#156](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/156). Le titre et les notes ont été réalignés sur le changelog généré. La CI de la révision finale et la publication de 1.17.0 ont réussi.

Le suivi GitHub Projects a connu des erreurs HTTP 502 et 403. Les exécutions ultérieures ont permis de relire les confirmations d’Argo CD. Les notifications ne donnent pas accès aux journaux détaillés de chaque pod ou migration.

Les vérifications publiques ont porté sur la lecture du classement et les deux sondes de santé de Dungeon. Aucun scénario de jeu authentifié n’a été exécuté. La liaison RabbitMQ D01 de début de donjon vers Rewards reste une opération distincte.

## Empreintes et contrats

### Leaderboard v2.10.0

[Publication](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/actions/runs/51778050254) · [Commit applicatif](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5e7562ea37fa2348260a58576f6fe4124df02185) · [Configuration GitOps](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/e3cb31e599cab51d04b989ebc6f3ed44179e01f8/apps/leaderboard/overlays/k3s/kustomization.yaml)

`sha256:e3d50cdaa1ace3750e482d5e0636111a1cd4c73878bdd8572c13cf1a0d26db5a`

Dungeon.Contracts 14.0.0, Leaderboard.Contracts 6.0.0, Player.Contracts 9.0.0, Reward.Contracts 13.0.0.

### Player v1.17.0

[Publication](https://github.com/ProjectLanternDI3P1P2/player-backend/actions/runs/51779290143) · [Commit applicatif](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/00776cecccdadd89501080c2d0dd0ed717f801bf) · [Configuration GitOps](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/61d52e6a07c095d63c29a36bacb1b99efd3e3629/apps/player/overlays/k3s/kustomization.yaml)

`sha256:cbc8e5f7026e56632bf2b1ba92935f42071e753bf0c6dc14dc4dbc16836a5400`

Dungeon.Contracts 14.0.0, Leaderboard.Contracts 6.0.0, Player.Contracts 9.0.0, Reward.Contracts 13.0.0.

### Reward v1.14.0

[Publication](https://github.com/ProjectLanternDI3P1P2/reward-backend/actions/runs/51780810672) · [Commit applicatif](https://github.com/ProjectLanternDI3P1P2/reward-backend/commit/64cb318c06753dcb36ea82da5e30e4d27318147f) · [Configuration GitOps](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c248db9ac7a99d71f57b9f29ddf15c18ae8216b7/apps/rewards/overlays/k3s/kustomization.yaml)

`sha256:6f7868700c40ae83f11760bdd8a4fe77b0120e667a400dacb6f3e79e6401a23e`

Dungeon.Contracts 14.0.0, Leaderboard.Contracts 6.0.0, Reward.Contracts 13.0.0.

### Combat v1.13.0

[Publication](https://github.com/ProjectLanternDI3P1P2/combat-backend/actions/runs/51782065382) · [Commit applicatif](https://github.com/ProjectLanternDI3P1P2/combat-backend/commit/c3d68899d8544af61460a313f67cb264cf9daaf6) · [Configuration GitOps](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/7d7aeeed9b30a150474b8e5f301035bff9839e9b/apps/combat/overlays/k3s/kustomization.yaml)

`sha256:40b81854eea20cbfaa514fee78b901b3bae3c8fb1e8f41da2314376c33210021`

Combat.Contracts 8.0.0, Dungeon.Contracts 14.0.0, Leaderboard.Contracts 6.0.0, Player.Contracts 9.0.0, Reward.Contracts 13.0.0.

La dernière notification ne confirme pas la bonne santé de cette image.
