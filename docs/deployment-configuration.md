# Configuration — contrats, stockage brut et warehouse

## Contrats

Le corps RabbitMQ est le Protobuf `leaderboard.collection.v1.GameEventEnvelope`.
Le package de contrats est construit dans ce dépôt. Aucun package `Combat.Contracts`
ni dépôt producteur voisin n'est nécessaire. Voir [contrat commun](collection/contrat-commun.md).

## Réception RabbitMQ (PR #10)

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
suivent les retries par lot de la PR #10 puis la file de rejet durable.
Les doublons du journal brut sont conservés. Aucun TTL/purge n'est configuré.

## MongoDB (PR #10)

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

## PostgreSQL et reconstruction (PR #14)

`ConnectionStrings__DefaultConnection` pointe vers PostgreSQL ;
`ConnectionStrings__PasswordFile` permet un mot de passe monté par secret.
Voir [ADR-0038](adr/0038-rebuild-the-warehouse-into-a-new-generation-from-the-raw-event-store.md).

- `Warehouse__OperatorRole=operator` : rôle attendu dans la claim Keycloak
  `realm_access.roles`, transmise par la gateway dans `X-Roles` au format JSON.
  La gateway fournit aussi `X-User-Id` depuis `sub` ; les appels sans identité
  reçoivent 401 et ceux sans rôle opérateur 403.
- `Warehouse__Rebuild__BatchSize=5000` : événements par transaction/checkpoint.
- `Warehouse__Rebuild__IsWorkerEnabled=true` : exécution des reconstructions en attente.
- `Warehouse__Rebuild__PollingInterval=00:00:02`.
- `Warehouse__Rebuild__HeartbeatTimeout=00:02:00`.

La reconstruction conserve générations, activation atomique, reprise et déduplication
par message de la PR #14. Elle ne redemande pas les événements aux producteurs.
Le classement reste celui de la dernière génération reconstruite ; aucune projection
incrémentale supplémentaire n'est introduite par cette fusion.

## Identité du joueur et statistiques privées du héros

Sur les lectures connectées du classement et du détail d’un héros, Leaderboard
résout le sujet Keycloak transmis par la Gateway avec le service gRPC
`PlayerIdentityService.ResolvePlayerId` de `Player.Contracts` 9.0.0. Déployer
Player avec cette méthode avant de mettre Leaderboard à jour.
Configurer `Grpc__Player__Address` dans l’environnement. Compose fournit
`http://player:8081` et k3s fournit `http://player-api.player.svc.cluster.local:8081`
sur leurs réseaux internes. Utiliser une adresse HTTPS si le service termine TLS.
Sans adresse, la résolution est indisponible et le classement public reste accessible.

Un compte sans fiche Player reçoit le classement avec une liste personnelle vide.
Si la résolution échoue ou dépasse le délai configuré par
`Grpc__Player__TimeoutSeconds` (5 secondes par défaut), ces routes renvoient HTTP 503.
La lecture publique ne dépend pas de cet appel. La vérification des statistiques
privées conserve le sujet Keycloak d’origine.

`PlayerApi__BaseAddress` pointe vers l’API HTTP interne de Player. Compose utilise
`http://player:8080` et k3s `http://player-api.player.svc.cluster.local:8080`.
Leaderboard transmet le `X-User-Id` de la gateway à Player pour vérifier que le
héros appartient au compte avant de lire ses statistiques.

La génération active expose `lobbies_joined` à partir des événements
`ParticipantJoined` validés et dédupliqués. Le worker reprogramme automatiquement
une génération complète si la génération active précède cette projection.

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
