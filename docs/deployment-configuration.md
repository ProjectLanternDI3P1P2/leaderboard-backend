# Configuration et exploitation

Configuration de référence vérifiée dans le code le 30 décembre 2026.
Pour les versions exactes, consulter [contracts.json](../contracts.json) et le
[cycle de vie des contrats](contract-lifecycle.md).

## Contrats

Le corps RabbitMQ est le Protobuf `leaderboard.collection.v1.GameEventEnvelope`.
Le package `Leaderboard.Contracts` est construit dans ce dépôt. L'application
consomme aussi `Player.Contracts`, `Dungeon.Contracts` et `Reward.Contracts` depuis
GitHub Packages. Un build standard restaure ces paquets avec les accès NuGet.
La variante de développement multi-services construit leurs sources depuis les
dépôts producteurs voisins. Voir le [démarrage local](demarrage-local.md) et le
[contrat commun](contract-lifecycle.md).

## Réception RabbitMQ

Activer `RabbitMq__Enabled=true` et `RawEventConsumer__Enabled=true`.
Les paramètres de connexion sont `RabbitMq__HostName`, `Port`, `VirtualHost`,
`UserName` et `Password`. Les exemples complets sont dans
[.env.rabbitmq.example](../.env.rabbitmq.example) ; ils ne sont pas chargés automatiquement.

Dans la pile autonome, le consommateur déclare sa file `leaderboard.raw-events` et
sa file de rejet `leaderboard.raw-events.dead`, puis s'abonne aux cinq exchanges durables
`dungeon.events`, `combat.events`, `player.events`, `rewards.events`, `progression.events`.
Le binding `#` conserve aussi les versions/types inconnus pour diagnostic.
Pour configurer une autre liste d'exchanges en écoute directe, renseigner
`RawEventConsumer__SourceExchanges__0`, `RawEventConsumer__SourceExchanges__1`, etc.
Cette liste remplace les exchanges par défaut.

Dans la pile Compose partagée et sur k3s, définir `RawEventConsumer__TopologyProvisioned=true`.
La plateforme crée les deux files quorum, les liaisons `#` depuis les cinq exchanges
et le routage des rejets vers `leaderboard.raw-events.dead`. Leaderboard ouvre une
consommation sur `leaderboard.raw-events` avec un compte qui a seulement le droit
de lecture sur cette file. Si la file est absente, le consommateur retente la connexion.

`BatchSize=100`, `BatchTimeout=00:00:00.500`, `MaxAttempts=5`,
`InitialBackoff=00:00:00.500`, `ReconnectDelay=00:00:05` sont les valeurs par défaut.
L'ACK suit exclusivement l'écriture MongoDB confirmée. Les erreurs d'écriture
suivent les retries par lot puis la file de rejet durable.
Les doublons du journal brut sont conservés. Aucun TTL/purge n'est configuré.

## MongoDB

`ConnectionStrings__Mongo` contient l'URI du replica set ; `Mongo__DatabaseName`
vaut `progression_lake` et `Mongo__CollectionName` vaut `raw_events` par défaut.
Les écritures utilisent majority + journal. Voir [.env.mongodb.example](../.env.mongodb.example).
Le champ `payload` contient le corps AMQP complet, sans résérialisation.
Les métadonnées extraites et le statut de validation sont stockés séparément.

Le rôle applicatif doit autoriser `insert` et `find`, sans update/delete/DDL.
En développement l'application initialise la collection ; en déploiement, un compte
de migration exécute `RawEventCollectionInitializer.EnsureAsync` avant le démarrage.
OPS fournit TLS, secrets, topologie et permissions RabbitMQ, sauvegardes et capacité.
Le mode `--migrate` existant applique uniquement les migrations PostgreSQL.

## PostgreSQL et reconstruction

`ConnectionStrings__DefaultConnection` pointe vers PostgreSQL ;
`ConnectionStrings__PasswordFile` permet un mot de passe monté par secret.
Voir [ADR-0038](architecture.md).

