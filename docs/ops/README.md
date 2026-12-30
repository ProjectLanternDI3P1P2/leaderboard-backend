# Exploiter Leaderboard et Progression

Configuration de référence : [déploiement](../deployment-configuration.md),
[exemple RabbitMQ](../../.env.rabbitmq.example), [exemple MongoDB](../../.env.mongodb.example).
L'application ne charge pas automatiquement les fichiers `.env`.
La [passation](../passation/README.md) distingue les constats de code et les
vérifications encore nécessaires sur le cluster.

## Services et droits

| Service | Exigences |
| --- | --- |
| PostgreSQL | Migrations de l'image candidate avant ses écrivains, stockage persistant et sauvegarde restaurable. La publication d'une génération est transactionnelle. |
| MongoDB | Replica set, écritures majority + journal, URI TLS selon l'environnement. Compte applicatif `insert` et `find` sur `progression_lake.raw_events`, sans DDL/update/delete. Un compte distinct initialise la collection et les index. |
| RabbitMQ | Files dédiées à la collecte, aux acceptations et à l'XP, avec leurs rejets. Déclarations compatibles avec les définitions de plateforme. Le client applicatif utilise AMQP sur 5672 ; il ne configure pas TLS RabbitMQ. |
| Player | API HTTP interne pour les profils et départs, gRPC pour résoudre l'identité. Leurs adresses et délais doivent être configurés. |
| Gateway | Authentification JWT et remplacement des en-têtes `X-User-Id` et `X-Roles` ; rôle `operator` pour les reconstructions. |

Avec `RawEventConsumer__TopologyProvisioned=true`, la plateforme déclare la file
quorum `leaderboard.raw-events`, sa file de rejet et les liaisons `#` des cinq
échanges de collecte. Le compte du collecteur lit sa file. En mode autonome,
il doit aussi pouvoir déclarer les échanges, files et bindings configurés.
L'ACK suit l'écriture MongoDB confirmée. Aucun TTL ni purge automatique du brut
n'est configuré dans le service.

Pour le détail des permissions et de la topologie, consulter le dépôt
`platform-gitops`, à `platform/rabbitmq/` et `observability/statistics/README.md`.
Les droits, secrets, DNS, vhost, stockage, capacité et restauration doivent être
confirmés sur l'environnement concerné.

## Options de progression à contrôler

En plus de `RabbitMq__Enabled`, configurer `RawEventConsumer__Enabled`,
`RabbitMq__ConsumeCombatAcceptances`, `RabbitMq__ConsumeCombatXp` et
`RabbitMq__PublishXpAwards`, avec les noms de files et le client Player attendus.
La [configuration détaillée](../deployment-configuration.md) donne les valeurs par défaut.

Les deux consommateurs dédiés de Leaderboard lisent `leaderboard.dungeon-acceptance`
et `leaderboard.combat-xp`. Une file de preuve partagée entre plusieurs services
ferait perdre l'indépendance des lectures : chaque service doit recevoir sa copie.

## Déployer une version coordonnée

1. Relever les images par empreinte, les versions de contrats et l'historique des
   migrations. Prévoir des sauvegardes restaurables. Pour un changement de format
   touchant les parties, appliquer la fenêtre de transition prévue par la plateforme.
2. Appliquer les migrations PostgreSQL avec le mode `--migrate` de la même image
   que l'API, puis remplacer les lecteurs Leaderboard avant les producteurs des
   nouveaux formats. Ce mode migre PostgreSQL uniquement ; il n'initialise pas MongoDB.
3. Vérifier Player, puis Reward, Combat et Dungeon dans l'ordre de compatibilité
   des RPC et preuves. Attendre la fin des migrations et le remplacement des
   anciennes répliques à chaque étape. Le site doit recevoir les API hybrides prêtes.
4. Pour D01 vers Reward, suivre le précontrôle `verify_images.py` de GitOps sur
   les cinq versions candidates, enregistrer la baseline puis promouvoir la
   définition complète dans le changement de plateforme prévu. Le manifeste
   examiné le 30 décembre monte encore la définition historique sans cette liaison.
5. Vérifier les liaisons et les rejets réels, puis jouer une partie incluant ouverture
   d'inventaire R08, clôture R13, acceptation D04, confirmation R18, C05 et crédit XP.
   Comparer les compteurs après rediffusion des mêmes identifiants en recette.
6. Si l'historique exige une reprise, demander une reconstruction opérateur unique,
   suivre son rapport jusqu'à `Completed` et contrôler `asOf`. Une migration seule
   ne constitue pas une publication des compteurs. Une reconstruction ne relance
   ni les tirages ni les crédits métier.

Les premiers formats sans bilan conservé peuvent rester incomplets. Ne pas
fabriquer un historique manquant au moment du déploiement.

## Contrôler une publication

- Vérifier les sondes `/health/live` et `/health/ready`, puis les erreurs de chaque
  consommateur et les files de rejet. Une file vide ne prouve pas qu'un worker
  en interrogation périodique fonctionne.
- Rapprocher `EventsProcessed`, `EventsApplied`, `DuplicatesIgnored`, `EventsIgnored`
  et `LagSeconds`. Ce dernier mesure la réception incluse jusqu'à la publication,
  sans couvrir tout le délai du producteur et du broker.
- Vérifier les dates `asOf`, la période et la couverture dans l'API. Sur une partie
  témoin complètement reçue, mesurer le délai jusqu'à la publication ; la cible
  de recette est inférieure à cinq minutes, sans garantie issue d'un simple test local.
- Lire les contrôles agrégés de la [fiabilisation](../statistics-reliability.md)
  pour la couverture du score, les séquences et les attributions à examiner.
- Vérifier que les lectures privées des statistiques, succès et portefeuilles
  refusent une requête anonyme et qu'un compte ne peut choisir un autre propriétaire.

Les diagnostics détaillés contiennent des identifiants internes. Réserver leur
lecture aux opérateurs autorisés ; ne pas journaliser les corps des messages,
jetons ou soldes pour une simple sonde de santé.

## Reprise et retour arrière

Conserver le brut, les registres XP, décisions, attributions, marqueurs d'effacement
et messages en attente. Préférer un retour applicatif compatible en gardant les
migrations additives. Les descentes de schéma peuvent supprimer des preuves ou
être refusées après des attributions et effacements.

L'import des définitions RabbitMQ est additif : revenir au fichier historique ne
retire pas une liaison D01 déjà installée. Une suppression de liaison et le traitement
des messages en attente doivent suivre la procédure d'incident de la plateforme
avant le retour à un ancien lecteur.
