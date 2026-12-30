# Lantern · Préversions du lot E

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `lot-e-packages/README.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../../passation/README.md) pour reprendre le service.

Ces quatre paquets NuGet ont été téléchargés depuis le [registre GitHub Packages de l’organisation](https://nuget.pkg.github.com/ProjectLanternDI3P1P2/index.json) après publication. Les liens mènent aux exécutions de publication des projets propriétaires.

| Paquet | Version NuGet | Révision source | Publication |
|---|---|---|---|
| Leaderboard.Contracts | 5.1.0-e.3 | `71f50ae` | [Leaderboard](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/actions/runs/51617041292) |
| Dungeon.Contracts | 13.1.0-e.1 | `7f9790f` | [Dungeon](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/actions/runs/51617045159) |
| Reward.Contracts | 12.1.0-e.1 | `0432e0a` | [Reward](https://github.com/ProjectLanternDI3P1P2/reward-backend/actions/runs/51617050003) |
| Combat.Contracts | 7.1.0-e.1 | `7934312` | [Combat](https://github.com/ProjectLanternDI3P1P2/combat-backend/actions/runs/51617054391) |

Chaque version correspond au tag `contracts-preview-v<version>` de son dépôt. Le fichier `.nuspec` donne la version NuGet et le commit complet. Les projets ciblent .NET 10. Les bibliothèques générées se trouvent sous `lib/net10.0` et les sources Protobuf sous `proto`. Player.Contracts reste en 9.0.0.

Après extraction, exécuter `sha256sum -c SHA256SUMS` dans le dossier contenant les paquets. Le registre reste la source utilisée par les PR. L’archive sert à vérifier les binaires reçus et ne contient aucun identifiant de connexion. Une compilation complète dépend également des autres paquets référencés par les solutions.
