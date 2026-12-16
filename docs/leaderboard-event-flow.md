# Leaderboard — du lobby à la statistique affichée

Quand un joueur clique sur **Create lobby** dans le jeu, Player crée le lobby solo et y inscrit le héros choisi. Player publie ensuite un événement `ParticipantJoined`. Leaderboard l'archive dans MongoDB, puis le rejoue dans une génération de statistiques PostgreSQL. Une fois cette génération activée, le site public peut afficher **Lobbies joined** pour ce héros.

Le parcours ci-dessous explique aussi le lien avec le classement par score et fournit une procédure de recette en local et sur k3s. Les liens vers les autres dépôts pointent vers les commits consultés. [US 1044][us-1044]

## 1. Vue d'ensemble

```mermaid
flowchart TD
    Game["frontend-game<br/>Create lobby"] -->|"SignalR via Traefik"| Player["Player API"]
    Player -->|"Transaction commune"| Outbox[("PostgreSQL Player<br/>Lobby, membre et outbox")]
    Outbox --> Publisher["Worker de publication Player"]
    Publisher -->|"ParticipantJoined v1"| Exchange["RabbitMQ<br/>player.events"]
    Exchange -->|"Binding #"| Queue["leaderboard.raw-events"]
    Queue --> Collector["Collecteur Leaderboard"]
    Collector -->|"Archivage avant ACK"| Mongo[("MongoDB<br/>progression_lake.raw_events")]
    Mongo -->|"Relecture par lots"| Rebuild["Worker de consolidation"]
    Rebuild -->|"Activation de la génération"| Warehouse[("PostgreSQL Leaderboard<br/>Statistiques par héros")]
    Site["frontend-public<br/>My hero statistics"] -->|"GET via Traefik"| Api["Leaderboard API"]
    Api -->|"Vérifie la propriété du héros"| Player
    Api -->|"Lit la génération active"| Warehouse
```

Le jeu reçoit la confirmation de création dès que Player a enregistré le lobby. La livraison RabbitMQ, l'archivage et la consolidation se font en arrière-plan. Le site obtient la dernière version consolidée au prochain chargement des statistiques. Un lobby créé avec succès peut donc mettre un moment à apparaître dans le compteur.

| Dépôt                 | Rôle dans ce parcours                                                                                          |
| --------------------- | -------------------------------------------------------------------------------------------------------------- |
| `frontend-game`       | Déclenche la création du lobby via SignalR et assemble la stack locale dans Compose.                           |
| `player-backend`      | Crée le lobby, produit l'événement et confirme l'appartenance du héros au joueur à la demande de Leaderboard.  |
| `platform-gitops`     | Porte la topologie RabbitMQ commune et les manifests de déploiement k3s.                                       |
| `leaderboard-backend` | Fournit le contrat d'événement, collecte les livraisons, calcule les projections et expose les API de lecture. |
| `frontend-public`     | Lit les API HTTP et affiche le classement et les statistiques personnelles.                                    |

## 2. Player crée le lobby et prépare la publication

1. L'écran du jeu envoie `CreateSoloLobby` à `/hubs/player` avec un `commandId`, l'identifiant du héros sélectionné et éventuellement une graine de donjon. Le hub résout l'identité du joueur via `X-User-Id` et appelle le handler de commande. [play.vue][game-create-lobby], [playerHub.ts][game-player-hub], [PlayerHub.cs][player-hub], [CurrentPlayerResolver.cs][player-identity]
2. Le handler vérifie la clé d'idempotence, verrouille la ligne du héros appartenant au joueur, revérifie la clé et vérifie que le héros est libre. Une commande identique rejouée avec la même clé renvoie le lobby existant. Le verrou protège la décision « vérifier puis ouvrir une session » face à des créations concurrentes pour le même héros. L'index unique sur le membre actif protège aussi cette règle côté PostgreSQL. [CreateSoloLobbyCommandHandler.cs][player-handler], [GameSessionRepository.cs][player-session-repo], [GameSessionMemberConfiguration.cs][player-member]
3. La session, son premier membre, la transition `LobbyCreated`, la clé d'idempotence et la ligne `outbox_message` sont enregistrés dans la même transaction. Si la transaction échoue, elle annule aussi l'événement en attente. Après validation de la transaction, SignalR renvoie le lobby et peut notifier son groupe `session:{sessionId}` via `SessionStateChanged`. Cette notification alimente l'écran de jeu. [CommandTransactionBehavior.cs][player-transaction], [OutboxMessageConfiguration.cs][player-outbox-entity], [PlayerHub.cs][player-hub]

Le créateur est déjà le premier participant du lobby. L'implémentation actuelle émet `ParticipantJoined` à cette étape, avant le démarrage du donjon. Ouvrir à nouveau le même lobby ou changer son héros après la création ne génère pas une seconde participation. L'écran **Join lobby** pour rejoindre le lobby d'un autre joueur est encore un emplacement réservé au multijoueur. [Écran de jeu][game-lobby-screen], [Création de l'événement][player-envelope]

### Contrat de l'événement

