# Lantern · Publication des contrats Protobuf du 25 décembre 2026

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `Lantern-publication-contrats-stables.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../passation/README.md) pour reprendre le service.

Les quatre paquets NuGet sont publiés sur GitHub Packages. Les 13 PR de dépendances ont été fusionnées dans les cinq branches `dev` après validation de leurs derniers commits. Les branches locales correspondent aux branches distantes. Aucune version applicative n’a été publiée pendant cette opération.

## Publications

Les quatre promotions de `dev` vers `main` ont conservé l’historique complet. Les quatre PR Release Please de contrats ont ensuite mis à jour les versions, les manifestes et les journaux de modifications. Les huit PR totalisent 62 contrôles réussis. Chaque journal NuGet confirme l’envoi du paquet. Le contenu du répertoire de chaque contrat dans `dev` est identique à celui du tag publié.

| Contrat | Promotion | Version | Publication NuGet | Tag | Retour dans `dev` |
| --- | --- | --- | --- | --- | --- |
| Leaderboard.Contracts | [#98](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/98) | [#100](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/100) | [6.0.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/actions/runs/51706714700) | [leaderboard-contracts-v6.0.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/releases/tag/leaderboard-contracts-v6.0.0) | [Réintégration](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/actions/runs/51706714879) |
| Dungeon.Contracts | [#170](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/170) | [#172](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/172) | [14.0.0](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/actions/runs/51706415498) | [contracts-v14.0.0](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/releases/tag/contracts-v14.0.0) | [Réintégration](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/actions/runs/51706415500) |
| Combat.Contracts | [#116](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/116) | [#118](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/118) | [8.0.0](https://github.com/ProjectLanternDI3P1P2/combat-backend/actions/runs/51706423220) | [contracts-v8.0.0](https://github.com/ProjectLanternDI3P1P2/combat-backend/releases/tag/contracts-v8.0.0) | [Réintégration](https://github.com/ProjectLanternDI3P1P2/combat-backend/actions/runs/51706423231) |
| Reward.Contracts | [#122](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/122) | [#123](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/123) | [13.0.0](https://github.com/ProjectLanternDI3P1P2/reward-backend/actions/runs/51706568526) | [contracts-v13.0.0](https://github.com/ProjectLanternDI3P1P2/reward-backend/releases/tag/contracts-v13.0.0) | [Réintégration](https://github.com/ProjectLanternDI3P1P2/reward-backend/actions/runs/51706568768) |

Player.Contracts reste en version 9.0.0.

## Dépendances intégrées

Les 13 PR totalisent 133 contrôles réussis sur les commits fusionnés. Les 26 étapes de publication et de commentaire de préversion étaient sans objet. La dérogation autorisée a permis de passer la revue obligatoire. Les protections des dépôts sont restées en place.

| Dépôt | PR | Contrat | Ancienne version | Stable | Contrôles réussis | Fusion |
| --- | --- | --- | --- | --- | --- | --- |
| Leaderboard | [#101](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/101) | Dungeon.Contracts | 13.1.0-e.1 | 14.0.0 | 10 | [`60d40df`](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/60d40df4e996f3858768d42fe470040d2c1f1cb5) |
| Leaderboard | [#102](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/102) | Reward.Contracts | 12.1.0-e.1 | 13.0.0 | 10 | [`75fe6cf`](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/75fe6cf46070431fcc082b39afd2d34a965b43ea) |
| Dungeon | [#173](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/173) | Combat.Contracts | 7.1.0-e.1 | 8.0.0 | 10 | [`07278e0`](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/commit/07278e0fe78505fc9bc8b5431365d212e6bf90f2) |
| Dungeon | [#174](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/174) | Reward.Contracts | 12.1.0-e.1 | 13.0.0 | 10 | [`98d45a4`](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/commit/98d45a46d59c05c7ce3de082fc6ded4bde92564a) |
| Dungeon | [#175](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/175) | Leaderboard.Contracts | 5.1.0-e.3 | 6.0.0 | 10 | [`f4cd3f8`](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/commit/f4cd3f8aa729770e1b51dac59a39c0007beaeff6) |
| Combat | [#119](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/119) | Dungeon.Contracts | 13.1.0-e.1 | 14.0.0 | 11 | [`18eb3ef`](https://github.com/ProjectLanternDI3P1P2/combat-backend/commit/18eb3eff05952c78e6d306ae6b7382408ee22b37) |
| Combat | [#120](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/120) | Leaderboard.Contracts | 5.1.0-e.3 | 6.0.0 | 11 | [`c474902`](https://github.com/ProjectLanternDI3P1P2/combat-backend/commit/c474902bf220c508cf0835bd0579b5b38f96edb5) |
| Combat | [#121](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/121) | Reward.Contracts | 12.1.0-e.1 | 13.0.0 | 11 | [`fe02988`](https://github.com/ProjectLanternDI3P1P2/combat-backend/commit/fe0298897133ff5d55c15f932bfcb9400905a409) |
| Reward | [#125](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/125) | Dungeon.Contracts | 13.1.0-e.1 | 14.0.0 | 10 | [`9a80a52`](https://github.com/ProjectLanternDI3P1P2/reward-backend/commit/9a80a5288558bfcae9d677ece57db767859b3c9a) |
| Reward | [#126](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/126) | Leaderboard.Contracts | 5.1.0-e.3 | 6.0.0 | 10 | [`4cc056f`](https://github.com/ProjectLanternDI3P1P2/reward-backend/commit/4cc056f89c564e1b943e5fc13abda0150582908a) |
| Player | [#148](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/148) | Reward.Contracts | 12.1.0-e.1 | 13.0.0 | 10 | [`8ef320c`](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/8ef320c6487ac3e7a931efd38657a719068079da) |
| Player | [#149](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/149) | Leaderboard.Contracts | 5.1.0-e.3 | 6.0.0 | 10 | [`2faffcf`](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/2faffcf00a8bd7cb0df017ef2a342d9e864e6771) |
| Player | [#150](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/150) | Dungeon.Contracts | 13.1.0-e.1 | 14.0.0 | 10 | [`fcf6787`](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/fcf6787a700f4bcf77047ce6a11c8490224b744c) |

Pour chaque PR, le contenu de la fusion correspond exactement au commit testé. Le projet .NET fixe la version stable et `Dockerfile.dev` utilise désormais la version portée par le projet producteur. Les différences cumulées correspondent aux 13 changements prévus.

| Branche | Commit de dev | Références mises à jour | Contrôles après fusion |
| --- | --- | --- | --- |
| Leaderboard | [`75fe6cf`](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/75fe6cf46070431fcc082b39afd2d34a965b43ea) | Dungeon 14.0.0, Reward 13.0.0 | Réussis |
| Dungeon | [`98d45a4`](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/commit/98d45a46d59c05c7ce3de082fc6ded4bde92564a) | Combat 8.0.0, Reward 13.0.0, Leaderboard 6.0.0 | Réussis |
| Combat | [`c474902`](https://github.com/ProjectLanternDI3P1P2/combat-backend/commit/c474902bf220c508cf0835bd0579b5b38f96edb5) | Dungeon 14.0.0, Leaderboard 6.0.0, Reward 13.0.0 | Réussis |
| Reward | [`4cc056f`](https://github.com/ProjectLanternDI3P1P2/reward-backend/commit/4cc056f89c564e1b943e5fc13abda0150582908a) | Dungeon 14.0.0, Leaderboard 6.0.0 | Réussis |
| Player | [`fcf6787`](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/fcf6787a700f4bcf77047ce6a11c8490224b744c) | Reward 13.0.0, Leaderboard 6.0.0, Dungeon 14.0.0 | Réussis |

## Point de vigilance sur la synchronisation

Lors des fusions intermédiaires, le robot a correctement actualisé les branches restantes, puis GitHub a refusé la création de doublons avec le code HTTP 422. La [recherche REST par branche](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/0c097452933e7e483b1e600afead6aba24665bc9/.github/actions/contracts/sync_contracts.py#L226-L237) ne retrouvait pas la PR existante. Sur Leaderboard #102, la recherche GraphQL par `headRefName` et `baseRefName` a retrouvé la bonne PR. Les cinq dernières synchronisations sont vertes. Le robot reste à corriger pour les futures mises à jour simultanées.

## Avant les versions applicatives

Les mises à jour des références sont sur `dev`. Il reste à promouvoir les cinq branches vers `main` puis à vérifier les versions des images candidates. Les quatre dépôts producteurs ont encore des préversions sur `main`. Player y référence encore Leaderboard 4.0.0, Dungeon 12.0.0 et Reward 10.0.0.

Les PR applicatives [Leaderboard #99](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/99), [Dungeon #171](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/171), [Combat #117](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/117), [Reward #124](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/124) restent ouvertes. Aucun déploiement ni changement GitOps n’a été lancé. Le [plan de préparation](Lantern-preparation-production-statistiques.md) détaille les migrations et la séquence de mise en service.
