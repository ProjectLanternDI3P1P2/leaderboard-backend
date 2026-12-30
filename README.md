# Leaderboard et Progression

**[Avancement actuel et reste à faire](docs/avancement.md)** ·
**[Démarrer en local](docs/demarrage-local.md)**

Service .NET 10 chargé de l'XP persistée, des classements et des statistiques.
Le code expose **312 statistiques dans 17 familles** et **100 règles de succès**.
Les 18 mesures réservées et les validations encore nécessaires sont dans l'avancement.
Ces nombres décrivent le code ; la couverture réelle doit être vérifiée en environnement.

Le site affiche les classements, statistiques et succès. Le jeu y renvoie et lit
l'XP en direct. Player reste propriétaire des comptes, héros et sessions de jeu.

## Documentation

| Besoin | Document |
| --- | --- |
| Savoir ce qui est livré et ce qui reste | [Avancement](docs/avancement.md) |
| Installer les accès, démarrer et tester | [Démarrage local](docs/demarrage-local.md) |
| Comprendre les responsabilités, l'XP et les preuves | [Architecture et règles métier](docs/architecture.md) |
| Intégrer le classement et les statistiques | [API HTTP et gRPC](docs/statistics-explorer.md) |
| Configurer, livrer et reprendre le service | [Exploitation](docs/deployment-configuration.md) |
| Modifier les événements et les paquets | [Contrats et publication](docs/contract-lifecycle.md) |
| Coder, tester et contribuer | [Développement et règles Git](docs/GIT_RULES.md) |

## Repères dans le code

| Projet | Contenu |
| --- | --- |
| `Leaderboard.Domain` | Règles, entités, valeurs et interfaces métier |
| `Leaderboard.Application` | Cas d'utilisation, ports, validation et orchestration |
| `Leaderboard.Infrastructure` | PostgreSQL, MongoDB, RabbitMQ, clients et projections |
| `Leaderboard.Presentation` | Contrôleurs HTTP, services gRPC, middleware et santé |
| `Leaderboard.Contracts` | Contrats Protobuf propriétaires et validation |
| `Leaderboard.Test` | Tests unitaires, intégration et bancs optionnels |

Les versions à restaurer sont dans [contracts.json](contracts.json), les projets
propriétaires et les manifestes de release. Les contrats externes utilisent GitHub
Packages : configurer les accès décrits dans le démarrage avant un build neuf.

Le [catalogue embarqué](Leaderboard.Infrastructure/Statistics/Catalogue.json), les
[requêtes SQL](Leaderboard.Infrastructure/Statistics/Queries) et les
[contrats Protobuf](Leaderboard.Contracts/Protos) sont les références exécutables.
Le [README NuGet](Leaderboard.Contracts/README.md) et le
[banc de capacité](scripts/collection/README.md) accompagnent leurs outils.
Les anciennes versions de documentation restent dans l'historique Git.