Player référence le package NuGet `Leaderboard.Contracts` en version `2.0.0`. L'enveloppe `leaderboard.collection.v1.GameEventEnvelope` contient un payload typé `ParticipantJoined`. Le handler valide le contrat puis sérialise l'enveloppe en octets **Protobuf**. L'exemple JSON ci-dessous représente les champs après décodage. [Player.Application.csproj][player-csproj], [collection_events_v1.proto][event-proto], [GameEventContract.cs][event-validation]

```json
{
  "envelopeVersion": 1,
  "messageId": "11111111-1111-4111-8111-111111111111",
  "transactionId": "22222222-2222-4222-8222-222222222222",
  "producerSquad": "PRODUCER_SQUAD_PLAYER",
  "eventType": "player.game-session-participant-joined",
  "eventVersion": 1,
  "occurredAt": "2026-12-14T10:00:00Z",
  "correlationId": "33333333-3333-4333-8333-333333333333",
  "causationId": "44444444-4444-4444-8444-444444444444",
  "participantJoined": {
    "gameSessionId": "33333333-3333-4333-8333-333333333333",
    "actor": {
      "playerId": "55555555-5555-4555-8555-555555555555",
      "heroId": "66666666-6666-4666-8666-666666666666"
    },
    "isCreator": true
  }
}
```

- `messageId` identifie le fait à dédupliquer. Il est identique dans l'outbox, dans l'enveloppe et dans la propriété AMQP `MessageId`. Chaque nouvelle création de lobby réussie a son propre identifiant.
- `transactionId` correspond à la transition métier `LobbyCreated`. `correlationId` et `gameSessionId` retrouvent le lobby. `causationId` correspond au `commandId` qui a déclenché la création.
- `actor.playerId` est l'identifiant interne Player. `actor.heroId` est le héros membre au moment de l'action. Le contrat Protobuf v1 représente les identifiants en `string`, ce qui explique le `ToString("D")` des `Guid` C# dans le producteur.
- `occurredAt` est la date de la transition dans Player. Le collecteur ajoute son propre `receivedAt` à la réception. [CreateParticipantJoinedMessage][player-envelope], [RawEventBatchProcessor.cs][collect-map]

### Publication depuis l'outbox

Le worker Player tourne lorsque `RabbitMq__Enabled=true`. Il prend une ligne avec `published_at IS NULL` sous `FOR UPDATE SKIP LOCKED`. Plusieurs réplicas peuvent traiter des lignes différentes. Le worker publie un message persistant sur le topic `player.events`, avec le type de contenu `application/x-protobuf` et la clé `player.game-session-participant-joined.v1`, construite à partir du type et de la version. [MessagingServiceRegistration.cs][player-messaging], [OutboxPublisherWorker.cs][player-worker], [OutboxDispatcher.cs][player-dispatch], [RabbitMqMessagePublisher.cs][player-publish]

Player attend une **confirmation du broker** avant d'enregistrer `published_at`. La publication est `mandatory`. Si aucune file ne correspond à la clé, la tentative échoue. En cas d'échec, la ligne reste publiable et le worker réessaie avec les mêmes octets et le même `messageId`. Si RabbitMQ a accepté le message puis que Player s'arrête avant le commit de `published_at`, une nouvelle publication peut créer une livraison supplémentaire. La confirmation prouve que le broker a accepté la publication routable. L'ACK du collecteur intervient plus tard, après écriture dans MongoDB. [OutboxDispatcher.cs][player-dispatch], [RabbitMqMessagePublisher.cs][player-publish]

## 3. RabbitMQ route le message et Leaderboard l'archive

### Même routage en local et sur k3s

Le fichier de topologie lie directement le topic `player.events` à la file quorum durable `leaderboard.raw-events` avec un binding `#`, qui correspond à toute clé du topic. Les exchanges `dungeon.events`, `combat.events`, `rewards.events` et `progression.events` ont chacun leur propre binding direct vers cette file. `progression.events` reste disponible comme source distincte. Un événement Player traverse uniquement `player.events` et la file Leaderboard. Pour qu'un type du catalogue alimente la collecte, son service doit effectivement le publier dans le format attendu. [leaderboard-definitions.json][broker-defs], [Catalogue des contrats][event-catalogue]

|               | Docker Compose                                                                                                                                                                                                                                  | k3s                                                                                                                                                                                                                                                                                                                        |
| ------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Configuration | Le hook `post_start` importe le JSON du dépôt voisin `platform-gitops` et les définitions locales supplémentaires. Le contrôle de santé attend les files. [compose.backend.yaml][game-compose-topology], [init-topology.sh][game-rabbitmq-init] | Argo CD synchronise l'application RabbitMQ. Kustomize fournit le JSON via ConfigMap, puis le Job `rabbitmq-provisioning` l'importe en `PostSync` et retire les anciens bindings vers `progression.events`. [Application Argo CD][broker-argo], [kustomization.yaml][broker-kustomize], [provisioning-job.yaml][broker-job] |
| Accès         | Player publie avec le compte local `lantern`. `lantern-leaderboard` peut uniquement lire `leaderboard.raw-events`. [compose.backend.yaml][game-compose-player], [init-topology.sh][game-rabbitmq-permissions]                                   | Chaque producteur utilise les identifiants d'un Secret et publie sur son exchange. Le compte `leaderboard` a le même droit de lecture limité à `leaderboard.raw-events`. [provisioning-job.yaml][broker-job], [Player][k3s-player-broker], [Leaderboard][k3s-leaderboard-data]                                             |