- `Warehouse__OperatorRole=operator` : rôle attendu dans la claim Keycloak
  `realm_access.roles`, transmise par la gateway dans `X-Roles` au format JSON.
  La gateway fournit aussi `X-User-Id` depuis `sub` ; les appels sans identité
  reçoivent 401 et ceux sans rôle opérateur 403.
- `Warehouse__Rebuild__BatchSize=5000` : événements par transaction/checkpoint.
- `Warehouse__Rebuild__IsWorkerEnabled=true` : exécution des reconstructions en attente.
- `Warehouse__Rebuild__PollingInterval=00:00:02`.
- `Warehouse__Rebuild__AutomaticInterval=00:01:00` : vérification périodique des faits,
  profils, règles et publications nécessaires. Un signal de fin de partie peut
  réveiller le worker avant cette échéance.
- `Warehouse__Rebuild__HeartbeatTimeout=00:02:00`.

La projection courante est la **v9**, définie par `HeroCounterDefinition.CurrentVersion`.
La reconstruction conserve générations, activation atomique, reprise et déduplication
par message. Une génération antérieure aux faits SQL v8 exige une reprise du brut
MongoDB encore disponible. À partir de ces faits, les consolidations réutilisent
l'historique SQL et appliquent les incréments ; un nouveau décodage peut encore
exiger une reconstruction complète. Aucun événement n'est redemandé au producteur.

Le classement reste celui de la dernière génération publiée pendant la construction.
Une seule reconstruction peut être en attente ou en cours. Les contrôles de preuve
restent globaux en présence de faits nouveaux ; une publication de profils seule
peut les réutiliser. Voir les [fondations](architecture.md), le
[classement](architecture.md) et la [fiabilisation](architecture.md).

## Progression et preuves de combat

En plus des paramètres de connexion RabbitMQ, configurer :

| Paramètre | Fonction |
| --- | --- |
| `RabbitMq__ConsumeCombatAcceptances=true` | Consommer D04 sur la file dédiée `leaderboard.dungeon-acceptance`. |
| `RabbitMq__AcceptanceQueueName` | Nom de cette file, si différent de la valeur par défaut. |
| `RabbitMq__ConsumeCombatXp=true` | Consommer les montants Reward sur `leaderboard.combat-xp`. |
| `RabbitMq__CombatXpQueueName` | Nom de la file XP, si différent de la valeur par défaut. |
| `RabbitMq__PublishXpAwards=true` | Publier les crédits et changements de niveau persistés vers `progression.events`. Obligatoire si la consommation XP est activée. |
| `RawEventConsumer__Enabled=true` | Archiver notamment les événements de progression utilisés par le classement. |

Ces options nécessitent `RabbitMq__Enabled=true`, les files et permissions provisionnées
et `PlayerApi__BaseAddress` pour vérifier les départs. Le montant Reward est déjà net ;
ne pas le déduire du score ou de C05. Voir le [circuit XP](architecture.md).

## Identité du joueur et statistiques privées du héros

Sur les lectures connectées du classement et du détail d’un héros, Leaderboard
résout le sujet Keycloak transmis par la Gateway avec le service gRPC
`PlayerIdentityService.ResolvePlayerId` de `Player.Contracts` 9.0.0. Déployer
Player avec cette méthode avant de mettre Leaderboard à jour.
Configurer `Grpc__Player__Address` dans l’environnement. La pile Compose partagée fournit
`http://player:8081` et k3s fournit `http://player-api.player.svc.cluster.local:8081`
sur leurs réseaux internes. Utiliser une adresse HTTPS si le service termine TLS.
Sans adresse, la résolution est indisponible et le classement public reste accessible.

Un compte sans fiche Player reçoit le classement avec une liste personnelle vide.
Si la résolution échoue ou dépasse le délai configuré par
`Grpc__Player__TimeoutSeconds` (5 secondes par défaut), ces routes renvoient HTTP 503.
La lecture publique ne dépend pas de cet appel. La vérification des statistiques
privées conserve le sujet Keycloak d’origine.

