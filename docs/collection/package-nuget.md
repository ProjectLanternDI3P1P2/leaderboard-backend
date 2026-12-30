# Distribution du contrat commun

`Leaderboard.Contracts` est maintenu dans ce dépôt et utilisé par les cinq services
.NET pour produire les événements de collecte. Le projet propriétaire est
[Leaderboard.Contracts.csproj](../../Leaderboard.Contracts/Leaderboard.Contracts.csproj).
La version publiée est gérée indépendamment de la version applicative.

Le [guide du package](../../Leaderboard.Contracts/README.md) décrit les messages
et un exemple producteur. Le [cycle de vie des contrats](../contract-lifecycle.md)
fait référence pour les préversions, les promotions, les dépendances et la rétention.

## Dépendances et restauration

Leaderboard conserve ses `ProjectReference` internes. Chaque consommateur déclare
ses dépendances officielles et leurs versions exactes dans son `contracts.json`.
Le générateur entretient les projets et les contextes Docker associés. Prévoir
l'accès de lecture GitHub Packages pour les développeurs et les workflows consommateurs.
Voir le [démarrage local](../demarrage-local.md) pour la configuration des identifiants.

La version du projet propriétaire et les manifests sont la référence à consulter ;
les préversions du lot E ne sont pas les versions à réinstaller pour un nouveau clone.
Elles restent dans les [archives de publication](../archives/2026-12-30-racine/README.md).

## Vérifier avant publication

Depuis la racine du dépôt, avec PowerShell et le SDK compatible avec `global.json` :

```powershell
./scripts/contracts/verify-package.ps1
```

Le script construit le paquet dans un répertoire temporaire neuf et vérifie :

- l'identité du package, sa version, le dépôt propriétaire et, si fourni, le tag attendu ;
- le README, la DLL et les trois sources Protobuf embarquées ;
- les deux dépendances autorisées, `Google.Protobuf` et `Grpc.Core.Api` ;
- la restauration et l'exécution d'un consommateur indépendant dans un cache isolé,
  avec les fixtures du [manifeste](../fixtures/us-collecte-01/manifest.json).

Ce contrôle utilise les sources et fixtures courantes. Il ne démarre ni broker ni
base, et ne publie rien. Les comptes rendus mentionnant 43 fixtures et 17 routes
correspondent à un ancien périmètre. La collecte actuelle comprend 27 routes.

## Release et publication

1. Modifier le contrat officiel et valider sa compatibilité Protobuf. La CI commune
   vérifie les sources compilées et embarquées, puis les changements avec Buf.
2. Suivre la préversion de la PR si une intégration le nécessite, selon le
   [cycle de vie](../contract-lifecycle.md). Une sélection expérimentale reste explicite.
3. Promouvoir les bonnes sources vers `main` et vérifier la PR Release Please du
   composant `leaderboard-contracts`. La version de départ n'est pas fixée dans ce guide :
   elle est lue dans le projet et les manifestes de release.
4. Après fusion de la release du contrat, le tag `leaderboard-contracts-vN.0.0`
   déclenche la vérification et la publication NuGet. Le workflow vérifie sa provenance.
5. Vérifier la publication et les PR de dépendances, puis la CI des consommateurs.
   La livraison applicative reste une étape séparée avec des dépendances stables.

Ne pas déplacer un tag ni republier une version existante. Les anciennes étiquettes
`contracts-v1.0.0` et `contracts-v2.0.0` appartiennent à l'historique Combat ; elles ne
sont pas les tags à utiliser pour une nouvelle release Leaderboard.
`BOT_TOKEN` est nécessaire au flux Release Please décrit par les workflows du dépôt.

La réussite du test de package ne prouve ni le trafic en production ni la compatibilité
des images déjà en service. Les contrôles de mise en service sont dans le
[guide OPS](../ops/README.md).
