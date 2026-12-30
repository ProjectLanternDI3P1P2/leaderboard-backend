# Lantern · Préparation à la mise en production des statistiques et succès

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `Lantern-preparation-production-statistiques.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../passation/README.md) pour reprendre le service.

> **Mise à jour du 25 décembre 2026.** Après la vérification décrite ci-dessous, les quatre contrats stables ont été publiés et les 13 PR de dépendances ont été intégrées aux cinq branches `dev`. Le [compte rendu de publication](Lantern-publication-contrats-stables.md) contient les versions vérifiées et les liens vers les fusions. Le report des références sur `main` et les versions applicatives restent à faire.

## Décision

Les trois PR de restitution sont intégrées à `dev`. Le catalogue comprend 312 statistiques dans 17 familles et 100 succès actifs. Un héros de classe connue a 36 objectifs communs et 8 propres à sa classe. Les 40 objectifs de compte sont partagés entre les héros. Les 18 mesures réservées du plan initial de 330 restent hors périmètre.

**Code intégré. La mise en service complète doit attendre les nouvelles versions.** Les cinq images backend référencées dans GitOps correspondent à des sources antérieures aux contrats du lot E. Le site et le jeu référencés ne contiennent pas le journal hybride. La liaison de début de donjon vers Rewards reste volontairement inactive. Aucun déploiement, tag, paquet stable ni changement de configuration de production n’a été effectué pendant la vérification.

## Révisions examinées

Les trois PR initiales ont été fusionnées par dérogation à la revue, aux commits testés, sans modifier les protections. Les 26 contrôles exécutés ont réussi. Les deux étapes de publication et de commentaire de préversion n’étaient pas nécessaires. Le contenu de chaque commit de fusion est identique à celui de la PR correspondante.

| Service | Version ciblée par GitOps | Révision dev contrôlée | Migration supplémentaire |
| --- | --- | --- | --- |
| [Leaderboard #97](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/pull/97) | v2.8.0 | `4a324c6` | `StatisticsReliability`, `HybridAchievements` |
| Player | v1.16.0 | `f11c558` | `PersistRankAvailability` |
| Rewards | v1.12.0 | `97d81b1` | `RewardReliability` |
| Combat | v1.11.0 | `32bd471` | `CombatReliability` |
| Dungeon | v2.19.0 | `03f60b5` | `VerifyRunEvidence` |
| [Site #72](https://github.com/ProjectLanternDI3P1P2/frontend-public/pull/72) | v0.8.0 | `a9f365d` | Aucune |
| [Jeu #194](https://github.com/ProjectLanternDI3P1P2/frontend-game/pull/194) | v0.20.0 | `6953754` | Aucune |

Le correctif complémentaire [Site #73](https://github.com/ProjectLanternDI3P1P2/frontend-public/pull/73) a été fusionné après ses six contrôles verts, avec la dérogation de revue autorisée. Il complète la fusion initiale `93de0ae` du site. Les quatre PR cumulent 32 contrôles exécutés avec succès.

Les sept branches applicatives incluent leur `main` et correspondent à leurs références GitHub. Les deux dépôts modèles sont synchronisés sur `dev`. La référence de plateforme est [platform-gitops main e9e76ae](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/f1f112944b986ee7e17c7928f05a797749ea601e/observability/statistics/README.md). La version réellement active de chaque réplique reste à contrôler dans Argo CD.

## Vérifications réalisées

- **PostgreSQL 18.6.** Les binaires compilés à partir des cinq tags GitOps ont installé leurs schémas dans une base de test commune avec cinq rôles applicatifs distincts. Les cinq binaires de `dev` ont appliqué les six migrations avec `--migrate`, puis répété la commande sans changement d’historique.
- **Conservation des données.** Dans le schéma historique Leaderboard, 600 héros fictifs répartis entre 200 comptes ont reçu 800 succès. Après migration et deux publications, les 800 lignes initiales sont identiques. Les 200 premières attributions de compte restent également identiques au rejeu. Les 26 400 évaluations de héros et 8 000 évaluations de compte correspondent à 44 et 40 règles par titulaire. Les dénominateurs contrôlés sont 600 pour un objectif commun, 200 pour un objectif de mage et 200 pour un objectif de compte.
- **Plateforme.** Les 25 tests de collecte et de topologie et les 3 tests des migrations et de la promotion passent. Les 30 rendus Kustomize passent avec kubectl v1.31.0. Les chemins privés sont couverts par le middleware d’authentification existant. Le classement public a répondu en HTTP 200 avec du JSON. Ce test n’établit pas l’état des routes privées.
- **Contrats.** Les quatre paquets candidats ont été construits localement depuis les vrais projets Protobuf de `dev`. L’action de synchronisation a été appliquée sur des copies temporaires, puis les cinq solutions ont compilé en Release sans avertissement avec un cache isolé. Aucun paquet n’a été envoyé au registre pendant cette simulation. Les workflows de publication et de synchronisation permettent de suivre les versions. Le jeton de lecture utilisé pour le contrôle a reçu un refus HTTP 403 pour l’inventaire direct de GitHub Packages. Les versions cibles sont déduites des workflows et des manifestes de publication.
- **Tests avec les versions stables simulées.** 3 841 tests .NET ont réussi, dont 580 dans Leaderboard, 452 dans Player, 509 dans Rewards, 374 dans Combat et 1 926 dans Dungeon. Les deux tests optionnels de charge et de capacité de Leaderboard n’ont pas été lancés. Les 20 sources Protobuf des quatre paquets correspondent aux sources des dépôts. Les 80 tests de l’automatisation des contrats ont réussi.
- **Première connexion.** Le site pouvait demander les succès avant la création du profil Player. Le cas a été reproduit dans Chromium avec une création de profil simulée. La [PR du site #73](https://github.com/ProjectLanternDI3P1P2/frontend-public/pull/73) attend alors la confirmation de Player avant un unique nouvel essai. Les comptes existants continuent de charger les deux lectures en parallèle. Les 191 tests du site passent. Sur le site compilé, Chromium confirme le chargement automatique des 40 objectifs à 390 et 1 280 px. La vérification avec les réponses HTTP de recette retrouve les 44 objectifs personnels et les 312 statistiques sur les 17 familles.

GitHub signale aussi des alertes de dépendances sur la branche par défaut du site. L’analyse d’image Harbor reste à obtenir pour chaque véritable version de production.

Les tests locaux utilisent des jeux de données fictifs. L’absence de contexte Kubernetes configuré empêche de confirmer les pods, empreintes actives, sauvegardes, droits opérateur et files réelles. Le temps de migration sur la volumétrie de production n’a pas été mesuré.

## Ordre de publication recommandé

### 1. Publier les contrats indépendamment des applications

Promouvoir sur `main` les sources des contrats modifiés en conservant l’historique. Dans les PR créées par Release Please, publier les contrats avant les versions applicatives. Les tags d’applications déclenchent la construction et la promotion automatisée des images. Ne pas les créer tous simultanément.

| Contrat | Version de développement | Stable attendue | Consommateurs à mettre à jour |
| --- | --- | --- | --- |
| Leaderboard.Contracts | 5.1.0-e.3 | 6.0.0 | Combat, Dungeon, Player, Reward |
| Dungeon.Contracts | 13.1.0-e.1 | 14.0.0 | Combat, Leaderboard, Player, Reward |
| Reward.Contracts | 12.1.0-e.1 | 13.0.0 | Combat, Dungeon, Leaderboard, Player |
| Combat.Contracts | 7.1.0-e.1 | 8.0.0 | Dungeon |
| Player.Contracts | 9.0.0 | 9.0.0 | Inchangé |

Le [workflow de synchronisation](../../contract-lifecycle.md) surveille les stables après une mise à jour de `dev` et toutes les deux heures. Il ouvre les PR de dépendances. Vérifier les 13 changements de référence et les commandes de packaging associées, puis intégrer les PR vérifiées et reporter les références stables sur `main`. Contrôler que les images candidates utilisent bien les versions publiées.

### 2. Sécuriser la transition en production

1. Vérifier les sauvegardes restaurables de PostgreSQL et de MongoDB, les files et les rejets RabbitMQ. Prévoir une fenêtre sans nouveaux départs de partie et laisser finir les parties en cours. Conserver les messages en attente.
2. Promouvoir **Leaderboard** en premier, par synchronisation Argo CD complète. Contrôler le Job `PreSync` de la même image que l’API, limité à 600 secondes. Attendre la disparition de toutes les anciennes répliques avant d’émettre les champs Protobuf 40 et 41.
3. Planifier une reconstruction complète depuis MongoDB avec le rôle `operator` via `POST /api/leaderboard/v1/warehouse/rebuilds`. Suivre `GET /api/leaderboard/v1/warehouse/rebuilds/{id}` jusqu’à `Completed`. La migration seule ne publie pas les nouveaux compteurs. Une reconstruction complète permet également de retraiter les anciennes suppressions de compte. Ne pas relancer à l’aveugle si une demande est déjà en cours. Vérifier la fraîcheur de `asOf`.
4. Promouvoir **Player**, puis **Rewards**, **Combat** et **Dungeon**. Attendre entre chaque service le succès de la migration et le remplacement des répliques. Vérifier que les anciennes variantes 38 et 39 restent lisibles et que les variantes 40 et 41 sont collectées.
5. Avec les images candidates locales par empreinte et les tags des cinq dépôts, exécuter `python3 -B observability/statistics/verify_images.py --sources ..` depuis `platform-gitops`. Le contrôle actuel bloque sur les cinq anciennes versions. Ne créer la référence de compatibilité et ne promouvoir la liaison D01 vers Rewards qu’après succès, dans le changement GitOps séparé prévu par le [guide de collecte](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/f1f112944b986ee7e17c7928f05a797749ea601e/observability/statistics/README.md).
6. Vérifier le Job RabbitMQ `PostSync`, D01 et D02, les consommateurs et les rejets. Confirmer l’inventaire de départ et de clôture, le traitement des gains et l’absence de doublons. Déployer ensuite le site et le jeu. Vérifier les écrans sur la même consolidation avant la reprise.

### 3. Recette de mise en service

- Compte existant avec et sans héros, compte neuf, changement de héros et déconnexion. Vérifier l’absence de fuite entre comptes et le refus des lectures non autorisées.
- Vérifier les 17 familles et les 312 définitions, les valeurs inconnues et les zéros constatés. Contrôler 44 objectifs pour une classe connue, 36 si elle est encore inconnue et 40 pour le compte.
- Gagner avec un mage dans un groupe comprenant les trois classes. Seul le mage doit compter pour la victoire personnelle sur trois classes. Compléter ensuite les deux autres classes et vérifier la date unique du déblocage.
- Comparer la première attribution après rejeu, la conservation de la progression après suppression d’un héros et la purge après suppression du compte. Utiliser des comptes de recette jetables pour les tests destructifs.
- Tester une victoire sans consommable, une défaite, un abandon et une simulation. Contrôler les récompenses, l’XP et les files de rejet. Les preuves historiques jamais collectées ne peuvent pas être reconstituées.

**Retour arrière.** La migration hybride refuse de détruire une progression ou un historique d’effacement existant. Conserver une sauvegarde et un lecteur compatible avec les nouveaux événements. L’import des définitions RabbitMQ est additif. Revenir au fichier antérieur ne supprime pas une liaison déjà créée. Suivre la [procédure d’incident de la plateforme](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/f1f112944b986ee7e17c7928f05a797749ea601e/observability/statistics/README.md) avant tout retour à un consommateur D02 seul.