`PlayerApi__BaseAddress` pointe vers l’API HTTP interne de Player. La pile partagée utilise
`http://player:8080` et k3s `http://player-api.player.svc.cluster.local:8080`.
Leaderboard transmet le `X-User-Id` de la gateway à Player pour vérifier que le
héros appartient au compte avant de lire ses statistiques.

`Grpc__Rewards__Address` configure le client gRPC d'inventaire utilisé pour les
lectures visuelles optionnelles des héros. Les lectures de statistiques et de
succès restent soumises aux contrôles Player. La pile autonome de ce dépôt ne
configure pas les adresses de ces services voisins.

La génération active expose les compteurs issus des événements validés et dédupliqués.
L'explorateur privé comprend 312 clés ; il lit les valeurs d'une famille par requête.
Les périodes et les 100 règles de succès sont décrites dans le
[guide de consultation](statistics-explorer.md).

## Développement et tests

`docker compose up --build` démarre PostgreSQL, RabbitMQ, MongoDB 8 en replica set
et l'API HTTP sur 8080. Les accès aux bases et au broker sont limités au loopback.
Les volumes sont persistants. Ne pas réutiliser un ancien volume Mongo incompatible
avec la version/configuration du serveur.

Les tests créent des bases et des files isolées. Variables disponibles :
`LEADERBOARD_TEST_DATABASE_CONNECTION`, `LEADERBOARD_TEST_MONGO_CONNECTION`,
`LEADERBOARD_TEST_MONGO_USER`, `LEADERBOARD_TEST_MONGO_SECRET`,
`LEADERBOARD_TEST_RABBITMQ_USER`, `LEADERBOARD_TEST_RABBITMQ_PASSWORD`,
`LEADERBOARD_TEST_RABBITMQ_MANAGEMENT_URL` (par défaut `http://localhost:15672/`).
Le compte RabbitMQ des tests crée un utilisateur temporaire via le plugin de gestion
pour vérifier la consommation avec le seul droit de lecture.
L'authentification MongoDB est nécessaire pour vérifier les permissions append-only.
La CI démarre un unique MongoDB avec replica set et authentification.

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
- Lire les [contrôles SQL](#reconstructions-opérateur) pour la couverture du score,
  les séquences et les attributions à examiner.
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

## Reconstructions opérateur

Ces routes requièrent une identité et le rôle `operator` transmis par la gateway :

| Méthode et route sous `/api/leaderboard/v1` | Effet |
| --- | --- |
| `POST /warehouse/rebuilds` | Demande une reconstruction complète : 202, ou 409 si une demande existe déjà. |
| `GET /warehouse/rebuilds/{id}` | État, progression, compteurs et point de reprise. |
| `POST /warehouse/rebuilds/{id}/resume` | Reprend une demande interrompue ou échouée depuis son checkpoint. |

Suivre la demande existante jusqu'à `Completed` ; ne pas en créer plusieurs pour
compenser un retard. Les champs `EventsProcessed`, `EventsApplied`,
`DuplicatesIgnored`, `EventsIgnored`, `CompletedAt` et `LagSeconds` décrivent le lot.
Pour vérifier la cohérence des preuves sur une base de recette :

```sql
SELECT confirmed, count(*) FROM warehouse_score_coverage GROUP BY confirmed;
SELECT event, complete, count(*) FROM warehouse_detail_checks GROUP BY event, complete;
SELECT coherent, count(*) FROM warehouse_fight_integrity GROUP BY coherent;
SELECT achievement_id, rule_version, count(*) FROM warehouse_grants_for_review GROUP BY 1, 2;
```

Les sauvegardes doivent couvrir aussi les registres et attributions qui ne se
reconstruisent pas depuis la projection. Une migration additive conservée ne
remplace pas un test de restauration et de reprise.