Dans les deux déploiements, `RawEventConsumer__Enabled=true` active la collecte et `RawEventConsumer__TopologyProvisioned=true` demande au collecteur de consommer la file existante. Les déclarations d'exchanges, de files et de bindings sont prises en charge au démarrage par l'infrastructure. Le compte Leaderboard peut ainsi fonctionner avec un droit de lecture sur une seule file. [compose.backend.yaml][game-compose-leaderboard], [data-services.yaml][k3s-leaderboard-data], [RabbitMqRawEventConsumer.cs][collect-consumer]

### Validation, conservation et ACK

```mermaid
sequenceDiagram
    participant Q as RabbitMQ
    participant C as Collecteur Leaderboard
    participant M as MongoDB raw_events
    Q->>C: Livraison AMQP sans auto-ACK
    Note over C: Capture receivedAt et métadonnées AMQP
    C->>C: Décode Protobuf et renseigne parseStatus
    C->>M: InsertMany avec majorité et journal
    alt Écriture confirmée, au premier essai ou après reprise
        M-->>C: Lot enregistré
        C-->>Q: ACK pour chaque livraison
    else Échecs d'écriture après épuisement des reprises
        M-->>C: Échec
        C-->>Q: NACK sans remise en file
        Note over Q: Envoi vers leaderboard.raw-events.dead
    end
```

Le collecteur conserve les octets d'origine dans `progression_lake.raw_events`, un journal où chaque reçu est ajouté comme un nouveau document. Il enregistre aussi `receivedAt`, `messageId`, la clé de routage, l'exchange, l'indicateur `redelivered` du broker et les éventuelles erreurs de validation. Par défaut, il écrit des lots de **100 livraisons au maximum** dans une fenêtre de **500 ms**. [RabbitMqRawEventConsumer.cs][collect-consumer], [RawEventBatchProcessor.cs][collect-map], [MongoRawEventStore.cs][mongo-store], [appsettings.json][collect-settings]

| `parseStatus`      | Signification                                                                                                                                    |
| ------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------ |
| `Valid`            | L'enveloppe et le type passent les règles du contrat. La clé de routage et l'identifiant AMQP, s'ils sont présents, correspondent à l'enveloppe. |
| `InvalidOrUnknown` | L'enveloppe se décode mais le type, les champs ou les métadonnées ne correspondent pas au contrat.                                               |
| `Unreadable`       | Les octets ne peuvent pas être décodés comme `GameEventEnvelope`.                                                                                |

Les trois statuts sont archivés et acquittés si MongoDB confirme l'écriture. Seuls les événements valides alimentent le calcul. Le collecteur tente l'écriture jusqu'à cinq fois au total, avec un délai exponentiel à partir de 500 ms entre les tentatives. Si elles échouent toutes, il envoie un NACK sans remise en file et RabbitMQ transfère les livraisons vers la file de rejet. Si le collecteur s'arrête avant l'ACK, le broker peut redélivrer. Une redélivrance ou un nouvel essai après une insertion partielle peut laisser plusieurs documents bruts pour le même `messageId`. [RawEventBatchWriter.cs][collect-writer], [RawEventBatchProcessor.cs][collect-processor], [ADR-0037][adr-raw]

## 4. Le warehouse calcule les compteurs par héros

Le warehouse est le stockage PostgreSQL des données calculées. Chaque publication écrit dans une nouvelle génération. Après initialisation, les mises à jour automatiques sont incrémentales. Une fin de partie valide déclenche immédiatement le calcul. Pour les autres événements, le worker vérifie par défaut **chaque minute** les identifiants encore absents de la génération active. La vérification recouvre la dernière minute de la génération active pour les lots écrits en retard. Le worker vérifie aussi la version des compteurs pour reprendre l'historique après une évolution du modèle. Un seul recalcul peut être en attente ou en cours. Un opérateur peut aussi en demander un via `POST /api/leaderboard/v1/warehouse/rebuilds`. [WarehouseRebuildOptions.cs][warehouse-options], [WarehouseRebuildScheduler.cs][warehouse-scheduler], [WarehouseRebuildController.cs][warehouse-api]

