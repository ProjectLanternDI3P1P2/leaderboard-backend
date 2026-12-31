# Cycle de vie des contrats NuGet

Combat, Dungeon, Leaderboard, Player et Reward utilisent les mêmes [tâches de préversion](../.github/workflows/_contract-preview.yaml), [tâches de maintenance](../.github/workflows/_contract-maintenance.yaml) et [scripts testés](../.github/actions/contracts). Les deux workflows d’entrée de chaque dépôt ciblent une révision précise de ces tâches. Les autorisations et les paquets restent ceux du dépôt qui appelle le workflow.

## Publier depuis une PR

1. Modifier le projet officiel `<Service>.Contracts` sur une branche interne et ouvrir une PR vers `dev`. Les fichiers suivis sont les sources Protobuf et C#, le projet, les fichiers props et targets. Une PR de fork ou créée par un bot ne publie rien.
2. Consulter le commentaire **Préversion** de GitHub Actions. Il donne le numéro exact, le commit et la ligne NuGet à employer. Le suffixe `pr114.27` signifie PR 114, exécution 27 du workflow du producteur. Les numéros ne sont pas forcément consécutifs pour une même PR. Le prochain numéro majeur vient de la version de référence sur `dev`, conformément à la politique `always-bump-major` de release-please.
3. Après un changement des sources, retrouver la nouvelle référence dans le même commentaire. Une relance, un changement applicatif seul ou un changement de documentation seul ne justifient pas un nouveau paquet. La vérification utilise l’empreinte des sources et le paquet du registre. Les préversions historiques du lot E sont retrouvées par leur tag et leur commit.

La compilation ne reçoit aucun droit d’écriture. Le job de publication contrôle le nom, la version, le dépôt, le commit, les fichiers Protobuf et la présence de la DLL. L’écriture du commentaire est isolée. Les tags explicites `contracts-preview-v<version>` restent disponibles pour une préversion manuelle. Le suffixe `prN.M` est réservé au workflow.

## Déclarer une dépendance

Chaque dépôt consommateur possède son propre `contracts.json`. La clé du paquet désigne son producteur. La version NuGet s'applique à tous les projets cités, avec leurs éventuels attributs `Aliases` et `PrivateAssets`. Pour ajouter un lien, déclarer le paquet dans ce fichier et donner au consommateur la lecture du package dans **Manage Actions access**.

Dans un espace de travail où les dépôts sont côte à côte, depuis la racine du consommateur, exécuter la commande suivante.

```bash
python3 -B ../leaderboard-backend/.github/actions/contracts/contract_graph.py --write
```

Le générateur entretient le groupe MSBuild `LanternContracts` et la zone balisée de `Dockerfile.dev`. Sans `--write`, il détecte toute dérive comme en CI. L'option `--compose` permet de préparer ou vérifier les contextes du dépôt voisin dans `../frontend-game/compose.backend.dev.yaml`. Sur `dev`, le robot propose une PR dans frontend-game uniquement si les contextes diffèrent. Celle-ci suit le circuit de revue du jeu. Le jeton du robot doit pouvoir lire les cinq backends et ouvrir des PR dans les dépôts concernés.

Docker Compose compile les sources de chaque dépôt voisin. Avant un essai local, positionner chaque clone producteur sur le commit ou le tag voulu. Le numéro passé à `dotnet pack` ne sélectionne aucune source.

## Suivre une préversion

- Pour tester la PR d'un producteur dans tous ses consommateurs déclarés, ajouter le label `contracts:preview` à sa PR interne prête pour revue vers `dev`. Créer ce label dans le dépôt si nécessaire. Plusieurs PR ainsi désignées chez le même producteur interrompent la sélection.
- Pour un seul consommateur, lancer **Update contract dependencies** sur `dev` avec par exemple `Combat.Contracts#114` dans `preview`. La simulation est cochée par défaut. La décocher pour demander une PR.
- Une stable déjà disponible est prioritaire. Une préversion sélectionnée continue à suivre la même PR productrice. Le robot ne remplace pas cette sélection par celle d'une autre fonctionnalité. Une PR de mise à jour fermée volontairement reste fermée.

## Publier et synchroniser

Le premier déploiement des workflows nécessite leur intégration à `dev`, puis à `main` dans les cinq dépôts. Conserver les commits des actions partagées et du workflow GitOps lors des fusions. Jusqu'à l'installation sur `main`, la chaîne de livraison utilise son ancienne version.

