# Lantern · Lot E de fiabilisation des statistiques

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `Lantern-lot-E.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../passation/README.md) pour reprendre le service.

Le lot E corrige les données produites et les vérifications utilisées par le classement et les succès. Les huit PR ont été fusionnées, sept dans `dev` et GitOps dans `main`. Les fusions administrateur ont conservé l’historique des commits et les règles de protection. Aucune version stable de contrat n’a été publiée lors des fusions.

## Ce que les chiffres permettent de dire

Le [catalogue](Lantern-statistiques.md) compte 330 statistiques. L’[audit après le lot D](Lantern-audit-rustines-statistiques.md) reliait 312 clés à une source ou à un calcul. Ce décompte ne mesure ni les données effectivement reçues ni la justesse de chaque résultat en jeu. Les tests du lot E valident les contrats, les cas de calcul couverts et les écrans. La recette intégrée doit encore confirmer les valeurs publiées sur de vraies parties.

Les 18 autres mesures dépendent du lot F. Elles concernent les malus (226), les pièges (250–251), le marché (294–297 et 300), les échanges (298–299) et les clans (315–322). Le [classeur de référence](Lantern-audit-330-statistiques.xlsx) reprend le détail initial des 330 clés et des 36 succès.

## Correctifs par dépôt

| PR | Écart constaté | Comportement intégré |
|---|---|---|
| [Leaderboard #94](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/94) | Extensions Protobuf locales, fonction SQL modifiée par remplacement de texte, score parfois déclaré complet malgré des combats manquants | Contrats officiels, fonctions SQL versionnées, rapprochement D14/D04/C05, contrôles des PV et des effets. Les observations P10 de reprise ne simulent plus de l’activité. Les parties sans crédit observé ne valent plus zéro XP par défaut. |
| [Player #146](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/146) | Identifiant de classe reconstitué, rang par défaut confondu avec le dernier rang, ticket de matchmaking abandonné lors d’une suppression | Code de classe réel, disponibilité du rang enregistrée, P11 clôturé une fois sans nom ni motif privé, identifiant du propriétaire vérifié pour Reward. |
| [Dungeon #168](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/168) | Inventaire dépendant de la recharge, contact et initiateur confondus, temps approximatif, bilan incomplet | Ouverture et fermeture par RPC avec reprise D01/D02. D04 décrit les vaincus et les ressources finales. D09 distingue le contact, D10 les héros vivants et D13 le début constaté par Combat. D14 référence le bilan terminal et les effets attendus. |
| [Combat #114](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/114) | Événements de combat incomplets, bestiaire incluant des ennemis inaccessibles | Contrôle indépendant des résolutions et variations de ressources, version des compétences et du bestiaire, exclusion des rôles inaccessibles et découpage des messages volumineux. |
| [Reward #120](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/120) | Session d’inventaire liée aux fioles, distribution de butin non garantie, gains sans origine exploitable | Capture R08 au départ indépendante de R15. Décision de butin par ennemi vaincu selon les tables du jeu, avec contrôle du rejeu. R11 distingue l’origine et le portefeuille. Aucun nouveau gain d’or forfaitaire. |
| [Jeu #193](https://github.com/ProjectLanternDI3P1P2/frontend-game/pull/193) | Classement difficile à parcourir, données de carrière et de période mélangées, configuration locale partielle | Recherche, filtres, pagination, tri, rafraîchissement, libellés français et anglais. Compose utilise les projets propriétaires et active la collecte locale. |
| [Site #71](https://github.com/ProjectLanternDI3P1P2/frontend-public/pull/71) | Profil lié par identifiant interne, groupe inconnu affiché comme solo, NG+ estimé | Références publiques, NG+ et taille de groupe inconnus signalés, affichage distinct des périodes et des versions de succès, actualisation à 30 secondes. |
| [GitOps #286](https://github.com/ProjectLanternDI3P1P2/platform-gitops/pull/286) | Images anciennes et risque de rejet à l’activation du routage D01 | Précontrôle des images et des files, contrôle du retard, liaison supplémentaire D01 vers Reward réservée à une promotion coordonnée. |

## Contrats et archives

Les [quatre préversions publiées](lot-e-packages/README.md) sont disponibles dans [l’archive contrôlée](lot-e-packages/README.md) avec leurs empreintes. Les paquets NuGet sont construits depuis les projets propriétaires et contiennent les DLL générées et les sources Protobuf. Player.Contracts reste en 9.0.0.

| Contrat | Version | Publication |
|---|---|---|
| Leaderboard.Contracts | 5.1.0-e.3 | [Contrôle et publication](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/actions/runs/51617041292) |
| Dungeon.Contracts | 13.1.0-e.1 | [Contrôle et publication](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/actions/runs/51617045159) |
| Reward.Contracts | 12.1.0-e.1 | [Contrôle et publication](https://github.com/ProjectLanternDI3P1P2/reward-backend/actions/runs/51617050003) |
| Combat.Contracts | 7.1.0-e.1 | [Contrôle et publication](https://github.com/ProjectLanternDI3P1P2/combat-backend/actions/runs/51617054391) |

Les nouvelles publications utilisent les champs 40 et 41 de `GameEventEnvelope`, avec 25 variantes de détail et six de contexte. Les champs 38 et 39 restent lisibles pour les archives. Le JSONB reste le format de stockage des lignes concernées. Les effets R07 et R09 utilisent des centièmes entiers pour respecter la précision monétaire et numérique de la base. Les messages du circuit de progression D04 utilisent les classes générées par Dungeon.

Une application indépendante a restauré les quatre versions dans un cache vierge. Les 20 sources Protobuf correspondent aux fichiers propriétaires. Un contrôle sur 28 messages de référence de sept routes et 16 types d’événements a comparé 1 802 enregistrements avant et après conversion. Les dates ont été comparées à instant égal, indépendamment du format. Aucun écart sémantique sur cet échantillon. La taille cumulée passe de 811 451 à 309 714 octets. L’échantillon ne constitue pas un rejeu du lac de production.

## Préversions et retour automatique en stable

Les cinq entrées GitHub Actions appellent les mêmes workflows et la même action à des révisions épinglées. Le [guide de fonctionnement](../../contract-lifecycle.md) détaille les conventions de versions, les autorisations et le nettoyage. Les commits de l’action `0c09745` et des workflows `6c78ba6` sont présents dans l’historique de `dev` de Leaderboard.

| Produit | Préversion reconnue par la CI | Stable attendue | Dépôts à mettre à jour |
|---|---|---|---|
| Leaderboard | [5.1.0-e.3](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/94#issuecomment-8039275074) | 6.0.0 | Combat, Dungeon, Player, Reward |
| Dungeon | [13.1.0-e.1](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/168#issuecomment-8039263758) | 14.0.0 | Combat, Leaderboard, Player, Reward |
| Reward | [12.1.0-e.1](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/120#issuecomment-8039258295) | 13.0.0 | Combat, Dungeon, Leaderboard, Player |
| Combat | [7.1.0-e.1](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/114#issuecomment-8039255136) | 8.0.0 | Dungeon |
| Player | Contrat inchangé en 9.0.0 | Aucune promotion pour ce lot | Aucun |

Une PR interne vers `dev` modifiant les sources d’un contrat reçoit une version `X.0.0-prN.M` dans un commentaire maintenu à jour. Pour commencer à suivre une autre PR, utiliser sa référence explicite dans la branche de travail ou lancer **Update contract dependencies** sur `dev` avec le nom du paquet et le numéro de PR. Le choix initial d’une préversion reste explicite.

Après intégration des workflows sur `dev`, chaque push sur cette branche et une vérification toutes les deux heures recherchent les versions compatibles. Dès publication et validation de la stable issue de la release du producteur, le bot propose une PR par dépendance et par dépôt consommateur. Les 13 changements attendus peuvent donc donner lieu à 13 PR. Les PR de promotion mettent à jour les projets et les commandes de construction locales. Elles restent soumises aux revues et à la CI. Les services qui tournent ne changent qu’après livraison normale.

Les contrôles ont inclus 80 tests du mécanisme dans chacun des cinq dépôts. Les essais locaux en clones isolés ont construit cinq préversions de test, vérifié la réutilisation des mêmes paquets à la relance et simulé les quatre prochaines stables avec les véritables projets propriétaires. Les 13 changements sont passés et les cinq solutions ont compilé sans erreur ni avertissement. Aucune version stable n’a été publiée pour ces essais. L’ouverture des PR de promotion en conditions réelles reste à observer après la première publication stable.

Le nettoyage hebdomadaire attend au moins 60 jours, vérifie les usages dans les cinq dépôts et conserve les versions en cas de doute. Les tests de suppression ont utilisé des données simulées. Aucun paquet du registre n’a été supprimé. Les usages externes à ces cinq dépôts ne sont pas inventoriés.

## Cas de concurrence et de reprise

| Cas | Décision |
|---|---|
| Abandon et résolution de combat presque simultanés | La première opération enregistrée sous verrou par Dungeon fait foi. Une confirmation déjà acceptée reste livrable après la clôture. Un résultat présenté pour la première fois après clôture ne rouvre pas la partie, même si sa date annoncée est antérieure. |
| Victoire simulée | Dungeon n’atteste aucun butin. Reward valide et acquitte le message sans XP, butin ou R18. Combat ne crée aucune attente ni publication de victoire compétitive C05. Un message invalide reste rejeté. |
| Combat historique sans indication de simulation | Le traitement historique de l’XP est conservé. Aucun tirage supplémentaire de butin n’est déclenché. |
| D04 et RPC historique pour le même ennemi | Une décision partagée par partie et élément protège le tirage. Un refus de butin ennemi faute de place reste acquis pour cet ennemi, même si le sac est vidé ensuite. Ce comportement est distinct de la récupération d’un coffre. |
| Complément d’un combat ancien par un effet au format typé | Les tests d’intégration rejouent un lot historique avec une confirmation typée tardive. Le succès exige toujours tous les effets attendus. Le portefeuille est également relu avec chacun des deux formats. |

## Contrôles des huit PR

GitHub a validé les huit révisions ci-dessous. Sur les cinq backends, 59 contrôles ont réussi et deux étapes de Player ont été ignorées, la publication et le commentaire de préversion. Le contrat de Player n’a pas changé. Le jeu, le site et GitOps ajoutent 19 contrôles réussis. GitOps a été revérifié après intégration des promotions d’images de Combat, Dungeon et Reward. La compilation de Combat a été vérifiée après ajout du droit de lecture sur Reward.Contracts. Les cinq solutions ont été restaurées et compilées avec la configuration NuGet habituelle. Les empreintes des préversions du cache standard correspondent à l’archive.

| Dépôt | Base | Révision testée | Contrôles réussis |
|---|---|---|---:|
| frontend-public | `dev` · `78270c5` | [`f949bcf`](https://github.com/ProjectLanternDI3P1P2/frontend-public/commit/f949bcf0dee6a3efd203458341e1f317927b85e8) | 6 |
| frontend-game | `dev` · `0b94161` | [`01142a4`](https://github.com/ProjectLanternDI3P1P2/frontend-game/commit/01142a48df02e81d686681fd533fe21c0d8b3250) | 10 |
| platform-gitops | `main` · `502b12e` | [`292d053`](https://github.com/ProjectLanternDI3P1P2/platform-gitops/commit/292d053f3bc5c515c1987ef3c753a402b392e031) | 3 |
| combat-backend | `dev` · `9ba9dd7` | [`890151f`](https://github.com/ProjectLanternDI3P1P2/combat-backend/commit/890151fd468522a8683ff3a56054e5f60b16e1f0) | 13 |
| reward-backend | `dev` · `14c683b` | [`e644a25`](https://github.com/ProjectLanternDI3P1P2/reward-backend/commit/e644a2523338206e348f4786fb430085e71515e9) | 12 |
| dungeon-backend | `dev` · `a645e7f` | [`e0ef1ed`](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/commit/e0ef1ede84350f2d1036f02ff6f776eaf108926f) | 12 |
| player-backend | `dev` · `86c2126` | [`a0384ca`](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/a0384ca38869df9c9b2a3d791bfc9a982829deee) | 10 et 2 ignorés |
| leaderboard-backend | `dev` · `326af71` | [`98544ed`](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/98544ed91668d324803ef7d5c6b4018716410b84) | 12 |

Le contrôle SonarCloud de Leaderboard a importé le rapport de couverture des 80 tests Python. Sur le runner GitHub, les quatre scripts de l’action ont couvert leurs 704 lignes exécutables et leurs 278 branches. La mesure porte sur les scripts, hors code des tests. Les services GitHub sont simulés dans les tests qui écrivent sur le registre ou ouvrent des PR. Les exécutions réelles du lot E ont confirmé la lecture du registre et les commentaires sur les quatre PR productrices.

## Vérification de la maintenance après fusion

Lors du premier passage sur `dev`, GitHub a rejeté le workflow avant le démarrage des tâches. La [validation de Player](https://github.com/ProjectLanternDI3P1P2/player-backend/actions/runs/51627554446) indiquait que le nettoyage exigeait une permission d’écriture sur les paquets. GitHub vérifie les deux tâches du workflow partagé avant d’évaluer leurs conditions.

Cinq PR correctives ont été fusionnées après 51 contrôles réussis. L’appelant déclare les permissions requises par le workflow partagé. La tâche de synchronisation reste limitée à la lecture des paquets. Sur les cinq branches `dev`, la synchronisation a réussi et le nettoyage a été ignoré comme prévu. La publication d’une future version stable reste nécessaire pour observer la création automatique des PR de promotion.

| Dépôt | Correctif | Révision de `dev` | Synchronisation GitHub |
|---|---|---|---|
| player-backend | [#147](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/147) | [`252c5e8`](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/252c5e84c1aea8f40bd13855d4a0e9bfd8a0224f) | [Réussie](https://github.com/ProjectLanternDI3P1P2/player-backend/actions/runs/51628616469) |
| leaderboard-backend | [#96](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/96) | [`ad5cf78`](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/ad5cf78207180129c6dd4dc4f046b09ef3a6c6e7) | [Réussie](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/actions/runs/51628880324) |
| combat-backend | [#115](https://github.com/ProjectLanternDI3P1P2/combat-backend/pull/115) | [`32bd471`](https://github.com/ProjectLanternDI3P1P2/combat-backend/commit/32bd4712b21925a3c4d278282b4dcc4ecb927bfe) | [Réussie](https://github.com/ProjectLanternDI3P1P2/combat-backend/actions/runs/51628889056) |
| dungeon-backend | [#169](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/pull/169) | [`03f60b5`](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/commit/03f60b59d71b320bc3903958a72cb740fc3e236f) | [Réussie](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/actions/runs/51628903641) |
| reward-backend | [#121](https://github.com/ProjectLanternDI3P1P2/reward-backend/pull/121) | [`97d81b1`](https://github.com/ProjectLanternDI3P1P2/reward-backend/commit/97d81b1cd92d274b53569e9cb4840b08091564b1) | [Réussie](https://github.com/ProjectLanternDI3P1P2/reward-backend/actions/runs/51628844405) |

## Renommage des héros, hors lot E

[Player #145](https://github.com/ProjectLanternDI3P1P2/player-backend/pull/145) reste ouverte. Le changement de nom conserve l’identifiant du héros et son propriétaire. Les membres du salon reçoivent le nouvel affichage par SignalR après validation de la transaction. La réponse du profil de classement reflète le nouveau nom. Le renommage ne crée aucun événement de jeu et ne transmet aucun nom au datalake.

[Leaderboard #95](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/95) reste ouverte. Le contrôle périodique des profils détecte un changement du seul nom du héros. Le test d’intégration vérifie que le classement devient consultable sous le nouveau nom, que l’ancien disparaît de la recherche et que le rang et l’XP sont conservés sans nouvelle partie. Un contrôle ultérieur ne redéclenche pas de publication.

Sur le contenu combiné avec le lot E, 452 tests Player et 566 tests Leaderboard ont réussi. Les deux tests de charge optionnels de Leaderboard n’ont pas été lancés pour le renommage. Ces résultats sont distincts du bilan initial ci-dessous.

Après la synchronisation finale avec les correctifs CI, GitHub a validé 10 contrôles sur [Player `0be9aca`](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/0be9acade8fe2c96fd480bc43eb21f81ceb5d52c) et 10 sur [Leaderboard `5d36eae`](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5d36eaee7411d9bc292c876ee5b9a9981914f03b). La publication d’une préversion et le commentaire associé ont été ignorés dans chaque dépôt car aucun contrat ne change. Les deux PR attendent une revue, sans fusion automatique.

## Vérifications locales du lot E

| Dépôt | Tests réussis | Contrôles complémentaires |
|---|---:|---|
| Leaderboard | 567 | PostgreSQL, réplica MongoDB authentifié, RabbitMQ, migrations, reprise, non-régression des calculs et contrôle de charge réduit |
| Combat | 374 | Commande de migration de production exécutée deux fois sur une base vide, 14 migrations appliquées et neuf tables applicatives vides |
| Dungeon | 1 926 | Résolution gRPC avant et après abandon, PostgreSQL, RabbitMQ |
| Reward | 509 | Dont 47 cas ciblés sur les confirmations, les simulations, les tirages et les rejouages |
| Player | 441 | PostgreSQL, RabbitMQ, clôture du matchmaking lors d’une suppression et contrôle du modèle |
| Jeu | 711 | Vitest, typage, lint, compilation Nuxt et configuration Compose |
| Site | 137 | Vitest, typage, lint, compilation Nuxt et rendu côté serveur |
| GitOps | 28 | 25 tests sur la collecte, trois tests de migration et 30 rendus Kustomize supplémentaires |
| Cycle de vie des contrats | 80 | Suite commune exécutée sur les cinq dépôts et comptée une seule fois |
| **Total** | **4 773** | Chaque suite est comptée une seule fois. Les exécutions de publication et les parcours GitHub ne sont pas inclus dans le total. |

Le conteneur temporaire MongoDB 8 s’est arrêté avec le code 139 pendant certaines passes répétées. La dernière suite Leaderboard est passée en série avec une base neuve. La cause de l’arrêt du processus MongoDB n’a pas été établie. Les cinq suites .NET finales comptent 3 817 tests réussis sans test ignoré.

## Décisions et limites

- **Historique.** Les absences de données anciennes ne peuvent pas prouver une absence de dégâts ou d’objets utilisés. La reprise des compteurs P10 ne corrige automatiquement que les écarts explicables par les faits conservés. Une preuve absente ou contradictoire doit rester visible.
- **Succès.** La rareté utilise la version de règle. Les premières attributions restent conservées. La vue `warehouse_grants_for_review` identifie les cas à arbitrer. Les seuils des 36 règles et toute politique de révocation nécessitent une validation métier. La non-rétroactivité est disponible pour les parties terminées et gagnées avec une date explicite.
- **Disponibilité.** Un percentile sans rang vérifié ne distingue pas un héros non classé d’une indisponibilité du service. L’historique sans horodatage de départ effectif reste limité à la date disponible. Le profil n’expose qu’une sélection des mesures. Les panneaux actualisés séparément peuvent observer deux publications successives.
- **Confidentialité.** L’identifiant du propriétaire connecté est représenté par `me` dans le classement. Les autres identifiants de compte restent masqués. Les faits bruts, les vues opérateur et les écritures privées conservent les identifiants nécessaires au rapprochement et exigent un accès restreint.
- **Charge.** Une publication de profils seule réutilise les preuves disponibles. En présence de nouveaux faits, les calculs de preuve restent globaux. Le découpage des messages limite la taille envoyée, sans plafonner toute la mémoire mobilisée à la clôture.
- **Catalogues.** Les rôles du bestiaire doivent suivre les évolutions du générateur Dungeon. Un nouveau chemin d’obtention ou de distribution doit être décrit dans le catalogue et vérifié en jeu avant de compter pour un succès.
- **Versions intermédiaires.** Les migrations `CombatReliability` et `RewardReliability` ont évolué pendant la revue. Pour une base d’essai ayant déjà appliqué une version provisoire, vérifier le schéma obtenu ou rejouer les migrations sur une base de recette neuve. Les preuves Combat historiques déjà en attente restent conservées. Le RPC historique sans identifiant de combat garde sa clé d’origine et peut refuser un identifiant d’ennemi réutilisé dans une autre partie.

## Recette et mise en service

1. Vérifier la restauration du registre depuis les cinq dépôts et les migrations sur une copie de recette. Avant toute promotion stable, coordonner les versions à épingler dans les consommateurs.
2. Déployer la lecture des nouvelles variantes dans Leaderboard avant d’activer les producteurs. Vérifier les catalogues, le provisionnement RabbitMQ et les images avec la [procédure GitOps](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/f1f112944b986ee7e17c7928f05a797749ea601e/observability/statistics/README.md). Les images actuellement référencées sont antérieures au lot E.
3. Vérifier les échanges de démarrage et de clôture de deux parties successives. Rejouer les cas de recharge en échec, inventaire plein, objet consommé, victoire, défaite, simulation, déconnexion et abandon. Contrôler D04, R18 et C05, puis les données publiées dans le classement, le portefeuille privé et les succès.
4. Rediffuser les messages et inverser leur ordre d’arrivée. Vérifier l’unicité du crédit et du butin, les rejets et la cohérence des bilans avec les [requêtes de diagnostic](../../statistics-reliability.md). Tester le manque d’une confirmation et le manque simultané des deux confirmations.
5. Activer la liaison D01 de production uniquement lorsque toutes les répliques savent la traiter. Garder les corps de messages en cas de retour arrière. Les migrations peuvent refuser de revenir à un schéma qui perdrait des données.
