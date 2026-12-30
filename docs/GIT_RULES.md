# Développer, tester et livrer

## Structure et conventions

Les dépendances pointent vers le domaine : Application utilise Domain,
Infrastructure implémente les ports et Presentation compose les composants.
Domain ne dépend ni d'ASP.NET, ni d'EF, ni du broker ou des clients distants.
Les cas d'utilisation restent organisés par fonctionnalité dans Application.

- Garder les invariants dans le domaine et l'orchestration dans les cas d'utilisation.
  Les contrôleurs adaptent les requêtes/réponses et délèguent aux cas d'utilisation
  ou ports de lecture ; ils ne portent pas les règles métier.
- Mapping manuel près des frontières, DTO distincts des entités EF, injection par
  constructeur et configuration typée `IOptions`. Ne pas ajouter de couche ou
  bibliothèque partagée sans besoin concret.
- `Guid` pour les identifiants ; noms explicites `HeroId`, `RunId`, `CombatId`.
  `DateTimeOffset` en UTC, suffixes `At` pour les instants et durées explicites.
  PascalCase pour types/membres publics, camelCase pour paramètres et variables,
  préfixe `I` pour interfaces, suffixe `Async` pour les méthodes asynchrones.
- Nommer les cas d'utilisation `…Command`, `…Query`, `…Handler`, `…Validator` ;
  les événements décrivent un fait passé. Éviter les synonymes pour un même concept.
- Une commande est une frontière transactionnelle ; le pipeline MediatR valide
  le commit des commandes. Les repositories ne décident pas eux-mêmes de commits
  intermédiaires. Les registres techniques à transaction explicite doivent garder
  leurs garanties documentées, notamment l'XP et la publication du warehouse.
- Propager `CancellationToken` jusqu'aux accès I/O. Fixer des délais aux appels
  distants ; un retry exige une opération rejouable et une clé d'idempotence.
- HTTP JSON en camelCase, enums textuels, dates ISO 8601, réponses DTO sans enveloppe
  générique `data`, pagination `page`/`pageSize`. Les erreurs métier utilisent
  ProblemDetails ; les validateurs produisent 422, les contrôles syntaxiques des
  contrôleurs peuvent produire 400, selon le contrat d'API existant.
- Conserver noms et numéros Protobuf ; versionner un changement de sens. Les faits
  métier et leur outbox sont atomiques. Une rediffusion réutilise octets et MessageId.

La [configuration](deployment-configuration.md), l'[API](statistics-explorer.md)
et les [contrats](contract-lifecycle.md) complètent ces règles.

## Migrations et formatage

```bash
dotnet tool restore
dotnet csharpier check .
dotnet tool run dotnet-ef migrations add NomMigration --project Leaderboard.Infrastructure --startup-project Leaderboard.Presentation
```

Chaque changement de schéma garde une migration EF et, si nécessaire, ses scripts
SQL versionnés. Ne pas remplacer une fonction par modification textuelle fragile.
En dehors de Development, les migrations sont exécutées séparément avec `--migrate`
par l'image candidate. Une descente de schéma peut supprimer des preuves persistées.
Ne pas reformater des fichiers sans rapport avec le changement.

## Tests

Les [tests](../Leaderboard.Test) couvrent contrats, décodeurs, registre XP, publications,
classements, preuves, suppressions et API. Tester le comportement observable avec
des données explicites pour les valeurs exactes. Utiliser Moq pour les dépendances
isolées, Bogus pour les jeux de données et les bibliothèques d'assertion du dépôt.
EF InMemory ne remplace pas PostgreSQL pour les verrous, transactions, migrations
et requêtes. Préférer le niveau de test le plus simple qui vérifie le risque réel.

```bash
docker compose up -d --wait postgres mongo rabbitmq
dotnet test --solution Leaderboard.Presentation.slnx --parallel none
python3 -B -m unittest discover -s .github/actions/contracts
```

Les fixtures créent des bases et files dédiées ; Respawn réinitialise les tables.
MongoDB doit être un replica set, authentifié pour les tests de droits append-only.
Variables de connexion et accès NuGet : [démarrage](demarrage-local.md) et
[configuration](deployment-configuration.md). Les données de
`docs/fixtures/us-collecte-01` sont utilisées par les tests et la validation du package.

Pour les calculs sensibles, couvrir l'idempotence, le fait manquant, l'arrivée
tardive, le KO/départ et la preuve contradictoire. Une colonne SQL présente ou un
taux de couverture élevé ne prouve pas le scénario intégré. Les [tests du warehouse](../Leaderboard.Test/Integration/Warehouse)
et de [classement](../Leaderboard.Test/Integration/HeroRanking) fournissent les cas de référence.

Les charges longues sont explicites : [banc collecteur](../scripts/collection/README.md)
et `LEADERBOARD_PERF_EVENT_COUNT` pour le test de reconstruction. Mesurer séparément
collecte, recalcul et affichage ; un succès du collecteur n'homologue pas toute la chaîne.

## Journaux

En production, Serilog écrit un objet JSON par ligne sur la console. Le collecteur
de plateforme l'achemine ; l'application n'envoie pas directement à Loki.
Champs : `timestamp`, `level` en minuscules, `service=leaderboard-backend`,
`origin=backend`, `message`, `properties` et éventuellement `exception`.
Conserver `CorrelationId` quand il existe et utiliser des propriétés structurées,
sans interpolation de secrets dans les messages ou exceptions. Le filtrage masque
des propriétés sensibles mais ne dispense pas de choisir ce qui est journalisé.

## Git et livraison

| Branche | Rôle |
| --- | --- |
| `dev` | Intégration et branche par défaut des PR de fonctionnalité |
| `main` | Versions et promotions contrôlées par les workflows de livraison |
| `feature/…`, `fix/…`, `docs/…`, `chore/…` | Branches de travail créées depuis `dev` |

Utiliser des merge commits pour les PR vers `dev` et `main`, sans squash ni rebase
merge. Ne pas pousser directement sur ces branches protégées. Release Please lit
les commits individuels ; un back-merge automatique reporte les releases vers `dev`.
Les promotions isolées et fusions conditionnelles de contrats sont décrites dans
le [cycle de vie](contract-lifecycle.md), sans approbation automatique ajoutée.

Messages Conventional Commits : `<type>(<scope optionnel>): <sujet>`, en-tête de
100 caractères maximum. `feat` déclenche une mineure, `fix`/`perf` une correction ;
`!` ou `BREAKING CHANGE:` signale une majeure. `docs`, `test`, `chore`, `ci`,
`build`, `style` sont cachés des notes et ne déclenchent pas seuls de release.
Les règles exactes restent dans les configurations Release Please et Commitlint.

Installer les hooks avec `dotnet tool restore` puis `dotnet husky install`.
Le hook de pré-commit formate et réindexe les fichiers de code configurés ;
`commit-msg` contrôle le message. Les workflows de référence sont dans
[.github/workflows](../.github/workflows) : lint/test/build, Commitlint, Sonar,
sécurité, publication, CD et back-merge. Une livraison applicative et une publication
de contrat sont indépendantes ; un tag applicatif déclenche la chaîne d'image et
la promotion GitOps selon le workflow CD.
