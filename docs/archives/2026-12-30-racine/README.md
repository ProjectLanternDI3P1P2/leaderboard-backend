# Archives des documents racine — rangement du 30 décembre 2026

> **Archives historiques des relevés des 15 au 25 décembre 2026.** Les statuts de PR,
> versions, défauts et travaux annoncés dans ces fichiers sont ceux de leurs relevés.
> Ils ne décrivent pas l'état courant et ne constituent pas une procédure à réexécuter.
> Pour reprendre le service, lire la [passation actuelle](../../passation/README.md)
> et l'[index de la documentation active](../../README.md).

Ces documents étaient épars à la racine de `ProjectLantern`. Ils sont conservés ici
pour que la prochaine équipe les reçoive avec Leaderboard, y compris les anciens
exports du jeu. Le [bilan du rangement](../../passation/audit-racine-2026-12-30.md)
explique la sélection et les corrections des guides actifs.

## Contenu conservé

### Spécifications et inventaires initiaux

- [Lantern-statistiques.md](Lantern-statistiques.md)
- [Lantern-statistiques.xlsx](Lantern-statistiques.xlsx)
- [Lantern-inventaire-collecte.md](Lantern-inventaire-collecte.md)
- [Lantern-inventaire-collecte.json](Lantern-inventaire-collecte.json)
- [Lantern-inventaire-collecte.xlsx](Lantern-inventaire-collecte.xlsx)
- [Lantern-plan-action.md](Lantern-plan-action.md)
- [Lantern-plan-action.json](Lantern-plan-action.json)
- [Lantern-plan-action.xlsx](Lantern-plan-action.xlsx)

### Audits et livraisons

- [Lantern-revue-dev.md](Lantern-revue-dev.md)
- [Lantern-audit-rustines-statistiques.md](Lantern-audit-rustines-statistiques.md)
- [Lantern-audit-330-statistiques.xlsx](Lantern-audit-330-statistiques.xlsx)
- [Lantern-lot-E.md](Lantern-lot-E.md)
- [Lantern-preparation-production-statistiques.md](Lantern-preparation-production-statistiques.md)
- [Lantern-publication-contrats-stables.md](Lantern-publication-contrats-stables.md)
- [Lantern-automatisation-contrats.md](Lantern-automatisation-contrats.md)
- [Lantern-production-backends-2026-12-25.md](Lantern-production-backends-2026-12-25.md)

### Ancienne passation et suivi du jeu

- [leaderboard-progression-handoff.md](leaderboard-progression-handoff.md)
- [frontend-game-recap-2026-12-17.md](frontend-game-recap-2026-12-17.md)
- [frontend-game-PR-2026-12-17.csv](frontend-game-PR-2026-12-17.csv)

### Artefacts et configuration de travail

- [Préversions historiques du lot E](lot-e-packages/README.md), quatre paquets NuGet
  et [empreintes de contrôle](lot-e-packages/SHA256SUMS). Ces versions ne remplacent
  pas les dépendances stables des manifestes actuels.
- [Ancienne configuration VS Code de la racine](workspace/vscode-settings.json),
  conservée comme référence, sans l'activer dans le dépôt.

Les 19 fichiers documentaires hors ZIP, les six fichiers du dossier de paquets
et la configuration d'éditeur représentent **26 fichiers archivés**. Les JSON,
XLSX, CSV, paquets et empreintes sont conservés à l'identique. Les Markdown
portent un avertissement historique et leurs liens relatifs ont été adaptés.

Le ZIP `Lantern-lot-E-packages.zip` était une copie des six fichiers de
`lot-e-packages/` : les six contenus ont été comparés octet par octet avant sa
suppression. Une seule représentation de ces paquets est conservée ici.
Le cache régénérable `.ruff_cache/` a été retiré de la racine.

## Sources de vérité actuelles

| Besoin | Référence |
| --- | --- |
| Fonctionnement et priorités | [Passation](../../passation/README.md) |
| Clés exposées et unités | [Catalogue embarqué](../../../Leaderboard.Infrastructure/Statistics/Catalogue.json) |
| Règles des succès | [Catalogue héros](../../../Leaderboard.Infrastructure/Migrations/Hybrid/HeroCatalogue.sql), [catalogue compte](../../../Leaderboard.Infrastructure/Migrations/Hybrid/PlayerCatalogue.sql) |
| Versions à restaurer | [contracts.json](../../../contracts.json) et projets propriétaires |
| Démarrage et exploitation | [Démarrage local](../../demarrage-local.md), [configuration](../../deployment-configuration.md), [OPS](../../ops/README.md) |

Le catalogue métier initial des 330 clés et les deux JSON restent utiles pour
expliquer les définitions et dépendances. Les 18 mesures réservées sont reprises
dans la passation. Les 36 succès du plan initial sont des exemples historiques ;
le catalogue courant contient 100 règles actives.

## Traçabilité

Le [manifeste](manifest.json) donne pour chaque fichier son emplacement d'origine,
sa destination, son empreinte avant rangement et celle de la copie conservée.
Il recense également la suppression du ZIP doublon et ses fichiers équivalents.

Les liens Markdown vers Leaderboard restent locaux. Ceux vers les autres dépôts
ont été épinglés à des révisions Git disponibles lors de l'archivage ; un chemin
retiré du code courant utilise la révision historique disponible. Les liens web
préexistants ne sont pas réécrits. Les champs et sources des JSON ainsi que les
liens des XLSX restent des données historiques inchangées.
