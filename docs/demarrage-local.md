# Lancer Leaderboard en local

Guide mis à jour le 30 décembre 2026 depuis `compose.yaml`, `Dockerfile`,
`NuGet.config` et la configuration de l'application. Exécuter les commandes depuis
la racine de `leaderboard-backend`, sauf indication contraire.

## Choisir la pile

| Besoin | Pile |
| --- | --- |
| Développer Leaderboard, ses lectures et sa collecte | Le `compose.yaml` de ce dépôt lance l'API, PostgreSQL, MongoDB et RabbitMQ. |
| Vérifier une vraie partie, l'éligibilité XP et les écrans du site | Utiliser la pile multi-services maintenue dans `frontend-game`, avec les cinq backends, Player et le site. Son guide est `docs/local-stack.md` dans ce dépôt voisin. |

La pile autonome ne démarre pas Player, Reward, Combat ou Dungeon. Elle active la
collecte brute et le publieur XP, mais ne configure ni les clients Player ni les
consommateurs de preuves et d'XP de combat. Les lectures privées ont besoin de Player ;
la pile autonome seule ne valide pas le parcours de progression complet.

## Prérequis et accès NuGet

- Docker avec Compose et les conteneurs Linux.
- Pour développer ou tester hors Docker : SDK .NET 10 compatible avec
  [global.json](../global.json), outils déclarés dans `.config/dotnet-tools.json`.
- Accès en lecture aux paquets GitHub Packages `Player.Contracts`, `Dungeon.Contracts`
  et `Reward.Contracts`, aux versions exactes de [contracts.json](../contracts.json).
  Les autres dépendances utilisent nuget.org selon [NuGet.config](../NuGet.config).

Fournir les identifiants NuGet au format
`Username=<identifiant>;Password=<jeton>;ValidAuthenticationTypes=Basic`, avec les
droits de lecture des paquets et l'autorisation de l'organisation si nécessaire.
Utiliser le mécanisme de secrets de l'équipe ; ne pas versionner les valeurs.

Docker Compose attend la variable `GITHUB_PACKAGES_CREDENTIALS` pour le secret
BuildKit `github_packages_credentials`. Pour les commandes `dotnet` lancées sur
l'hôte, NuGet attend `NuGetPackageSourceCredentials_github`. Si la première variable
est déjà fournie par le gestionnaire de secrets, la seconde peut la reprendre :

```bash
export NuGetPackageSourceCredentials_github="$GITHUB_PACKAGES_CREDENTIALS"
```

Équivalent PowerShell :

```powershell
$env:NuGetPackageSourceCredentials_github = $env:GITHUB_PACKAGES_CREDENTIALS
```

Les exemples `.env.rabbitmq.example` et `.env.mongodb.example` décrivent les réglages
d'application. L'application .NET ne charge pas ces fichiers automatiquement.

## Démarrer avec Docker

```bash
docker compose up -d --build --wait
docker compose ps
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
```

En Development, l'application applique ses migrations PostgreSQL, initialise la
collection et les index MongoDB, puis prépare ses données de démonstration.
Un broker et une file brute font partie de cette pile ; le consommateur applicatif
archive les messages dans MongoDB avant l'acquittement.

| Service | Accès local par défaut |
| --- | --- |
| API / Scalar | <http://localhost:8080/scalar> |
| OpenAPI | <http://localhost:8080/openapi/v1.json> |
| API gRPC | `localhost:8081` |
| PostgreSQL | `localhost:5433`, base et utilisateur `leaderboard`, mode trust local |
| MongoDB | `localhost:27017`, replica set `rs0` |
| RabbitMQ / gestion | <http://localhost:15672>, utilisateur `leaderboard` |
| RabbitMQ / AMQP | `localhost:5672` |

Le mot de passe RabbitMQ local vaut `leaderboard`, ou la valeur de
`RABBITMQ_PASSWORD` si elle est définie. Les ports des bases, du broker et gRPC
sont limités au loopback. Le port HTTP 8080 est publié par le Compose.

```bash
docker compose logs --tail 100 api
curl 'http://localhost:8080/api/leaderboard/v1/public?page=1&pageSize=50'
```

Les données de démonstration et `DevelopmentSeed__UseDemoRanking` sont décrites
dans le [README](../README.md). Pour une recette métier, désactiver le mode de
classement démo et utiliser les services producteurs réels.

## Développer avec l'API hors Docker

```bash
docker compose stop api
docker compose up -d --wait postgres mongo rabbitmq
dotnet tool restore
dotnet restore Leaderboard.Presentation.slnx
dotnet build Leaderboard.Presentation.slnx
dotnet run --project Leaderboard.Presentation --launch-profile http
```

`appsettings.Development.json` utilise PostgreSQL sur le port 5433 et les paramètres
locaux du broker ; la configuration de base pointe vers le replica set MongoDB.
RabbitMQ et la collecte sont désactivés dans les fichiers appsettings. Pour les
activer sur l'hôte en Bash :

```bash
export RabbitMq__Enabled=true
export RawEventConsumer__Enabled=true
```

Définir ces variables avant `dotnet run`. Adapter le mot de passe si le broker
utilise une valeur différente. Pour l'XP et les preuves de combat, configurer aussi
Player et les options du [guide de déploiement](deployment-configuration.md).

## Tests

```bash
docker compose up -d --wait postgres mongo rabbitmq
dotnet test --solution Leaderboard.Presentation.slnx --parallel none
```

Les tests d'intégration créent puis suppriment leurs bases et leurs files dédiées.
Ils nécessitent un PostgreSQL autorisant la création de bases, MongoDB en replica
set et RabbitMQ avec son plugin de gestion. Les contrôles des rôles append-only
MongoDB nécessitent une instance authentifiée, comme celle de la CI ; le Compose
autonome ne configure pas cette authentification.

Les variables de connexion de test sont recensées dans le
[guide de déploiement](deployment-configuration.md). Les tests longs de capacité
et de performance sont activés explicitement : voir le
[banc de collecte](../scripts/collection/README.md).

## Arrêter

```bash
docker compose down
```

Les volumes PostgreSQL, MongoDB et RabbitMQ sont persistants. L'option `-v` les
efface : elle ne fait pas partie de la procédure d'arrêt ordinaire.
