# Rangement de la documentation — 30 décembre 2026

**Rangement effectué.** Les fichiers épars de la racine de `ProjectLantern` ont été
archivés dans Leaderboard et les doublons matériels retirés. Les guides actifs
ont été mis à jour depuis le code local de référence, `dev` à `55f6bc96`.

Point de reprise : [passation de la prochaine équipe](README.md).
Documentation courante : [index](../README.md).
Originaux conservés : [archive datée](../archives/2026-12-30-racine/README.md).
Traçabilité : [manifeste](../archives/2026-12-30-racine/manifest.json).

## Traitement des fichiers racine

L'inventaire initial comptait **20 fichiers** : 12 Markdown, deux JSON, quatre XLSX,
un CSV et un ZIP. Chacun est représenté dans le manifeste par son origine et sa
conservation ou sa suppression vérifiée.

| Ensemble initial | Opération effectuée |
| --- | --- |
| 19 documents hors ZIP | Déplacés dans `docs/archives/2026-12-30-racine/`, avec les mêmes noms. Le catalogue des 330 clés, les deux JSON et le classeur d'audit sont conservés. |
| `lot-e-packages/`, six fichiers | Conservé sous ce même dossier dans l'archive : quatre paquets NuGet, README et empreintes. |
| `Lantern-lot-E-packages.zip` | Supprimé après comparaison exacte de ses six membres avec le dossier extrait. Une seule représentation des paquets est conservée. |
| `.vscode/settings.json` | Conservé comme `workspace/vscode-settings.json` dans l'archive, sans activation dans Leaderboard ; le dossier racine vide a été retiré. |
| `.ruff_cache/` | Cache régénérable supprimé. |

Il y a **26 fichiers archivés** issus de ces déplacements. Les JSON, XLSX, CSV,
paquets et empreintes sont identiques aux originaux. Les Markdown portent une
bannière historique et leurs liens relatifs ont été adaptés. Les références aux
autres dépôts sont épinglées à des révisions Git disponibles lors de l'archivage ;
les contenus ne sont pas présentés comme une nouvelle spécification du code.

Les anciens fichiers du jeu sont également conservés dans cette archive Leaderboard,
conformément à la demande de tout regrouper ici. Les quatre classeurs ont été gardés :
l'absence de formules ne suffisait pas à prouver l'équivalence de toutes leurs feuilles
avec les autres formats. Aucune version n'a été supprimée du registre NuGet.

Les dix dépôts du projet sont restés à leur emplacement. Les répertoires techniques
réservés de l'environnement (`.agents`, `.aws`, `.codex`, `.git`) restent gérés par
l'hôte ; ils ne font pas partie des documents ou doublons à ranger.

## Documentation active corrigée

| Guide | Correction effectuée |
| --- | --- |
| [README](../../README.md) et [index](../README.md) | Parcours de reprise, archives, dépendances GitHub Packages, projection v9, périodes, score confirmé et tests avec les trois services. Le tutoriel d'initialisation du template a rejoint l'historique de maintenance. |
| [Démarrage local](../demarrage-local.md) | MongoDB en replica set, consommateur réel, volumes persistants, identifiants NuGet, distinction entre pile autonome et pile multi-services et paramètres de test. |
| [Configuration](../deployment-configuration.md) | Dépendances réelles, faits SQL et incréments, options de preuves/XP, vérifications périodiques et adresses Player/Reward. |
| [Guide OPS](../ops/README.md) | Droits, migrations, ordre lecteurs/producteurs, promotion D01, contrôles et reprise. Les constats de sources ne sont pas des confirmations de l'état du cluster. |
| [Flux du jeu au classement](../leaderboard-event-flow.md) | Séparation collecte brute / crédit XP / consolidation, sources D04/R18/C05, formule 2, déduplication et écrans actuels du site. |
| [Explorateur](../statistics-explorer.md) | Le site héberge les statistiques et succès ; le jeu y renvoie et conserve l'XP live. Les 18 mesures réservées renvoient au backlog. |
| [Classement de groupe](../group-ranking.md) | Réduction XP de groupe, producteur C05 existant, preuves de boss et enrichissement des départs. |
| [Fondations A](../statistics-foundation.md), [classement B](../statistics-ranking.md), [preuves C](../statistics-advanced.md), [contexte D](../statistics-context.md) | Périmètres historiques identifiés, liens vers v9 et les 100 règles actuelles, preuve de couverture D14 et origine métier des crédits d'or. |
| [Fiabilisation E](../statistics-reliability.md) | Suppression de la consigne de republier les anciennes préversions ; versions renvoyées vers les manifestes, décisions et contrôles de preuve conservés. |
| [Collecte](../collection/README.md), [XP](../collection/progression.md), [package NuGet](../collection/package-nuget.md) | Contrats officiels, champs typés 40/41, archives 38/39, références épinglées et contrôles du paquet actuels. |
| [Cadrage US-COLLECTE](../US-COLLECTE-01-catalogue-evenements.md) | Périmètre initial de 16 événements explicitement historique ; lien vers les 27 routes actuelles. |
| [Décisions techniques](../BACKEND_TECHNICAL_DECISIONS.md) | Correction des deux liens locaux vers les ADR et le vocabulaire. |

Les guides de référence sont entretenus avec le code. Les archives conservent leurs
anciennes versions, statuts et recommandations à titre historique. Les migrations,
registres métier, preuves, attributions et marqueurs d'effacement n'ont pas été modifiés.

## Ce qui reste à faire

Le rangement ne remplace pas les validations fonctionnelles et opérationnelles :

- confirmer ou terminer l'activation coordonnée D01 vers Reward dans GitOps ;
- exécuter une recette intégrée du classement avec les producteurs actuels ;
- vérifier les migrations, répliques, couvertures et anciennes attributions en environnement ;
- qualifier les recalculs sur un volume représentatif ;
- formaliser les conventions produit et suivre les évolutions de contrats ;
- livrer les 18 mesures réservées au lot F.

Les responsables et critères de fin sont dans la [passation](README.md).
Les anciennes annonces de PR encore ouvertes, de 36 succès ou de prototype à
100 XP par donjon ne constituent plus le travail à reprendre.

## Contrôles de conservation

Le manifeste conserve l'empreinte SHA-256 d'origine et celle du fichier archivé.
Il indique les transformations documentaires et la justification du ZIP supprimé.
Les fichiers ont été copiés et vérifiés avant retrait des sources. Les liens locaux
et la présence des destinations ont été contrôlés après rangement.

Les 443 tests .NET sans infrastructure et les vérifications Python mentionnés dans
la passation sont les résultats de l'audit précédent du même code applicatif.
Le présent rangement modifie uniquement la documentation et les artefacts archivés.
Aucun déploiement, accès au cluster ou scénario de production n'a été exécuté.
