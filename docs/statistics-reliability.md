# Fiabilisation des statistiques et des succès

## Publication coordonnée

Les correctifs du lot E décrits ici sont intégrés au code. Pour les versions
actuelles, consulter les projets de contrats propriétaires et `contracts.json`
dans chaque consommateur, selon le [cycle de vie des contrats](contract-lifecycle.md).
Les préversions de lancement et leurs preuves de publication sont conservées dans
l'[archive du lot E](archives/2026-12-30-racine/Lantern-lot-E.md).

Chaque consommateur restaure la version exacte publiée par le projet propriétaire.
Les paquets des branches se construisent indépendamment des solutions applicatives.
Les droits de lecture GitHub Actions doivent couvrir toutes les dépendances déclarées.

La séquence suivante concerne une installation ou un changement coordonné de versions.
Vérifier d'abord les étapes déjà appliquées sur l'environnement. En particulier,
l'activation D01 vers Reward reste une promotion GitOps séparée : voir le
[reste à faire](passation/README.md#travaux-à-traiter-en-priorité).

1. Vérifier les paquets et restaurer chaque solution. Vérifier les définitions de files, dont la liaison D01 vers Reward. Garder la réception de cette liaison suspendue sur les anciennes images.
2. Appliquer les migrations des services. Déployer d’abord le lecteur Leaderboard. Les champs 38 et 39 sont réservés à la lecture historique. Les producteurs émettent les variantes 40 et 41 sur les mêmes routes. D04 vient du contrat de progression publié par Dungeon.
3. Déployer les services coordonnés, vérifier les images et les abonnements, puis activer le routage complet. Vérifier sur une partie les deux confirmations, le passage de porte, un effet, le débit, le portefeuille, le résultat et l’attribution d’XP. Comparer les compteurs après rediffusion.
4. Si un retour arrière est nécessaire, suspendre les nouveaux producteurs et conserver les corps AMQP. Le retour en arrière du schéma refuse les changements d’équipement hors partie et les règles à fenêtre bornée incompatibles avec l’ancienne version. Les compteurs de diagnostic corrigés ne sont pas réincrémentés.

## Portée des corrections

Les événements d’import P10 conservent le niveau observé. Ils ne donnent aucune activité au compte. La migration corrige les compteurs actifs quand le nombre de P10 conservés permet de justifier le total. Un départ inéligible reçu tardivement ne remplace plus un niveau personnel vérifié. Les statistiques d’XP par partie utilisent uniquement les crédits observés.

Le rapprochement de D04 et C05 inclut les combats attendus par D14. Les périodes utilisent leurs dates de contribution. Les fiches contrôlent les héros concernés. Les entrées absentes des deux flux et annoncées par D14 rendent la couverture incomplète. Les simulations sont écartées. Les preuves de combat vérifient le nombre de résolutions, la continuité des PV et les états finaux. Les défis d’absence exigent les preuves du producteur, y compris le nombre attendu d’effets hors combat. Les archives dépourvues de ces informations ne permettent pas de conclure à une absence.

Le temps D13 distingue les versions de politique. La version 2 utilise le début constaté par Combat. D10 exige plusieurs héros vivants et D09 identifie le contact séparément de l’initiateur. Les mesures d’équipement s’appuient sur une capture initiale complète, unique et datée du départ. Le registre conserve le portefeuille et la source métier. Les origines historiques inconnues se trouvent dans `unclassified`.

Les définitions et premières attributions de succès restent immuables. La rareté utilise la version correspondante. Une règle de parties terminées ou gagnées peut exiger `retroactive=false` et une date d’activation explicite. Seules les parties commencées après cette borne et terminées au plus tard au point de consolidation comptent. Les autres métriques conservent le périmètre de carrière. Vérifier les seuils avec les responsables du jeu et examiner les attributions signalées avant toute décision de révocation.

## Contrôles sur une base de recette

Les vues de diagnostic contiennent des identifiants internes. Réserver leur consultation aux opérateurs autorisés. Les contrôles agrégés suivants évitent de les afficher.

```sql
SELECT confirmed, count(*) FROM warehouse_score_coverage GROUP BY confirmed;
SELECT event, complete, count(*) FROM warehouse_detail_checks GROUP BY event, complete;
SELECT coherent, count(*) FROM warehouse_fight_integrity GROUP BY coherent;
SELECT policy_version, count(*) FROM warehouse_activity_runs GROUP BY policy_version;
SELECT achievement_id, rule_version, count(*) FROM warehouse_grants_for_review GROUP BY 1, 2;
```

Les records par type de période, difficulté de partie et type de rencontre sont disponibles dans `warehouse_rank_records`, `warehouse_difficulty_records` et `warehouse_encounter_records`. La vue `warehouse_resource_statistics` réunit soins et mana du combat et de l’exploration. Une publication de profils seule réutilise les preuves si aucune nouvelle acceptation ni action n’a été appliquée. En présence de faits nouveaux, le recalcul des preuves reste global.