1. **Lire la fenêtre de réception.** Le premier calcul, le passage à la version 5 et les demandes manuelles relisent tout le journal jusqu'à la borne exclusive `ConsolidatedUntil`. Un incrément repart de la borne publiée moins une minute. Si une fin est écrite encore plus tard, sa notification permet de cibler aussi la milliseconde exacte de sa réception avec l'index MongoDB. MongoDB les renvoie par `receivedAt`, puis par identifiant de reçu. Les livraisons reçues à partir de la borne pourront être intégrées au prochain recalcul. [WarehouseRebuildRunner.cs][warehouse-run], [MongoRawEventStore.cs][mongo-store]
2. **Décoder et dédupliquer.** Le worker décode les événements `Valid` en actions. Pour `ParticipantJoined`, une action porte les identifiants de `actor`. Le worker déduplique les événements par `messageId` dans chaque lot, puis enregistre les nouveaux dans `warehouse_processed_messages` avec la clé `(generation_id, message_id)`. Un incrément vérifie aussi le registre des identifiants déjà publiés. Les nouveaux identifiants restent isolés jusqu'à la publication. [GameEventPlayerActionDecoder.cs][warehouse-decode], [WarehouseRebuildRunner.cs][warehouse-batch], [PostgresWarehouseBatch.cs][warehouse-sql]
3. **Calculer les agrégats.** Le premier lot d'un incrément copie les totaux de la génération active dans la nouvelle génération. L'incrément applique ensuite uniquement les contributions inédites. Une participation augmente le total d'actions du joueur et le compte de l'action `player.game-session-participant-joined`. Elle ajoute aussi **1** au compteur `lobbies_joined` du héros dans `warehouse_hero_lobby_statistics` pour la clé `(generation_id, hero_id)`. Les identifiants traités, les agrégats et le point de reprise sont validés dans une même transaction par lot. Tant que la génération de départ reste active, l'opérateur peut reprendre un calcul interrompu au dernier lot validé via `POST /api/leaderboard/v1/warehouse/rebuilds/{id}/resume`. [PlayerActionAggregator.cs][warehouse-aggregate], [PostgresWarehouseBatch.cs][warehouse-sql], [ADR-0038][adr-warehouse]
4. **Activer la génération.** Après le dernier lot, le worker bascule la génération active dans `warehouse_state`. L'API continue de servir l'ancienne génération pendant le calcul. La nouvelle devient visible d'un coup après la transaction d'activation. [WarehouseRebuildRunner.cs][warehouse-run], [PostgresWarehouseStore.cs][warehouse-activate]

Exemple pour un même joueur. Le héros A crée deux lobbies distincts. La livraison de son premier événement est répétée. Le héros B crée un lobby. Après consolidation, **A = 2** et **B = 1**. Le journal MongoDB conserve les quatre reçus et la projection applique les trois `messageId` distincts. [ConsolidatedHeroRankingTests.cs][test-warehouse]

### Quand une partie se termine

Après confirmation de l'écriture MongoDB, le collecteur inscrit le `message_id` de chaque `dungeon.dungeon-run-ended.v1` valide dans `warehouse_match_ends`, réveille le worker et acquitte la livraison. Une interruption avant l'acquittement permet à RabbitMQ de relivrer le message. Le worker regroupe les demandes en attente et écarte les identifiants déjà publiés. Si un calcul est en cours, les nouvelles demandes restent en base jusqu'au prochain passage. Une réception antérieure à la borne peut donc encore déclencher le calcul si le lot a été écrit après la lecture. [MatchEndTrigger](../Leaderboard.Infrastructure/Warehouse/MatchEndTrigger.cs) · [Planification](../Leaderboard.Infrastructure/Warehouse/WarehouseRebuildScheduler.cs)

La version 3 ajoute deux compteurs aux statistiques personnelles. Les lignes de départ et de fin sont conservées dans `warehouse_run_participants` avec le point de reprise de chaque lot. Lors de l'activation, le rapprochement utilise le couple `(dungeon_id, game_session_id)`. Depuis la version 4, les départs et résultats restent disponibles pour rapprocher les faits d'une même partie arrivés dans des générations différentes. La publication ajoute les nouveaux identifiants et participants à l'historique désigné par `warehouse_state.history_generation_id` dans la transaction de bascule. Seules les parties touchées sont rapprochées. Le prochain rejeu intégral remplace cet historique.

