# Documentation de Leaderboard et Progression

Les guides ci-dessous sont le parcours de reprise du service. L'état du code de
référence et les limites des vérifications sont datés du 30 décembre 2026 dans la
[passation](passation/README.md). Les versions exactes restent dans les manifestes
et les sources propriétaires ; les comptes rendus de livraison sont archivés.

## Parcours de la prochaine équipe

| Étape | Document |
| --- | --- |
| Comprendre le périmètre et les priorités | [Passation et reste à faire](passation/README.md) |
| Installer les accès et démarrer | [Démarrage local](demarrage-local.md) |
| Comprendre les trois circuits | [Du jeu au classement](leaderboard-event-flow.md) |
| Utiliser les API de statistiques et succès | [Explorateur](statistics-explorer.md), [classement de groupe](group-ranking.md), [rang gRPC](rank-grpc.md) |
| Modifier les événements ou les dépendances | [Collecte](collection/README.md), [Progression et XP](collection/progression.md), [cycle des contrats](contract-lifecycle.md) |
| Configurer et livrer | [Configuration](deployment-configuration.md), [guide OPS](ops/README.md), [journaux](container-logging.md) |
| Vérifier le service | [Stratégie de test](BACKEND_TESTING_STRATEGY.md), [banc de collecte](../scripts/collection/README.md), tests du dépôt |

## Calculs et preuves

Les fiches de lots expliquent l'introduction et le fonctionnement des projections.
Leur séquence de migrations décrit une évolution : sur une installation actuelle,
appliquer l'historique complet et vérifier l'état de l'environnement avant de
réexécuter une ancienne procédure de mise en service.

- [Fondations et faits SQL — lot A](statistics-foundation.md).
- [Score, périodes et attribution — lot B](statistics-ranking.md).
- [Combat, exploration et inventaire — lot C](statistics-advanced.md).
- [Sessions, collections et économie — lot D](statistics-context.md).
- [Fiabilisation des preuves — lot E](statistics-reliability.md).

Le [catalogue embarqué](../Leaderboard.Infrastructure/Statistics/Catalogue.json)
et les [requêtes SQL](../Leaderboard.Infrastructure/Statistics/Queries) définissent
les 312 clés exposées. Les 18 mesures réservées sont détaillées dans la passation.
Les définitions métier initiales des 330 clés sont conservées en
[archive datée](archives/2026-12-30-racine/Lantern-statistiques.md) ; leurs anciens
statuts et exemples de succès ne sont pas le catalogue actif.

## Décisions et conventions

- [Vocabulaire](../CONTEXT.md), [décisions techniques](BACKEND_TECHNICAL_DECISIONS.md),
  [conventions de code](BACKEND_CODING_GUIDELINES.md), [nommage](BACKEND_NAMING_CONVENTIONS.md).
- [ADR](adr) : conserver le contexte, la date et le statut des décisions.
- [Règles Git et livraison](GIT_RULES.md).

## Archives et preuves datées

Les [anciens fichiers de la racine](archives/2026-12-30-racine/README.md) sont regroupés
avec un index et un manifeste de contrôle. Ils conservent leur contexte historique.
Le [bilan du rangement](passation/audit-racine-2026-12-30.md) décrit les déplacements
et suppressions effectués.

L'[historique d'implémentation](historique-implementation), les recettes US et les
rapports de charge sont des preuves de leurs révisions respectives. Ils complètent
les tests actuels sans certifier à eux seuls la couverture de production.