1. Un push sur `dev` ou la tâche planifiée aux minutes 17 et 47 UTC lance la réconciliation. Un lancement manuel sans champ `preview` permet de simuler le traitement ou de créer les PR sans lancer de fusion.
2. Le robot propose séparément les sources du contrat sur `main`, en excluant les fonctionnalités applicatives. Pour les paquets utilisés par le contrat promu, il relève aussi les références directes trop anciennes dans les projets déjà présents sur `main`. Il modifie uniquement leur version, conserve les références déjà plus récentes et n'ajoute aucun paquet ni projet applicatif depuis `dev`. Les propriétés MSBuild, plages de versions, préversions et surcharges de versions concernées nécessitent un alignement manuel. Les suppressions de fichiers et les divergences nécessitent une intervention. La promotion attend que `dev` intègre `main`. Release Please prépare la PR de version. Sa fusion déclenche la publication par tag et le retour de la version vers `dev`.
3. Le consommateur compare le paquet au tag du producteur et vérifie que ce tag appartient à `main`. Une référence stable suit les majeures successives sans en sauter. Une préversion suit sa stable cible. Les mises à jour changent ensemble le manifeste, les projets et, si nécessaire, les commandes Docker. Une PR par paquet permet une revue indépendante.
4. Quand toutes les références de `dev` sont stables, le robot propose sur `main` les changements de versions des dépendances communes aux deux branches. Il réapplique les différences sur les fichiers de destination. L'introduction d'une nouvelle dépendance et le code qui l'utilise font partie de la livraison de la fonctionnalité.
5. Le robot peut fusionner au plus une PR par dépôt et par passage automatique. La PR et son dernier commit doivent provenir du compte de service. Il faut une approbation, une base à jour, les contrôles attendus au vert et un contenu reproductible. Les PR de dépendances, de promotion isolée et de version du contrat sont admissibles. Les versions applicatives, PR métier et PR du jeu restent sous contrôle de leurs équipes. Aucune approbation ni dérogation n'est créée par le workflow.

## Contrôles de livraison

- Le contrôle Protobuf vérifie les fichiers compilés et inclus dans le paquet. Les changements sont comparés avec Buf en mode `FILE` avant la préversion, la promotion sur `main` et la publication stable. Conserver la compatibilité des champs et RPC ou introduire une API versionnée.
- Une PR de version applicative, la création du tag et la publication de l'image contrôlent que le contrat local correspond au tag stable et que les dépendances restaurées sont stables. Une promotion de contrat peut ainsi précéder la publication de l'application.
- Le workflow GitOps vérifie sur l'image construite l'inventaire du fichier `.deps.json`, les versions d'assemblage et la présence des DLL. Les empreintes SHA-256 des DLL externes doivent correspondre à la restauration NuGet. Une divergence arrête le push.

## Versions cibles

| Préversion | Stable recherchée |
|---|---|
| Leaderboard.Contracts 5.1.0-e.3 | 6.0.0 |
| Dungeon.Contracts 13.1.0-e.1 | 14.0.0 |
| Combat.Contracts 7.1.0-e.1 | 8.0.0 |
| Reward.Contracts 12.1.0-e.1 | 13.0.0 |
| Player.Contracts 10.0.0-prN.M, exemple futur | 10.0.0 |

Une préversion automatique `X.0.0-prN.M` cible `X.0.0`. La convention manuelle `X.0.0-preview.N` cible la même stable. Les conventions `X.1.0-e.N` et `X.1.0-preview.N` ciblent la majeure suivante. Les autres étiquettes manuelles ne définissent pas de cible automatique.

Le consommateur vérifie les deux archives NuGet, puis la filiation des commits. Après une réécriture d’historique, les sources du projet doivent être identiques à la version et à la documentation près. Si le contrat a évolué entre la préversion et une stable descendante, le journal le signale et la CI de la PR vérifie l’intégration. Une version absente reste en attente. Une provenance incertaine fait échouer la vérification. Il n’y a pas de saut silencieux vers la majeure suivante.

## Conservation

Le dimanche à 03 h 41 UTC, le propriétaire contrôle ses versions du lot E et ses versions `prN.M`. La préversion et la stable cible doivent avoir au moins 60 jours. Pour une version automatique, la PR productrice doit aussi être fermée depuis 60 jours. Toute mention dans une branche, un tag ou une tête de PR ouverte des cinq dépôts prolonge la conservation, y compris dans les scripts et documents. Le contrôle ne couvre pas les consommateurs extérieurs à ces cinq dépôts.

Les inventaires sont revérifiés avant suppression. Une référence ambiguë, une erreur d’accès ou un inventaire incomplet empêche le nettoyage. Jusqu’à cinq versions sont supprimées par dépôt et par passage. Le jeton Actions du propriétaire doit avoir les droits requis sur son paquet. Pour contrôler le résultat sans suppression, exécuter manuellement le workflow de maintenance avec `audit` coché. Une exécution manuelle ne supprime jamais de paquet.

## Faire évoluer l’automatisation

Les changements du code partagé se testent avec `python3 -B -m unittest discover -s .github/actions/contracts` depuis Leaderboard. Conserver les commits référencés des composants partagés lors de la fusion. Après modification de l’action, épingler son nouveau SHA dans les trois workflows réutilisables et les cinq publications stables, puis épingler le SHA des workflows partagés dans les cinq dépôts. Les PR de consommateurs vérifient la mise à jour en mémoire sur leurs vrais projets et leurs commandes Docker.
