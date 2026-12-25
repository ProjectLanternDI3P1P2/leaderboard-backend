# Cycle de vie des contrats NuGet

Combat, Dungeon, Leaderboard, Player et Reward utilisent les mêmes [tâches de préversion](../.github/workflows/_contract-preview.yaml), [tâches de maintenance](../.github/workflows/_contract-maintenance.yaml) et [scripts testés](../.github/actions/contracts). Les deux workflows d’entrée de chaque dépôt ciblent une révision précise de ces tâches. Les autorisations et les paquets restent ceux du dépôt qui appelle le workflow.

## Publier depuis une PR

1. Modifier le projet officiel `<Service>.Contracts` sur une branche interne et ouvrir une PR vers `dev`. Les fichiers suivis sont les sources Protobuf et C#, le projet, les fichiers props et targets. Une PR de fork ou créée par un bot ne publie rien.
2. Consulter le commentaire **Préversion** de GitHub Actions. Il donne le numéro exact, le commit et la ligne NuGet à employer. Le suffixe `pr114.27` signifie PR 114, exécution 27 du workflow du producteur. Les numéros ne sont pas forcément consécutifs pour une même PR. Le prochain numéro majeur vient de la version de référence sur `dev`, conformément à la politique `always-bump-major` de release-please.
3. Après un changement des sources, retrouver la nouvelle référence dans le même commentaire. Une relance, un changement applicatif seul ou un changement de documentation seul ne justifient pas un nouveau paquet. La vérification utilise l’empreinte des sources et le paquet du registre. Les préversions historiques du lot E sont retrouvées par leur tag et leur commit.

La compilation ne reçoit aucun droit d’écriture. Le job de publication contrôle le nom, la version, le dépôt, le commit, les fichiers Protobuf et la présence de la DLL. L’écriture du commentaire est isolée. Les tags explicites `contracts-preview-v<version>` restent disponibles pour une préversion manuelle. Le suffixe `prN.M` est réservé au workflow.

## Consommer une préversion

Pour une fonctionnalité coordonnée, reprendre la référence exacte du commentaire dans la PR du consommateur. Conserver les crochets NuGet et faire correspondre la commande `dotnet pack` du même projet dans `Dockerfile.dev`. À titre d’exemple, un consommateur de Combat peut utiliser la référence suivante.

```xml
<PackageReference Include="Combat.Contracts" Version="[8.0.0-pr114.27]" />
```

Il est aussi possible de faire préparer cette modification par le bot. Dans le dépôt consommateur, lancer **Actions → Update contract dependencies → Run workflow** sur `dev`. Saisir par exemple `Combat.Contracts#114` dans `preview`. La simulation est cochée par défaut. La décocher pour demander une PR vers `dev`. Cette option utilise exclusivement les préversions automatiques de la PR demandée. Le paquet doit déjà être référencé et le consommateur doit avoir le droit **Read** dans **Manage Actions access** du paquet.

Les versions stables ne basculent jamais spontanément vers une préversion. Une fois la référence `prN.M` intégrée à `dev`, le bot propose les nouvelles révisions de la même PR productrice et de la même majeure. Les branches de travail des développeurs ne sont pas modifiées.

## Revenir automatiquement à une version stable

Le circuit de release existant continue de publier les stables depuis les tags de contrats. Les consommateurs vérifient le registre après un push sur `dev` et toutes les deux heures à la minute 17 UTC. Un lancement manuel sans champ `preview` reproduit le même contrôle. Aucun service supplémentaire ni jeton de publication inter-dépôts n’est nécessaire.

| Préversion | Stable recherchée |
|---|---|
| Leaderboard.Contracts 5.1.0-e.3 | 6.0.0 |
| Dungeon.Contracts 13.1.0-e.1 | 14.0.0 |
| Combat.Contracts 7.1.0-e.1 | 8.0.0 |
| Reward.Contracts 12.1.0-e.1 | 13.0.0 |
| Player.Contracts 10.0.0-prN.M, exemple futur | 10.0.0 |

Une préversion automatique `X.0.0-prN.M` cible `X.0.0`. La convention manuelle `X.0.0-preview.N` cible la même stable. Les conventions `X.1.0-e.N` et `X.1.0-preview.N` ciblent la majeure suivante. Les autres étiquettes manuelles ne définissent pas de cible automatique.

Le consommateur vérifie les deux archives NuGet, puis la filiation des commits. Après une réécriture d’historique, les sources du projet doivent être identiques à la version et à la documentation près. Si le contrat a évolué entre la préversion et une stable descendante, le journal le signale et la CI de la PR vérifie l’intégration. Une version absente reste en attente. Une provenance incertaine fait échouer la vérification. Il n’y a pas de saut silencieux vers la majeure suivante.

Le bot ouvre ou actualise une PR par dépendance sur une branche `automation/contracts/…`. Il conserve les alias des projets et retire la surcharge de version dans `Dockerfile.dev` lors du retour en stable. Le `BOT_TOKEN` de release ouvre les PR pour que la CI habituelle démarre. Le bot ne pousse pas sur `dev` ou `main`, ne force pas l’historique et ne fusionne aucune PR. Une PR fermée pour cette référence reste fermée. En cas de divergence ou de fermeture volontaire, réconcilier la référence dans une PR normale.

## Conservation

Le dimanche à 03 h 41 UTC, le propriétaire contrôle ses versions du lot E et ses versions `prN.M`. La préversion et la stable cible doivent avoir au moins 60 jours. Pour une version automatique, la PR productrice doit aussi être fermée depuis 60 jours. Toute mention dans une branche, un tag ou une tête de PR ouverte des cinq dépôts prolonge la conservation, y compris dans les scripts et documents. Le contrôle ne couvre pas les consommateurs extérieurs à ces cinq dépôts.

Les inventaires sont revérifiés avant suppression. Une référence ambiguë, une erreur d’accès ou un inventaire incomplet empêche le nettoyage. Jusqu’à cinq versions sont supprimées par dépôt et par passage. Le jeton Actions du propriétaire doit avoir les droits requis sur son paquet. Pour contrôler le résultat sans suppression, exécuter manuellement le workflow de maintenance avec `audit` coché. Une exécution manuelle ne supprime jamais de paquet.

## Faire évoluer l’automatisation

Les changements du code partagé se testent avec `python3 -B -m unittest discover -s .github/actions/contracts` depuis Leaderboard. Conserver les commits référencés des composants partagés lors de la fusion. Après modification de l’action, épingler son nouveau SHA dans les deux workflows réutilisables, puis épingler le SHA de ces workflows dans les cinq dépôts. Les PR de consommateurs vérifient la mise à jour en mémoire sur leurs vrais projets et leurs commandes Docker.