Les compteurs de progression du rapport, dont `eventsProcessed` et `eventsApplied`, décrivent la fenêtre lue par cette exécution. Les valeurs servies aux joueurs restent cumulatives. Une reprise dont la génération de départ a été remplacée renvoie un conflit. La mise à jour suivante récupère les réceptions tardives des calculs interrompus de la même base. [Tests d'équivalence et de reprise](../Leaderboard.Test/Integration/Warehouse/IncrementalWarehouseTests.cs)

| Compteur | Contribution d'un événement de fin distinct |
| --- | --- |
| `games_completed` | Une partie pour chaque héros présent au départ ou à la fin, y compris en cas de défaite ou d'abandon. |
| `dungeons_completed` | Une victoire pour chaque héros présent dans le résultat gagné. Dungeon omet les héros éliminés de cette liste. |

Deux héros du même joueur gardent leurs propres compteurs. Deux messages distincts peuvent partager leur `transaction_id`. Le classement lit le nombre de parties et le taux de victoire dans la même génération que les XP. [Recette chronométrée de l'US 358](recette-us-358.md)

## 5. Le site public lit et affiche la statistique

```mermaid
sequenceDiagram
    participant B as Navigateur frontend-public
    participant G as Traefik
    participant P as Player API
    participant L as Leaderboard API
    participant W as PostgreSQL Leaderboard
    B->>G: GET /api/player/v1/me/heroes avec Bearer
    G->>P: Liste des héros avec X-User-Id vérifié
    P-->>B: Liste via Traefik
    Note over B: Choisit le héros actif, ou le premier de la liste
    B->>G: GET /api/leaderboard/v1/players/me/heroes/{heroId}/statistics avec Bearer
    G->>L: Requête avec X-User-Id vérifié
    L->>P: GET /api/player/v1/me/heroes/{heroId} avec X-User-Id
    P-->>L: Héros appartenant au joueur
    L->>W: Lecture de lobbies_joined dans la génération active
    W-->>L: Compteur consolidé
    L-->>B: JSON via Traefik
    Note over B: Affiche Lobbies joined dans Games
```

Sur `/leaderboard/statistics`, `PlayerStatistics.vue` charge les héros si l'utilisateur est connecté, sélectionne le héros actif ou le premier, puis monte `HeroStatisticsView.vue` pour ce héros. Le changement de héros déclenche une nouvelle lecture. `useHeroStatistics` effectue la requête au montage et annule une requête qui n'est plus utilisée. La page visible relit les compteurs toutes les 30 secondes et au retour sur l'onglet. Une erreur transitoire de rafraîchissement laisse les dernières valeurs visibles. [statistics.vue][front-stats], [PlayerStatistics.vue][front-roster], [useHeroStatistics.ts][front-loader], [leaderboardApi.ts][front-api]

Traefik retire les en-têtes d'identité fournis par le client et valide le jeton Keycloak. Il transmet ensuite le `sub` du jeton comme `X-User-Id`. Leaderboard vérifie que le chemin demande `me` ou l'identité authentifiée et que le héros a un GUID valide. Il relaie l'identité externe à Player, qui connaît la relation entre ce compte et le héros. Cet appel HTTP interne utilise `PlayerApi__BaseAddress`. La vérification protège aussi la lecture pour un héros qui n'a encore aucun événement. L'API renvoie **401** sans identité, **403** si l'accès au héros est refusé et **503** si la vérification auprès de Player est indisponible. [Routes Compose][game-traefik], [Middleware JWT k3s][k3s-jwt], [HeroRankingController.cs][stats-controller], [PlayerHeroOwnershipClient.cs][ownership-client], [Configuration Compose][game-compose-leaderboard-settings], [Configuration k3s][k3s-leaderboard-settings]

Exemple de réponse une fois deux participations consolidées pour ce héros.

```json
{
  "heroId": "66666666-6666-4666-8666-666666666666",
  "consolidatedAt": "2026-12-14T10:01:00Z",
  "isConsolidating": false,
  "isDemo": false,
  "statistics": [
    { "key": "lobbies_joined", "value": 2 },
    { "key": "dungeons_started", "value": 1 },
    { "key": "games_completed", "value": 1 },
    { "key": "dungeons_completed", "value": 0 }
  ]
}
```

La date `consolidatedAt` correspond à l'activation de la génération pour les données réelles. Quand une génération est active et qu'un recalcul est en attente ou en cours, l'API renvoie ses valeurs avec `isConsolidating: true`. Le site prend la valeur fournie par l'API, associe `lobbies_joined` au libellé **Lobbies joined** et présente la carte dans **Games**. [HeroRankingQueries.cs][stats-query], [statisticsCatalogue.ts][front-catalogue], [HeroStatisticsGroups.vue][front-cards]

| Situation                                                                  | Réponse et affichage                                                                                                                        |
| -------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- |
| La génération active supporte le compteur et le héros a participé          | `lobbies_joined` contient le nombre consolidé et la carte l'affiche.                                                                        |
| La génération active supporte le compteur et le héros n'a jamais participé | L'API envoie explicitement `lobbies_joined: 0` et la carte affiche `0`.                                                                     |
| La génération active est antérieure à cette projection                     | L'API omet le compteur jusqu'au prochain rebuild qui intègre la projection. Une clé absente est masquée.                                    |
| Aucune génération active                                                   | Les statistiques de démonstration peuvent servir de données initiales si elles existent pour ce héros. Sinon, l'API renvoie une liste vide. |

Le front distingue un zéro envoyé par l'API (`reportedZero`) du zéro utilisé comme valeur de secours pour une clé absente. La carte **Lobbies joined** accepte le zéro explicite, y compris si `isDemo` est vrai. `isDemo` pilote le message qui indique l'origine des données. [statisticsRules.ts][front-rules], [HeroStatisticsView.vue][front-view], [PlayerStatisticsPage.spec.ts][test-front]

## 6. Le classement par score sur `/leaderboard`

Les mêmes reçus et le même rebuild alimentent plusieurs lectures. Un `ParticipantJoined` augmente la statistique de lobby et le total d'actions du joueur. Les lignes du classement par héros proviennent de `warehouse_hero_rankings`, où le décodeur de classement projette les événements valides `HeroCreated`, `XpAwarded` et `LevelUp`. La lecture de cette génération sélectionne les héros ayant de l’XP ou un score positif. Créer un lobby n'attribue aucune XP. [GameEventHeroRankingDecoder.cs][rank-decode], [HeroRankingQueries.cs][rank-query], [WarehouseReadRepository.cs][player-stats-query]

| Vue                                                     | Lecture HTTP                                                                                                                                                                                    |
| ------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Classement anonyme sur `/leaderboard`                   | Nuxt charge `GET /api/leaderboard/v1/public` lors du rendu serveur. Le tri par défaut est le score décroissant, tous temps, à raison de 50 héros par page.                                               |
| Classement après connexion                              | Le navigateur charge `GET /api/leaderboard/v1/heroes` avec le jeton. L'API permet de mettre en évidence les héros du joueur. Déplier un héros charge `GET /api/leaderboard/v1/heroes/{heroId}`. |
| Statistiques personnelles sur `/leaderboard/statistics` | Le navigateur charge `GET /api/leaderboard/v1/players/me/heroes/{heroId}/statistics`. C'est ici qu'apparaît **Lobbies joined**.                                                                 |
| API d'agrégats par joueur                               | `GET /api/leaderboard/v1/players/{playerId}/statistics` et `GET /api/leaderboard/v1/leaderboard` exposent les agrégats par joueur, dont un classement par nombre d'actions.                     |

[README du front public][front-readme], [LeaderboardView.vue][front-rank], [usePublicRanking.ts][front-ssr], [HeroRankingController.cs][rank-controller], [StatisticsController.cs][player-stats-controller]

La version 5 crédite chaque participant pour les boss et mini-boss vaincus dans le résultat confirmé de Combat. La publication calcule le score à partir des compteurs de la génération et enregistre ses règles dans la même transaction. Une modification des coefficients déclenche un nouvel incrément même en l’absence de nouveaux reçus. Voir la [recette de l’US 369](recette-us-369.md).

## 7. Recette et diagnostic

### Vérifier le parcours complet

1. **Local.** Cloner les dépôts côte à côte. Depuis `frontend-game`, `docker compose -f compose.dev.yaml up -d --build --wait --wait-timeout 240` lance les deux fronts et les backends avec les contrats locaux. Ouvrir le jeu sur `http://localhost:3000` et le site public sur `http://localhost:3001`. Utiliser le même compte Keycloak sur les deux. [compose.dev.yaml][game-compose-dev], [Stack locale][game-local-stack]
2. **k3s.** Pour la même recette sur les URLs de l'environnement, vérifier les Jobs `rabbitmq-provisioning` et `mongodb-bootstrap`, les migrations PostgreSQL et les images déployées. Les manifests consultés épinglent encore Player `v1.6.2`, Leaderboard `v2.0.0` et le site public `v0.3.1`, antérieurs aux changements correspondants décrits ici. La recette complète nécessite les images contenant les changements, promues par tag et digest dans GitOps. [Player][k3s-player-image], [Leaderboard][k3s-leaderboard-image], [Frontend public][k3s-front-image], [Recette GitOps][k3s-guide]
3. **Action.** Choisir un héros sans session ouverte. Relever son `heroId` et le compteur de départ dans **My hero statistics**, puis créer un lobby solo. Le `sessionId` retourné par SignalR permet de corréler le lobby et l'événement. Les logs de publication Player donnent le `messageId` et le `transactionId`. [Écran de jeu][game-create-lobby], [RabbitMqMessagePublisher.cs][player-publish]
4. **Résultat.** Après activation d'une génération couvrant le reçu, recharger **My hero statistics** et sélectionner le même héros. Pour une création réussie supplémentaire, son compteur augmente de 1 et celui d'un autre héros reste identique. Dans l'onglet Réseau du navigateur, la réponse de `.../heroes/{heroId}/statistics` doit contenir `lobbies_joined`. Le passage du worker chaque minute est une fréquence de vérification. La durée du rebuild s'ajoute à cette attente.

### Localiser un problème

| Observation                                             | Où regarder                                                                                                                                                                                                                                                                                                                                                                                                                               |
| ------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Le lobby n'est pas créé.                                | Vérifier l'ACK SignalR, le héros sélectionné et ses sessions ouvertes. La transaction de création produit la ligne d'outbox uniquement si elle réussit. [Handler Player][player-handler]                                                                                                                                                                                                                                                  |
| Lobby créé, mais publication en attente.                | Chercher la ligne dans `outbox_message` côté Player. `published_at` vide et `attempts` qui augmente indiquent que le worker réessaie. Vérifier ses logs, ses droits et le binding. [Dispatcher][player-dispatch]                                                                                                                                                                                                                          |
| Publication confirmée, mais aucun reçu MongoDB.         | Vérifier que le binding relie `player.events` à `leaderboard.raw-events` et qu'un consommateur y est connecté. Contrôler les messages prêts, non acquittés et en file de rejet, puis les logs Leaderboard. [Topologie][broker-defs], [Collecteur][collect-consumer]                                                                                                                                                                       |
| Reçu MongoDB présent, mais aucun effet consolidé.       | Chercher le `messageId` dans `progression_lake.raw_events`. Vérifier `parseStatus = Valid`, `validationErrors` et `receivedAt`. Chercher ensuite un rebuild terminé avec une borne `ConsolidatedUntil` postérieure au reçu. L'opérateur peut lire l'état et les compteurs traité, appliqué, dédupliqué et ignoré via `GET /api/leaderboard/v1/warehouse/rebuilds/{id}`. [Mapping des reçus][collect-map], [API de rebuild][warehouse-api] |
| API en erreur ou carte absente malgré la consolidation. | Vérifier le statut HTTP, l'identité, le héros demandé et la réponse JSON. Un `200` sans la clé peut venir d'une génération antérieure à la projection. Un `200` avec la clé et une carte absente oriente vers le front servi et sa version. [API des statistiques][stats-controller], [Vue des statistiques][front-view]                                                                                                                  |

Commandes de lecture pour le broker et les logs en local avec `compose.dev.yaml`.

```sh
docker compose -f compose.dev.yaml exec rabbitmq rabbitmqctl list_bindings source_name destination_name routing_key
docker compose -f compose.dev.yaml exec rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged consumers
docker compose -f compose.dev.yaml logs --tail=100 player leaderboard
```

Pour retrouver le reçu à partir du lobby en local, remplacer `SESSION_ID` par le `sessionId` retourné par Player. La requête affiche les métadonnées et masque le corps binaire.

```sh
docker compose -f compose.dev.yaml exec mongo mongosh progression_lake --quiet --eval \
  'db.raw_events.find({correlationId: "SESSION_ID", type: "player.game-session-participant-joined"}, {payload: 0}).toArray()'
```

Équivalent pour les Jobs et le broker sur k3s.

```sh
kubectl -n rabbitmq logs job/rabbitmq-provisioning
kubectl -n mongodb logs job/mongodb-bootstrap
kubectl -n rabbitmq exec rabbitmq-0 -- rabbitmqctl list_bindings source_name destination_name routing_key
kubectl -n rabbitmq exec rabbitmq-0 -- rabbitmqctl list_queues name messages_ready messages_unacknowledged consumers
```

### Tests de référence

| Étape                           | Test et vérification                                                                                                                                                                                                                        |
| ------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Player enregistre et publie     | [PlayerLobbyOutboxIntegrationTests.cs][test-outbox] vérifie l'enregistrement de l'outbox. [PlayerLobbyRabbitMqIntegrationTests.cs][test-publisher] vérifie la reprise après une publication sans binding, la livraison et les octets reçus. |
| Leaderboard archive et acquitte | [RawEventBatchProcessorTests.cs][test-collect] couvre l'ACK après écriture, le rejet après échec et l'archivage des payloads invalides.                                                                                                     |
| Le rebuild calcule par héros    | [ConsolidatedHeroRankingTests.cs][test-warehouse] vérifie les valeurs `2`, `1` et `0` pour trois héros, la déduplication et la reprise de l'historique pour la nouvelle projection.                                                         |
| Le site affiche le compteur     | [PlayerStatisticsPage.spec.ts][test-front] couvre le changement de héros et l'affichage d'un zéro explicite avec et sans données de démonstration.                                                                                          |

[us-1044]: https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1044
[game-create-lobby]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/app/pages/players/play.vue#L72
[game-lobby-screen]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/app/pages/players/play.vue#L199
[game-player-hub]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/app/features/player/api/playerHub.ts#L39
[game-compose-topology]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/compose.backend.yaml#L129
[game-compose-player]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/compose.backend.yaml#L182
[game-compose-leaderboard]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/compose.backend.yaml#L267
[game-compose-leaderboard-settings]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/compose.backend.yaml#L287
[game-rabbitmq-init]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/deploy/rabbitmq/init-topology.sh#L24
[game-rabbitmq-permissions]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/deploy/rabbitmq/init-topology.sh#L31
[game-traefik]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/deploy/traefik/backend/routes.yaml#L9
[game-compose-dev]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/compose.dev.yaml
[game-local-stack]: https://github.com/ProjectLanternDI3P1P2/frontend-game/blob/97c59b334fa62a1a4f56f79ac03f5b8bce1b04bf/docs/local-stack.md
[player-hub]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Presentation/Hubs/PlayerHub.cs#L15
[player-identity]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Presentation/Authentication/CurrentPlayerResolver.cs#L20
[player-handler]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Application/Features/GameSessionUseCase/CreateSoloLobby/CreateSoloLobbyCommandHandler.cs#L26
[player-session-repo]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Infrastructure/Persistence/Repositories/GameSessionRepository.cs#L31
[player-member]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Infrastructure/Persistence/Configurations/GameSessionMemberConfiguration.cs#L25
[player-transaction]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Infrastructure/PipelineBehavior/CommandTransactionBehavior.cs#L38
[player-outbox-entity]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Infrastructure/Persistence/Configurations/OutboxMessageConfiguration.cs#L11
[player-envelope]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Application/Features/GameSessionUseCase/CreateSoloLobby/CreateSoloLobbyCommandHandler.cs#L117
[player-csproj]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Application/Player.Application.csproj#L10
[player-messaging]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Infrastructure/Messaging/MessagingServiceRegistration.cs#L15
[player-worker]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Infrastructure/Messaging/OutboxPublisherWorker.cs#L12
[player-dispatch]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Infrastructure/Messaging/OutboxDispatcher.cs#L17
[player-publish]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Infrastructure/Messaging/RabbitMqMessagePublisher.cs#L15
[test-outbox]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Test/Integration/Players/PlayerLobbyOutboxIntegrationTests.cs#L22
[test-publisher]: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/7c200297a167612cf51f34d426211ae7b26b00b4/Player.Test/Integration/Players/PlayerLobbyRabbitMqIntegrationTests.cs#L43
[event-proto]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Contracts/Protos/collection_events_v1.proto#L17
[event-validation]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Contracts/Collection/V1/GameEventContract.cs#L107
[event-catalogue]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/docs/collection/README.md
[collect-consumer]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Messaging/RabbitMqRawEventConsumer.cs#L69
[collect-map]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Messaging/RawEventBatchProcessor.cs#L110
[collect-processor]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Messaging/RawEventBatchProcessor.cs#L74
[collect-writer]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Messaging/RawEventBatchWriter.cs#L21
[collect-settings]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Presentation/appsettings.json#L47
[mongo-store]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Persistence/Mongo/MongoRawEventStore.cs#L18
[adr-raw]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/docs/adr/0037-store-received-events-in-an-append-only-mongodb-collection.md
[adr-warehouse]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/docs/adr/0038-rebuild-the-warehouse-into-a-new-generation-from-the-raw-event-store.md
[warehouse-options]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Application/Features/WarehouseRebuildUseCase/WarehouseRebuildOptions.cs#L5
[warehouse-scheduler]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Warehouse/WarehouseRebuildScheduler.cs#L16
[warehouse-run]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Application/Features/WarehouseRebuildUseCase/RunWarehouseRebuild/WarehouseRebuildRunner.cs#L82
[warehouse-batch]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Application/Features/WarehouseRebuildUseCase/RunWarehouseRebuild/WarehouseRebuildRunner.cs#L140
[warehouse-api]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Presentation/Controllers/WarehouseRebuildController.cs#L13
[warehouse-decode]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Warehouse/GameEventPlayerActionDecoder.cs#L12
[warehouse-sql]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Persistence/Warehouse/PostgresWarehouseBatch.cs#L21
[warehouse-aggregate]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Domain/Services/PlayerActionAggregator.cs#L12
[warehouse-activate]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Persistence/Warehouse/PostgresWarehouseStore.cs#L51
[stats-controller]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Presentation/Controllers/HeroRankingController.cs#L85
[ownership-client]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/ExternalServices/PlayerHeroOwnershipClient.cs#L19
[stats-query]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Persistence/Repositories/HeroRankingQueries.cs#L140
[rank-decode]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Warehouse/GameEventHeroRankingDecoder.cs#L30
[rank-query]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Persistence/Repositories/HeroRankingQueries.cs#L221
[rank-controller]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Presentation/Controllers/HeroRankingController.cs#L14
[player-stats-query]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Infrastructure/Persistence/Repositories/WarehouseReadRepository.cs#L50
[player-stats-controller]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Presentation/Controllers/StatisticsController.cs#L14
[test-warehouse]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Test/Integration/HeroRanking/ConsolidatedHeroRankingTests.cs#L143
[test-collect]: https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/8f664889311dccd6ac687178db9c134a14efd9c8/Leaderboard.Test/Messaging/RawEventBatchProcessorTests.cs
[broker-defs]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/platform/rabbitmq/leaderboard-definitions.json#L73
[broker-argo]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/bootstrap/argocd/k3s/rabbitmq.yaml#L8
[broker-kustomize]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/platform/rabbitmq/kustomization.yaml#L11
[broker-job]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/platform/rabbitmq/provisioning-job.yaml#L19
[k3s-player-broker]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/apps/player/overlays/k3s/rabbitmq.yaml#L13
[k3s-leaderboard-data]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/apps/leaderboard/overlays/k3s/data-services.yaml#L20
[k3s-leaderboard-settings]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/apps/leaderboard/overlays/k3s/settings.yaml#L15
[k3s-jwt]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/apps/_components/keycloak-jwt/middleware.yaml#L1
[k3s-player-image]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/apps/player/overlays/k3s/kustomization.yaml#L24
[k3s-leaderboard-image]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/apps/leaderboard/overlays/k3s/kustomization.yaml#L21
[k3s-front-image]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/apps/frontend-public/overlays/k3s/kustomization.yaml#L13
[k3s-guide]: https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/c8b423b0a8cd9db886b7865d716c5885a59146f3/_docs/technical/mongodb-rabbitmq.md#L106
[front-readme]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/README.md
[front-stats]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/pages/leaderboard/statistics.vue#L13
[front-roster]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/components/PlayerStatistics.vue#L20
[front-loader]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/composables/useHeroStatistics.ts#L26
[front-api]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/api/leaderboardApi.ts#L38
[front-catalogue]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/statisticsCatalogue.ts#L34
[front-cards]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/components/HeroStatisticsGroups.vue#L24
[front-rules]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/statisticsRules.ts#L29
[front-view]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/components/HeroStatisticsView.vue#L9
[front-rank]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/components/LeaderboardView.vue#L31
[front-ssr]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/composables/usePublicRanking.ts#L9
[test-front]: https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/c36a6f54219cfb632966209fc4471a3734bbcf6f/app/features/leaderboard/tests/PlayerStatisticsPage.spec.ts#L77
