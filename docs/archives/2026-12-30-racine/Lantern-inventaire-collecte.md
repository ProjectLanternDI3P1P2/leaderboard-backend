# Lantern · Inventaire de collecte pour les 330 statistiques

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `Lantern-inventaire-collecte.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../passation/README.md) pour reprendre le service.

[Classeur filtrable](Lantern-inventaire-collecte.xlsx) · [Données structurées](Lantern-inventaire-collecte.json) · [Catalogue révisé](Lantern-statistiques.md) · [Revue des branches](Lantern-revue-dev.md)

**La première économie de travail consiste à conserver les faits déjà reçus avant leur agrégation.** Le départ d’un donjon contient sa date, le propriétaire de chaque héros et le groupe initial. La table de participation conserve les héros et les liens au run, mais perd la date de départ et la relation au propriétaire pour cette participation. Garder ces champs dès la première lecture permet de calculer ensuite durées, temps avant la première victoire et partenaires uniques sans relire MongoDB.

Ce document distingue les 17 messages du contrat commun, les autres échanges déjà codés, les lectures et calculs internes et les faits proposés. Les 69 fiches ne représentent donc pas 69 nouveaux événements à publier. Les références P, D, C, R, X et L désignent respectivement Player, Dungeon, Combat, Reward, Progression et Leaderboard. Progression est une responsabilité du service Leaderboard. Les noms des faits proposés et des tables cibles sont indicatifs.

**Périmètre de vérification.** Analyse du code, des définitions Protobuf, des projets de dépendances, de la topologie RabbitMQ et des configurations locales. Aucun relevé en production. « Collecte câblée » signifie qu’un producteur compatible et le chemin de collecte ont été trouvés. Ni le volume de messages reçus ni la complétude d’un environnement déployé ne sont certifiés. Références distantes et Azure Boards revérifiés le 23 décembre 2026. Voir les versions en fin de document.

**102 statistiques ont leurs entrées accessibles sans nouvel émetteur** pour les définitions retenues, dont 84 via SQL ou API et 18 à partir des événements bruts. Le catalogue recense 31 fonctions existantes et 79 calculables. L’écart de huit correspond à quatre mesures de score encore partielles et quatre agrégats par période nécessitant un calendrier. Une même statistique apparaît dans plusieurs équipes quand elle dépend de plusieurs sources.

## Comment utiliser l’inventaire

- Pour partir d’une statistique, rechercher sa clé dans **Statistiques**, lire le périmètre, la base et le complément nécessaire, puis retrouver ses références dans **Flux**. La colonne « Chemin » qualifie la disponibilité des entrées. L’état du catalogue révisé qualifie la fonctionnalité.
- Pour préparer un lot d’une squad, filtrer **Flux**, **Champs** et **Liens** sur cette squad. « Liens » énumère les dépendances directes. Les liens amont permettent aussi de retrouver les contrôles, alternatives et enrichissements sans les compter deux fois.
- Par exemple, pour `fastest_win`, D01 fournit la date de départ en brut et D02 la fin en SQL. Pour comparer équitablement les temps, ajouter à D01 la difficulté et la version du générateur. Pour `no_damage_wins`, il faut aussi les effets hors combat et une preuve que chaque combat et chaque phase du run ont été entièrement observés.

## Décisions prioritaires par squad

| Squad | Repères | Acquis | Prochaine donnée utile |
| --- | --- | --- | --- |
| Player | P01–P02, P05–P07, P14 | Entrées, sorties, profils actifs et départs horodatés. | Préciser phase et run dans P02. P15 pour les sélections. P03, P08–P11. Émettre la création du héros, les niveaux individuels avant et après run, les classes de départ, la fermeture des lobbies et le mode de formation. |
| Dungeon | D01–D02, D04–D05 | Roster et résultat. Les KO circulent vers Reward. Le coffre actuel omet son ouvreur. | Séparer groupe initial, départs et dernier état. Projeter le départ complet et la difficulté. Rendre les résolutions accessibles, ajouter l’ouvreur, les transitions, les visites individuelles, le plan et les effets hors combat. |
| Combat | C06, C12 | Le rapport gRPC contient la fin, les héros, leurs PV, leur mana et les KO. | Exclure les spectateurs. Priorité à C05 avec D04 pour les boss. Puis C01 et C07–C10 pour identifier combattants, commandes, tours et effets ordonnés. |
| Reward | R01, R03–R04, R06–R07, R15–R17 | XP directe et outbox spécialisées de coffre et d’inventaire. | R02, R04, R06–R09. Publier chaque attribution effective et adapter les opérations existantes avec run, acteur et identifiant d’usage. Séparer charges utilisées, recharges et gains de pile. |
| Progression | X01–X03 | Crédits réels, cumul, niveaux avant et après dans le registre du service Leaderboard. | Conserver le contexte R01 à réception et versionner la courbe. Rattacher les crédits au run sans double compte. |
| Leaderboard | L01, L04 | Publication courante, règles et agrégats du joueur. | Conserver les faits, périodes et relevés. Ajouter les preuves de complétude, le catalogue de règles et les attributions durables. |

## Où se trouvent les données des 330 statistiques ?

Une catégorie principale par statistique. La disponibilité des données ne signifie pas que le calcul est déjà implémenté.

| Chemin | Nombre | Interprétation |
| --- | --- | --- |
| SQL ou API | 84 | Données suffisantes pour la définition actuelle via SQL ou API, sous réserve de couverture. Le calcul peut rester à écrire. |
| Brut à projeter | 18 | Une information est dans les messages communs mais manque en détail en SQL. Projeter le brut une fois pour reprendre le passé. |
| Calcul local à créer | 20 | Calendrier, relevés, règles ou registre à mettre en place dans Leaderboard. Les succès héritent des dépendances de leur statistique. |
| Score partiel | 4 | Le score existe. Ses deux composantes de boss nécessitent une preuve supplémentaire pour une couverture complète. |
| Flux à adapter | 18 | Des données existent sur une autre liaison, en RPC ou dans une outbox spécifique. Les rendre exploitables. |
| Publication à activer | 36 | Le contrat commun prévoit le contenu principal. Publication conforme et parfois éligibilité à compléter. |
| Donnée à compléter | 132 | Au moins un fait ou champ supplémentaire est requis côté producteur ou au moment de la mesure. |
| Mécanique à confirmer | 18 | Fonctionnalité, règles ou confirmation de règlement à valider avant collecte. |

## Règles communes à toutes les fiches

### Ce que l’on reçoit

Les liaisons GitOps prévoient `player.events`, `dungeon.events`, `combat.events`, `rewards.events` et `progression.events` vers `leaderboard.raw-events` avec la clé `#`. Le collecteur archive le corps binaire reçu, y compris les messages invalides. Seuls les faits reconnus et valides entrent dans les calculs. Une liaison RabbitMQ ou un exemple de test ne prouve pas qu’un événement est publié.

| Référence | Ce qu’il faut conserver |
|---|---|
| E00 · GameEventEnvelope | `envelope_version`, `message_id`, `transaction_id`, `producer_squad`, `event_type`, `event_version`, `occurred_at`, `correlation_id` et `causation_id` facultatifs, puis exactement un contenu conforme. Acteur = `player_id`, `hero_id` et, si connu, `clan_id_at_occurrence`. |
| E01 · MessageEnvelopeMessage | Format distinct des outbox de coffre et d’inventaire. Un adaptateur ou une publication de collecte dédiée doit interpréter `type`, `version`, `occurred_at_utc`, `producer` et le contenu binaire. Garder une identité stable de fait lors de l’adaptation. |
| E02 · Réception MongoDB | Identifiant du reçu, octets d’origine, métadonnées extraites, date de réception, exchange, clé de routage, identifiant AMQP, indicateur de redélivrance, statut de lecture et erreurs. Aucune unité de gameplay ne se déduit du nombre de livraisons. |

**Sept publications communes repérées** sur les 17 du contrat. Player publie les entrées, sorties de lobby ou de donjon et suppressions de compte. Dungeon publie le départ et la clôture du donjon, sous réserve d’acteurs identifiables. Progression publie le crédit d’XP et la montée de niveau. Les dix autres messages ont un contrat prévu sans producteur conforme identifié. Les numéros de champ, types et options du contrat sont repris dans le classeur.

**Quatre vérifications à faire avant d’activer de nouveaux flux**

1. `dungeon.combat-resolved.v1` est destiné à Reward. Il comprend les combattants KO et couvre les défaites lorsque les propriétaires sont connus. `rewards.combat-xp.v1` est destiné à Leaderboard via une file distincte. Il ne couvre que les victoires avec gain pour les bénéficiaires retenus. Les deux messages échappent à la collecte brute commune. Ne jamais brancher un deuxième consommateur concurrent sur la file de Reward pour recopier le flux.
2. Le code source Reward inclut `combat.party_size`. Le projet Leaderboard référence Reward.Contracts 7.0.0, dont la bibliothèque locale ne fournit pas cet accesseur. D01 donne la taille initiale exacte. Les anciennes absences de `knocked_out` ou de taille restent inconnues pour un record historique. La valeur d’XP reçue intègre déjà la réduction de groupe de 15 % dans la formule actuelle.
3. Les écritures Reward de coffre, consommation et équipement utilisent E01. L’application configure la publication générique désactivée par défaut, indépendamment du traitement XP activé dans l’overlay k3s. Vérifier la configuration effective. La clé de coffre Dungeon est `dungeon.chest.opened.v1`. Une ouverture, une génération de butin, une réclamation et un transfert d’objet sont quatre faits différents.
4. Le validateur commun impose des GUID canoniques minuscules pour les chaînes hors `event_type`, des listes de messages non vides et des règles strictes de présence. Les nouveaux codes texte, listes scalaires, zéros légitimes et listes vides de bilan exigent une validation adaptée. Conserver les anciens numéros et versions lisibles. Un changement de sens impose une version distincte. Les types des champs proposés dans cet inventaire sont logiques et ne constituent pas un fichier Protobuf prêt à compiler.

### Détail des projections existantes

- **Héros.** La projection v7 expose six compteurs sur la fiche. P01 alimente `lobbies_joined`. D01 alimente `dungeons_started`, `runs_solo` et `runs_in_party`. Le rapprochement D01 et D02 fournit `games_completed` et `dungeons_completed`. La table `warehouse_run_participants` conserve génération, message, run, session, héros, indicateur de victoire, abandon, date de fin et étage final. Elle ne contient pas l’heure de départ.
- **Compte.** Le décodeur reconnaît les acteurs de tous les événements communs sauf P04. Le compteur d’actions conserve une contribution par joueur, type et message. Les valeurs sommées représentent le mana de C02, les quantités de C04 ou R02, les montants de R10 ou X01 et la différence de niveaux de X02. Les autres événements reconnus apportent une valeur numérique de zéro. Ce comportement du décodeur reste conditionné à la présence réelle des messages.
- **XP.** X03 conserve la preuve de crédit, X01 projette le cumul maximum publié et X02 la transition. Le registre ne conserve pas le contexte complet de R01. Pour un succès par combat, conserver aussi la référence du run, les montants et l’éligibilité. R01 et X01 ne constituent pas deux gains.
- **Profil.** P05 et P06 restituent la visibilité courante. P04 anonymise les données d’affichage puis déclenche une consolidation. Le profil de compte est une lecture de Player. Il n’est pas nécessaire de le dupliquer intégralement dans MongoDB.

### Conserver les faits sans multiplier les messages

- **Identités.** Normaliser `dungeon_id`, `run_id` et `dungeon_run_id` vers l’instance de run. Conserver la session séparément. Utiliser l’étage public à partir de 1. Les indices du modèle Dungeon et du coffre historique partent de 0. Une salle locale se repère par run, étage et identifiant local. Le niveau d’XP, le niveau de donjon du héros, la difficulté du run, l’étage et le NG+ du compte restent distincts.
- **Grain.** Une seule livraison peut porter plusieurs participants, actions ou effets. Conserver une ligne par entité pertinente et la référence au message. Un lot ordonné par combat ou étage réduit le trafic. Ne pas publier deux fois les mêmes compétences, objets ou effets sous deux noms. Le journal de combat doit pouvoir relier l’action à ses cibles et distinguer l’auteur de la cible, y compris pour un effet différé.
- **Joueurs et victoires.** Joindre les membres du départ au résultat du même run et de la même session. Un héros initial absent des vainqueurs a une partie terminée et une défaite personnelle. Un abandon reste une issue distincte. Un groupe de départ ne rétrécit pas pour le calcul solo/groupe. Conserver la présence au moment du combat et du résultat indépendamment des départs de lobby.
- **Score.** Par défaut, XP + 50 × victoires de donjon + 5 × boss + 2 × mini-boss. Les compteurs de boss ne sont pas prouvés par la victoire de donjon. Le chemin actuel ne crédite que C05, avec les participants qu’il reçoit. Pour l’activer, disposer de preuves d’acceptation, de confirmation Reward en cas de victoire et d’éligibilité par héros. Le RPC C06 renvoie seulement le statut de run. Si les identifiants de confirmation ne peuvent pas être fournis, faire évoluer le contrat et le projecteur explicitement.
- **Rejeu.** Dédupliquer la livraison sur `message_id`, sans effacer des faits différents d’une même transaction. Prévoir une contrainte métier par fait et ligne enfant. L’historique actuel distingue les messages terminaux distincts. Alerter en cas de terminaux contradictoires pour le même run avant de figer les statistiques. L’XP n’est créditée qu’une fois par couple combat et héros.
- **Temps et corrections.** Conserver date d’occurrence UTC, date d’ingestion, ordre serveur en cas d’égalité, version du contrat et version de règle. Attribuer une victoire à la clôture, un boss à la fin acceptée du combat et l’XP à la date métier de son crédit. Appliquer les périodes avec début inclus et fin exclue. En cas d’arrivée tardive, recalculer les parties et périodes touchées ainsi que les séries ultérieures du héros. Garder la dernière génération complète visible.
- **Absence prouvée.** D14 déclare les combats et séquences Dungeon attendus. C10 clôture chaque journal de combat, R13 les opérations d’inventaire et L08 compare les identités ou séquences distinctes, les volumes et les révisions. Exiger seulement les flux utiles au défi. Refuser un succès « sans » si la couverture est absente, incomplète ou tardive. Un héros terminant à 100 % de PV a pu être blessé puis soigné.
- **Permanence.** Isoler le registre des succès des projections recalculables. Préserver la date initiale, la version de règle et la preuve, même après retrait d’une règle. La collecte requise par un succès dépend aussi de la clé mesurée. Par exemple, une règle sur les coups critiques utilise C01 et C08 en plus de L05 à L07.
- **Visibilité.** Utiliser les identifiants internes dans les faits et les noms actuels uniquement dans les vues autorisées. Ne pas recopier courriels, identités d’authentification, codes d’invitation, clés client en clair ou graines dans les tableaux publics. Réconcilier profils actifs, coéquipiers publics et retraits de compte. Garder portefeuilles et mesures privées hors des classements publics.

### Contrôles sur les nouvelles branches

- **Changement de héros.** Un joueur qui rejoint avec A, sélectionne B et lance la partie garde son ancienneté. P01 crédite une entrée à A, D01 un départ à B. Mesurer l’attente du joueur en joignant sur la session et le joueur. P15 est utile uniquement pour reconstituer le détail des sélections.
- **Départs individuels.** Conserver le groupe initial D01 et des intervalles de présence par héros. P14 explique le retrait, P02 doit préciser sa phase. Les horodatages permettent une estimation historique. Classer les ambiguïtés comme inconnues. Le dernier vivant qui part peut laisser un groupe de fantômes et entraîner une défaite collective.
- **Issue personnelle.** La projection rapproche D01 et D02 sans filtre de départ individuel. Un sortant reste compté à la clôture. L’ADR-GLOB-015 au statut Proposed recommande au contraire de retirer cette participation du compteur games_completed. Décider du traitement futur des sorties avant de modifier les dénominateurs et séries. Versionner ce choix et conserver les résultats d’origine.
- **Combat et observation.** C12 distingue les droits d’observation et les combattants. Un joueur KO pendant un combat y a participé. Spectateur au suivant, il ne contribue plus au nombre de combats joués. Les mouvements de fantômes sont exclus de la découverte.
- **Inventaire.** Un débit R07 peut correspondre à une charge de fiole. R15 remplit une pile par run, R16 et R17 documentent les demandes d’usage. Dédupliquer les débits confirmés par use_id. Pour un succès sans consommable, attendre R13, D14 et le contrôle L08.
- **Piles.** Une seule pile par objet empilable, capacité 32. Compter la quantité créditée sur chaque ligne persistée avec un identifiant unique. Deux crédits sur une même instance restent deux lignes. Un coffre refusé ne donne aucun crédit.

### Reprise initiale et limites

1. **Réutiliser le SQL et les API** pour les participations, résultats, crédits, agrégats et profils actuels. Un profil actuel ne prouve pas la classe ou le clan lors d’une partie ancienne.
2. **Projeter une fois les reçus utiles** si l’on veut aussi l’historique des dates de départ, des propriétaires par run, des créateurs et des motifs de départ. Conserver ensuite les faits normalisés en SQL indépendamment de la version des compteurs. Alimenter ces faits et leur point de reprise dans la même transaction, puis recalculer les agrégats sur ces lignes. Une nouvelle formule ne doit pas nécessiter de décoder MongoDB.
3. **Vérifier la rétention chez le producteur.** Reward conserve le contenu sérialisé du tirage dans CombatXpRoll. Une reprise contrôlée peut restituer certaines difficultés ou certains étages des combats gagnés disponibles. Elle ne couvre pas les défaites et ne doit pas relancer le crédit d’XP. Ne pas présumer que des messages d’outbox déjà publiés ou des journaux de diagnostic sont encore disponibles.
4. **Dater la disponibilité** pour chaque statistique. Si aucune source fiable ne contient un fait ancien, commencer la mesure à la première couverture complète et laisser l’historique antérieur inconnu. Ne pas récompenser rétroactivement une absence non prouvée.

## Inventaire par squad

[Player (15)](#p01) · [Dungeon (14)](#d01) · [Combat (12)](#c01) · [Reward (17)](#r01) · [Progression (3)](#x01) · [Leaderboard (8)](#l01)

Le préfixe reply. distingue les réponses gRPC des requêtes dans P14, C12, R15 à R17. Les chemins avec [] représentent les éléments répétés. Les champs proposés donnent le schéma logique minimal à conserver en plus de l’enveloppe et des champs existants. Certains sont déjà connus du producteur. Les fiches de référentiels, API et tables locales peuvent rester internes. Les numéros de statistiques sont ceux de la feuille Statistiques.

### Player

<a id="p01"></a>
#### P01 · player.game-session-participant-joined.v1 · ParticipantJoined

**Collecte câblée** · Entrée confirmée, créateur inclus.

- **Existant.** Compteur par héros et agrégat joueur. is_creator, date et session par entrée restent dans le brut. Le héros est celui de l’entrée.
- **Champs du contrat ou de la lecture**   `game_session_id`, `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `is_creator`
- **Travail proposé.** Projeter chaque entrée. Pour distinguer nouvelle entrée et répétition, conserver transaction_id de transition et l’ordre métier.
- **Champs à ajouter ou à matérialiser**   `transition_seq`, `origin`
- **Clé métier**   session + héros + transition  ·  **Cible proposée**   `session_transition`
- **Statistiques**   112, 113, 114, 115, 116, 117, 119, 120
- **Sources**   [LobbyEventMessages.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/LobbyEventMessages.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="p02"></a>
#### P02 · player.game-session-participant-left.v1 · ParticipantLeft

**Collecte câblée** · Sortie, exclusion du lobby ou départ individuel pendant le donjon.

- **Existant.** LeaveLobby, KickMember et LeaveRun utilisent ce flux. Le motif volontaire ne distingue pas la phase. La date de l’enveloppe, le motif et la session sont dans le brut.
- **Champs du contrat ou de la lecture**   `game_session_id`, `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `reason`
- **Travail proposé.** Coder la phase autoritaire et le run si actif. Garder la date métier de transition et son ordre. Séparer abandon collectif, départ individuel et fermeture du lobby.
- **Champs à ajouter ou à matérialiser**   `phase`, `run_id`, `effective_at`, `transition_seq`
- **Clé métier**   session + héros + transition  ·  **Cible proposée**   `session_transition`
- **Statistiques**   106, 117, 118, 120
- **Sources**   [LobbyEventMessages.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/LobbyEventMessages.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="p03"></a>
#### P03 · player.hero-created.v1 · HeroCreated

**Contrat seul** · Création persistée.

- **Existant.** Décodeur capable de créer un héros de niveau 1. Pas d’émetteur repéré. first_seen_at peut être la première XP.
- **Champs du contrat ou de la lecture**   `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `hero_class_id`
- **Travail proposé.** Publier depuis Player avec occurred_at égal à Hero.CreatedAt et la classe initiale. Initialiser les héros existants depuis Player avec provenance.
- **Champs à ajouter ou à matérialiser**   `initial_dungeon_level`
- **Clé métier**   hero_id  ·  **Cible proposée**   `hero_history`
- **Statistiques**   5, 75
- **Sources**   [Hero.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Domain/Entities/Hero.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="p04"></a>
#### P04 · player.account-deleted.v1 · PlayerAccountDeleted

**Collecte câblée** · Suppression de compte.

- **Existant.** Déclenche une anonymisation et une consolidation, hors compteur d’actions.
- **Champs du contrat ou de la lecture**   `player_id`
- **Travail proposé.** Répercuter la visibilité sur les nouvelles vues et les relevés publics. N’ajouter aucune identité externe.
- **Clé métier**   player_id + message_id  ·  **Cible proposée**   `visibility`
- **Statistiques**   Contrôle de visibilité · 6-11,301-302,307-313
- **Sources**   [DeleteAccountCommand.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/PlayerUseCase/DeleteAccount/DeleteAccountCommand.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="p05"></a>
#### P05 · POST /internal/hero-ranking-profiles

**API consultée** · Publication du classement, lots de héros.

- **Existant.** Lecture de HeroId, Name, ClassCode, PlayerName et PublicHandle. Enrichit le classement. La réponse courante ne donne pas la classe historique.
- **Champs du contrat ou de la lecture**   `HeroId`, `Name`, `ClassCode`, `PlayerName`, `PublicHandle`
- **Travail proposé.** Garder les noms dans la vue publique actualisable. Conserver la classe à la date du départ via P09.
- **Clé métier**   hero_id  ·  **Cible proposée**   `hero_current`
- **Statistiques**   6, 7, 8, 9, 10, 11, 21, 268, 309, 310
- **Sources**   [PlayerHeroProfilesClient.cs](../../../Leaderboard.Infrastructure/ExternalServices/PlayerHeroProfilesClient.cs)

<a id="p06"></a>
#### P06 · GET /api/player/v1/players/{ref}/public-profile

**API consultée** · Lecture à la demande du profil actif.

- **Existant.** Leaderboard lit PlayerId, DisplayName, PublicHandle, NewGamePlusLevel, Heroes avec HeroId, Name, ClassName, Level et CompletedSessionCount. Nombre et niveau max dérivables du roster actif.
- **Champs du contrat ou de la lecture**   `PlayerId`, `DisplayName`, `PublicHandle`, `NewGamePlusLevel`, `Heroes[].HeroId`, `Heroes[].Name`, `Heroes[].ClassName`, `Heroes[].Level`, `Counters.CompletedSessionCount`
- **Travail proposé.** Garder la liste active comme autorité. CompletedSessionCount ne vise que le statut Completed. Utiliser P05 pour le code de classe.
- **Clé métier**   player_id + hero_id  ·  **Cible proposée**   `profile_current`
- **Statistiques**   301, 302, 307, 308, 309, 310, 311, 312, 313
- **Sources**   [PlayerHeroProfilesClient.cs](../../../Leaderboard.Infrastructure/ExternalServices/PlayerHeroProfilesClient.cs)

<a id="p07"></a>
#### P07 · GET /internal/game-sessions/{sessionId}/runs/{runId}/departures

**API consultée** · Vérification avant attribution d’XP.

- **Existant.** Dictionnaire hero_id vers left_at. Les départs strictement antérieurs à la fin du combat excluent le crédit. Player exclut les LeftAt égaux ou postérieurs à la fin de session. Cette réponse ne constitue pas un historique local.
- **Champs du contrat ou de la lecture**   `hero_id`, `departure_at`
- **Travail proposé.** Persister la décision et sa date de référence si une preuve est requise. Distinguer heure de départ et heure de réception.
- **Champs à ajouter ou à matérialiser**   `left_at`, `eligibility_checked_at`, `reason`
- **Clé métier**   session + run + héros  ·  **Cible proposée**   `participation_check`
- **Statistiques**   106, 118, 126, 128, 132, 134, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 159, 160, 161, 166, 211, 212, 223, 320
- **Sources**   [CombatXpLedger.cs](../../../Leaderboard.Infrastructure/Persistence/CombatXpLedger.cs)

<a id="p08"></a>
#### P08 · LobbyClosed

**Proposé** · Clôture du lobby, avec ou sans lancement.

- **Existant.** Player possède le cycle de session. Pas de fait terminal complet de lobby dans la collecte.
- **Travail proposé.** Émettre un motif explicite y compris annulation, échec et expiration pour figer le dénominateur des conversions.
- **Champs à ajouter ou à matérialiser**   `game_session_id`, `closed_at`, `outcome`, `run_id`, `transition_seq`
- **Clé métier**   session + transition  ·  **Cible proposée**   `lobby_closure`
- **Statistiques**   119
- **Sources**   [GameSession.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Domain/Entities/GameSession.cs)

<a id="p09"></a>
#### P09 · RunRosterFrozen

**Proposé** · Démarrage effectif, une ligne par héros initial.

- **Existant.** Player connaît la classe et DungeonLevelAtStart. DungeonRunStarted ne les véhicule pas.
- **Travail proposé.** Envoyer ces paramètres à Dungeon pour enrichir D01, ou publier ce complément une fois. Éviter deux rosters concurrents.
- **Champs à ajouter ou à matérialiser**   `run_id`, `game_session_id`, `hero_id`, `player_id`, `class_code`, `dungeon_level_at_start`, `hero_level_at_start`, `origin`, `matchmaking_group_id`, `clan_id_at_start`
- **Clé métier**   run + héros  ·  **Cible proposée**   `run_roster`
- **Statistiques**   86, 87, 108, 109, 123, 124
- **Sources**   [StartSessionCommandHandler.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/StartSession/StartSessionCommandHandler.cs)

<a id="p10"></a>
#### P10 · DungeonProgressRecorded

**Proposé** · Clôture validée par Player pour chaque membre, éligible ou non.

- **Existant.** DungeonLevelAtStart et DungeonLevelAfter existent dans Player. Le compte NG+ est différent.
- **Travail proposé.** Publier aussi les progressions nulles et leur motif. Importer le niveau actuel du héros pour le point de départ.
- **Champs à ajouter ou à matérialiser**   `run_id`, `game_session_id`, `hero_id`, `dungeon_level_before`, `dungeon_level_after`, `eligible`, `reason`, `effective_at`
- **Clé métier**   run + héros  ·  **Cible proposée**   `dungeon_progress`
- **Statistiques**   80, 89
- **Sources**   [CloseEndedRunCommandHandler.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/CloseEndedRun/CloseEndedRunCommandHandler.cs)

<a id="p11"></a>
#### P11 · MatchmakingEntryResolved

**Proposé** · Une recherche terminée.

- **Existant.** Entrée, sortie, statut, rang et groupe existent côté Player. Le simple ParticipantJoined ne distingue pas le matchmaking.
- **Travail proposé.** Publier une décision finale par recherche, aussi si annulée ou expirée. Relier la formation à la session.
- **Champs à ajouter ou à matérialiser**   `queue_entry_id`, `hero_id`, `entered_at`, `resolved_at`, `outcome`, `group_id`, `game_session_id`, `rank_at_entry`
- **Clé métier**   queue_entry_id  ·  **Cible proposée**   `matchmaking`
- **Statistiques**   122
- **Sources**   [MatchmakingQueueEntry.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Domain/Entities/MatchmakingQueueEntry.cs)

<a id="p12"></a>
#### P12 · ClanMembershipChanged

**Futur** · Entrée, changement ou sortie de clan.

- **Existant.** Actor.clan_id_at_occurrence est optionnel. Les émetteurs observés ne le remplissent pas.
- **Travail proposé.** Versionner les appartenances par intervalle et renseigner le clan au moment de chaque fait. Différencier sans clan et information inconnue.
- **Champs à ajouter ou à matérialiser**   `hero_id`, `player_id`, `clan_id`, `effective_at`, `membership_seq`, `known`
- **Clé métier**   héros + date effective + séquence  ·  **Cible proposée**   `clan_membership`
- **Statistiques**   315, 316, 317, 318, 319, 320, 321, 322
- **Sources**   [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="p13"></a>
#### P13 · HeroVisibilityChanged

**Proposé** · Suppression, restauration ou changement de visibilité.

- **Existant.** La réconciliation des profils actifs via P05 et P06 signale les disparitions. Pas de suppression individuelle dans le contrat commun.
- **Travail proposé.** Facultatif pour accélérer la mise à jour. Conserver la réconciliation. Aucun pseudonyme dans les faits immuables.
- **Champs à ajouter ou à matérialiser**   `hero_id`, `player_id`, `visible`, `effective_at`, `revision`
- **Clé métier**   héros + version  ·  **Cible proposée**   `visibility`
- **Statistiques**   Réconciliation optionnelle · 6-11,301-302,307-313
- **Sources**   [Hero.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Domain/Entities/Hero.cs)

<a id="p14"></a>
#### P14 · gRPC LeaveDungeonRun · LeaveDungeonRunRequest

**Autre flux** · Retrait d’un membre hors combat en partie active ou en pause.

- **Existant.** Player demande le retrait à Dungeon avant P02. left vaut faux si le run est déjà terminé. Le propriétaire passe par l’abandon collectif.
- **Champs du contrat ou de la lecture**   `game_session_id`, `run_id`, `player_id`, `reply.left`
- **Travail proposé.** Après confirmation, enrichir P02 avec le héros, le run et la date. Ne pas compter les appels ou leurs répétitions comme sorties. Conserver la taille initiale.
- **Champs à ajouter ou à matérialiser**   `transition_id`, `hero_id`, `effective_at`
- **Clé métier**   run + joueur  ·  **Cible proposée**   `session_transition`
- **Statistiques**   Confirmation de retrait · 28-31,106-107,118
- **Sources**   [LeaveRunCommand.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/LeaveRun/LeaveRunCommand.cs) · [dungeon_run_v1.proto](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Contracts/Protos/dungeon_run_v1.proto)

<a id="p15"></a>
#### P15 · LobbyHeroChanged

**Proposé** · Changement de héros confirmé dans le lobby.

- **Existant.** Player remplace le héros, conserve JoinedAt et consigne HeroChanged. Aucun nouveau ParticipantJoined. Le joueur reste dans le lobby.
- **Travail proposé.** Garder le changement si l’on veut reconstituer le temps par héros sélectionné ou comparer sélection et départ. Pour le temps par joueur au lancement, P01 et D01 suffisent avec les sorties P02.
- **Champs à ajouter ou à matérialiser**   `game_session_id`, `player_id`, `previous_hero_id`, `hero_id`, `changed_at`, `transition_seq`
- **Clé métier**   session + joueur + transition  ·  **Cible proposée**   `session_transition`
- **Statistiques**   Détail optionnel des sélections · 112-120
- **Sources**   [ChangeSessionHeroCommandHandler.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/ChangeSessionHero/ChangeSessionHeroCommandHandler.cs)

### Dungeon

<a id="d01"></a>
#### D01 · dungeon.dungeon-run-started.v1 · DungeonRunStarted

**Collecte câblée** · Run créé et propriétaires connus.

- **Existant.** Départ et taille via participants, identifiants de héros dans warehouse_run_participants. Date de départ et propriétaire par participation non conservés dans cette table. Étage initial public à base 1.
- **Champs du contrat ou de la lecture**   `dungeon_id`, `game_session_id`, `initial_floor_number`, `participants[].player_id`, `participants[].hero_id`, `participants[].clan_id_at_occurrence`
- **Travail proposé.** Projeter occurred_at comme started_at, player_id par participant et étage initial. Ajouter difficulté figée, taille de carte et version. Relier P09.
- **Champs à ajouter ou à matérialiser**   `dungeon_level`, `generator_version`, `floor_count`, `room_count`, `ruleset_version`
- **Clé métier**   dungeon_id = run_id + game_session_id + hero_id  ·  **Cible proposée**   `run_start + run_roster`
- **Statistiques**   1, 4, 12, 13, 14, 16, 17, 18, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 61, 62, 63, 67, 68, 69, 76, 77, 78, 79, 81, 82, 83, 84, 85, 86, 87, 88, 90, 91, 92, 93, 94, 95, 96, 97, 98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 117, 118, 119, 120, 123, 124, 158, 223, 228, 229, 238, 242, 247, 248, 249, 251, 276, 277, 285, 286, 287, 309, 310, 313, 314, 315, 316, 317, 318, 319, 321, 322
- **Sources**   [DungeonRunStartedMessage.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Features/DungeonRunUseCase/CreateDungeonRun/DungeonRunStartedMessage.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="d02"></a>
#### D02 · dungeon.dungeon-run-ended.v1 · DungeonRunEnded

**Collecte câblée** · Fin gagnée, perdue ou abandonnée, hors run sans propriétaires connus.

- **Existant.** Fin, étage, abandon, victoire et héros sont conservés. Une victoire ne liste que les survivants. Défaite et abandon listent les participants encore présents. Un sortant peut donc manquer dans les trois cas.
- **Champs du contrat ou de la lecture**   `dungeon_id`, `game_session_id`, `outcome`, `final_floor_number`, `participants[].player_id`, `participants[].hero_id`, `participants[].clan_id_at_occurrence`
- **Travail proposé.** Garder le résultat collectif et les gagnants, puis joindre D01. Contrôler les terminaux contradictoires. Joindre les départs confirmés et le dernier état individuel au bilan de couverture.
- **Champs à ajouter ou à matérialiser**   `completion_revision`, `terminal_combat_id`, `coverage_id`
- **Clé métier**   run + session + message terminal + héros  ·  **Cible proposée**   `run_result + hero_run_result`
- **Statistiques**   1, 4, 12, 13, 14, 16, 17, 18, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 61, 62, 63, 67, 68, 69, 76, 77, 78, 79, 82, 84, 85, 86, 87, 88, 93, 94, 95, 96, 97, 98, 99, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 124, 238, 242, 247, 248, 251, 266, 276, 277, 285, 286, 287, 310, 313, 318, 319
- **Sources**   [DungeonRunEndedMessage.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Features/DungeonRunUseCase/DungeonRunEndedMessage.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="d03"></a>
#### D03 · dungeon.floor-entered.v1 · FloorEntered

**Contrat seul** · Changement d’étage appliqué.

- **Existant.** Contrat sans émetteur identifié. Le dernier étage collectif ne prouve pas l’arrivée individuelle en vie.
- **Champs du contrat ou de la lecture**   `dungeon_id`, `game_session_id`, `from_floor_number`, `to_floor_number`, `participants[].player_id`, `participants[].hero_id`, `participants[].clan_id_at_occurrence`, `transition_id`
- **Travail proposé.** Publier à chaque transition, préciser le statut de chaque héros. Inclure l’étage initial par D01.
- **Champs à ajouter ou à matérialiser**   `participants[].is_ghost`, `transition_seq`
- **Clé métier**   transition_id + héros  ·  **Cible proposée**   `floor_transition`
- **Statistiques**   227, 228, 229, 249
- **Sources**   [DungeonRun.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Entities/DungeonRun.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="d04"></a>
#### D04 · dungeon.combat-resolved.v1 · CombatResolved

**Autre flux** · Résultat accepté, victoires et défaites.

- **Existant.** Dungeon envoie directement à Reward via dungeon.progression. KO, étage, difficulté, heure, taille initiale et combattants existent. Un spectateur du combat reste hors de son effectif. Pas de collecte brute de ce message par Leaderboard.
- **Champs du contrat ou de la lecture**   `message_id`, `combat_id`, `run_id`, `game_session_id`, `dungeon_level`, `floor`, `occurred_at`, `participants[].player_id`, `participants[].hero_id`, `participants[].knocked_out`, `won`, `party_size`
- **Travail proposé.** Créer une copie de collecte compatible sur l’acceptation ou un adaptateur dédié. Conserver les perdants. Garantir la présence explicite du statut KO et le lien avec C05.
- **Champs à ajouter ou à matérialiser**   `encounter_id`, `dungeon_acceptance_id`, `resolution_seq`, `participants[].state_known`, `time_origin`
- **Clé métier**   combat_id + héros  ·  **Cible proposée**   `combat_acceptance + combat_hero`
- **Statistiques**   106, 125, 126, 127, 128, 129, 130, 131, 132, 133, 134, 135, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 159, 160, 161, 166, 185, 194, 211, 212, 223, 320
- **Sources**   [CombatResolvedMessage.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Features/EncounterUseCase/ResolveEncounter/CombatResolvedMessage.cs) · [combat_resolved_v1.proto](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Contracts/Protos/combat_resolved_v1.proto)

<a id="d05"></a>
#### D05 · dungeon.chest.opened.v1 · ChestOpened

**Format distinct** · Ouverture confirmée, une seule pour le groupe.

- **Existant.** MessageEnvelopeMessage spécifique. Héros connu dans le handler mais absent du message. floor interne à base 0. Le seed ne remplace pas l’identité de l’ouvreur.
- **Champs du contrat ou de la lecture**   `run_id`, `game_session_id`, `seed`, `floor`, `element_id`, `opened_at_utc`
- **Travail proposé.** Adapter à GameEventEnvelope. Joindre l’ouvreur vivant, normaliser floor + 1, mapper element_id vers chest_id. Liaison Reward via run et coffre.
- **Champs à ajouter ou à matérialiser**   `opener_hero_id`, `opener_player_id`, `floor_number`, `room_key`, `command_id`
- **Clé métier**   run + étage + element_id  ·  **Cible proposée**   `chest_open`
- **Statistiques**   245, 246, 247, 248
- **Sources**   [ChestOpenedMessageFactory.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Messaging/ChestOpenedMessageFactory.cs) · [dungeon_events_v1.proto](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Contracts/Protos/dungeon_events_v1.proto)

<a id="d06"></a>
#### D06 · FloorLayoutPublished

**Proposé** · Une carte générée par étage.

- **Existant.** Dungeon connaît les salles, types, modèles, éléments et portes. Aucune projection de la carte.
- **Travail proposé.** Figer les dénominateurs et l’accessibilité. Conserver les identifiants locaux, sans publier la graine aux joueurs.
- **Champs à ajouter ou à matérialiser**   `run_id`, `floor_number`, `generator_version`, `rooms[].room_key`, `rooms[].type`, `rooms[].template_id`, `rooms[].accessible`, `chests[].chest_id`, `chests[].accessible`, `traps_active`
- **Clé métier**   run + étage + version  ·  **Cible proposée**   `floor_layout`
- **Statistiques**   231, 232, 233, 234, 236, 237, 238, 247, 248, 251
- **Sources**   [RoomType.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Enums/RoomType.cs)

<a id="d07"></a>
#### D07 · RoomEntered

**Proposé** · Entrée physique de chaque héros, apparition incluse.

- **Existant.** La découverte collective ne désigne pas le héros qui a visité une salle.
- **Travail proposé.** Enregistrer chaque entrée validée, ou la première par salle pour le périmètre actuel. Déduire type et variante de D06.
- **Champs à ajouter ou à matérialiser**   `run_id`, `floor_number`, `hero_id`, `room_key`, `movement_seq`, `is_ghost`, `entry_kind`
- **Clé métier**   run + étage + héros + séquence  ·  **Cible proposée**   `room_visit`
- **Statistiques**   230, 231, 232, 233, 234, 235, 236, 237, 238
- **Sources**   [DungeonRun.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Entities/DungeonRun.cs)

<a id="d08"></a>
#### D08 · MovementApplied

**Proposé** · Pas validé ou lot ordonné de pas.

- **Existant.** Position connue par héros dans Dungeon. Un fantôme se déplace sans révéler la carte. Pas de mouvement pendant le combat. Aucune série analytique individuelle.
- **Travail proposé.** Par lot, conserver les pas ou les premières cases et totaux exacts par étage. Isoler apparition, téléportation et fantômes.
- **Champs à ajouter ou à matérialiser**   `run_id`, `hero_id`, `floor_number`, `steps[].seq`, `steps[].x`, `steps[].y`, `steps[].kind`, `steps[].is_ghost`
- **Clé métier**   run + héros + mouvement  ·  **Cible proposée**   `movement`
- **Statistiques**   239, 240, 241, 242
- **Sources**   [RunParticipant.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Entities/RunParticipant.cs)

<a id="d09"></a>
#### D09 · EncounterTriggered

**Proposé** · Rencontre ouverte, y compris gardien.

- **Existant.** RunEncounter connaît étage, salle, déclencheur, éléments et combat. Pas de crédit individuel de déclenchement dans la collecte.
- **Travail proposé.** Ajouter l’initiateur, les silhouettes de carte et le rôle du gardien. Lier combat_id via D04 si attribué plus tard.
- **Champs à ajouter ou à matérialiser**   `run_id`, `encounter_id`, `floor_number`, `room_key`, `initiator_hero_id`, `trigger`, `guardian_role`, `mobs[].element_id`, `mobs[].kind`
- **Clé métier**   run + encounter_id  ·  **Cible proposée**   `encounter`
- **Statistiques**   160, 161, 243, 244
- **Sources**   [RunEncounter.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Entities/RunEncounter.cs)

<a id="d10"></a>
#### D10 · GateReached

**Proposé** · Arrivée d’un héros à la porte.

- **Existant.** AtGate est un état local, sans ordre analytique.
- **Travail proposé.** Ordonner les arrivées des vivants par séquence de serveur, puis associer la transition.
- **Champs à ajouter ou à matérialiser**   `run_id`, `hero_id`, `floor_number`, `gate_seq`, `is_ghost`, `transition_id`
- **Clé métier**   run + étage + héros + séquence  ·  **Cible proposée**   `gate_visit`
- **Statistiques**   249
- **Sources**   [RunParticipant.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Entities/RunParticipant.cs)

<a id="d11"></a>
#### D11 · ExplorationEffectApplied

**Proposé** · Effet hors combat sur un héros.

- **Existant.** Dungeon gère les PV et le mana courants. Une variation nette masque les soins et les blessures successifs.
- **Travail proposé.** Émettre chaque effet appliqué, y compris régénération, avant toute compensation. Relier une potion au débit Reward.
- **Champs à ajouter ou à matérialiser**   `run_id`, `effect_id`, `hero_id`, `floor_number`, `source_kind`, `use_id`, `hp_before`, `hp_after`, `mana_before`, `mana_after`, `seq`
- **Clé métier**   run + effect_id  ·  **Cible proposée**   `exploration_effect`
- **Statistiques**   286, 287
- **Sources**   [RunParticipant.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Entities/RunParticipant.cs)

<a id="d12"></a>
#### D12 · TrapTriggered

**Futur** · Activation confirmée d’un piège.

- **Existant.** Type de décor présent. Aucun déclenchement avec effet exploitable identifié.
- **Travail proposé.** Distinguer présence, déclenchement et dégâts. Référencer l’effet D11 une seule fois.
- **Champs à ajouter ou à matérialiser**   `run_id`, `hero_id`, `floor_number`, `trap_id`, `activation_seq`, `effect_id`
- **Clé métier**   run + trap_id + activation_seq  ·  **Cible proposée**   `trap_trigger`
- **Statistiques**   250, 251
- **Sources**   [ElementType.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Enums/ElementType.cs)

<a id="d13"></a>
#### D13 · RunActivityIntervalClosed

**Proposé** · Intervalle d’activité serveur par héros.

- **Existant.** Les dates de début et fin donnent un temps écoulé uniquement.
- **Travail proposé.** Définir pause, attente et inactivité avec Player. Intervalles disjoints et fin forcée à la clôture.
- **Champs à ajouter ou à matérialiser**   `run_id`, `hero_id`, `interval_seq`, `started_at`, `ended_at`, `state`, `policy_version`
- **Clé métier**   run + héros + interval_seq  ·  **Cible proposée**   `activity_interval`
- **Statistiques**   55
- **Sources**   [GameSession.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Domain/Entities/GameSession.cs)

<a id="d14"></a>
#### D14 · RunEvidenceClosed

**Proposé** · Bilan de complétude d’un run par héros.

- **Existant.** La clôture D02 seule ne garantit pas la réception des autres flux.
- **Travail proposé.** Déclarer les séquences et combats attendus par héros, avec dernier état et motif de sortie. Leaderboard rapproche avec C10 et R13. Réviser en cas de correction.
- **Champs à ajouter ou à matérialiser**   `run_id`, `hero_id`, `revision`, `final_state`, `presence_until`, `exit_reason`, `expected_combat_ids`, `streams[].kind`, `streams[].count`, `streams[].last_seq`, `coverage_start`, `complete`
- **Clé métier**   run + héros + révision  ·  **Cible proposée**   `run_coverage`
- **Statistiques**   106, 236, 237, 238, 242, 247, 248, 251, 277, 285, 286, 287
- **Sources**   [DungeonRunEndedMessage.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Features/DungeonRunUseCase/DungeonRunEndedMessage.cs)

### Combat

<a id="c01"></a>
#### C01 · combat.combat-started.v1 · CombatStarted

**Contrat seul** · Activation et état initial persistés.

- **Existant.** CombatInstance sépare combattants et spectateurs. Exclure les spectateurs des effectifs, tours, récompenses et victoires. Contrat de collecte sans publication repérée.
- **Champs du contrat ou de la lecture**   `combat_id`, `dungeon_id`, `game_session_id`, `room_id`, `participants[].player_id`, `participants[].hero_id`, `participants[].clan_id_at_occurrence`, `monsters[].monster_instance_id`, `monsters[].monster_type_id`, `monsters[].level`, `monsters[].rank`
- **Travail proposé.** Relier fighter_id temporaire au héros ou monstre. Mapper la salle locale entière vers le GUID requis, ou convenir d’une version compatible. Conserver les PV max et initiaux.
- **Champs à ajouter ou à matérialiser**   `encounter_id`, `floor_number`, `room_key`, `encounter_type`, `fighters[].fighter_id`, `fighters[].entity_id`, `fighters[].kind`, `fighters[].hp_start`, `fighters[].hp_max`, `fighters[].mana_start`, `fighters[].mana_max`
- **Clé métier**   combat_id + fighter_id  ·  **Cible proposée**   `combat_start + fighter`
- **Statistiques**   142, 145, 146, 162, 163, 164, 165, 167, 169, 170, 171, 187, 188, 189, 190, 191, 192, 193, 194, 195, 196, 197, 198, 199, 200, 201, 202, 203, 204, 205, 206, 207, 208, 209, 210, 211, 212, 213, 214, 215, 216, 217, 218, 219, 220, 221, 222, 223, 224, 225, 226, 286, 287
- **Sources**   [CombatInstance.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/Entities/CombatInstance.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="c02"></a>
#### C02 · combat.skill-used.v1 · SkillUsed

**Contrat seul** · Compétence réellement exécutée.

- **Existant.** Contrat avec coût et résolutions. FighterAbility expose un code. Le contrat demande un skill_id GUID.
- **Champs du contrat ou de la lecture**   `combat_id`, `command_id`, `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `skill_id`, `turn_number`, `targets[].hero_id`, `targets[].monster_instance_id`, `targets[].resolution`, `mana_spent`
- **Travail proposé.** Établir la correspondance stable code et identifiant. Relier à C07. Une commande, plusieurs cibles. Ne compter qu’une exécution.
- **Champs à ajouter ou à matérialiser**   `skill_code`, `category`, `target_mode`, `action_seq`, `skill_version`
- **Clé métier**   combat + command_id + cible  ·  **Cible proposée**   `skill_use + skill_target`
- **Statistiques**   174, 175, 176, 177, 178, 179, 180, 181, 182, 183, 184, 185, 196, 197, 198, 222
- **Sources**   [FighterAbility.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/ValueObjects/FighterAbility.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="c03"></a>
#### C03 · combat.combat-ended.v1 · CombatResult

**Contrat seul** · Combat terminal enregistré dans Combat.

- **Existant.** Contrat uniquement. Le chemin réel passe par C06. Résultat provisoire vis-à-vis de Dungeon.
- **Champs du contrat ou de la lecture**   `combat_id`, `dungeon_id`, `game_session_id`, `outcome`, `participants[].player_id`, `participants[].hero_id`, `participants[].clan_id_at_occurrence`, `monster_results[].monster.monster_instance_id`, `monster_results[].monster.monster_type_id`, `monster_results[].monster.level`, `monster_results[].monster.rank`, `monster_results[].outcome`, `started_at`, `turn_count`, `ended_at`
- **Travail proposé.** Facultatif si C05 conserve le détail complet. Ne jamais additionner ses morts ou victoires à C05.
- **Clé métier**   combat_id  ·  **Cible proposée**   `combat_pending`
- **Statistiques**   Précurseur, ne pas sommer · 136-140,147-159
- **Sources**   [CombatResultReporter.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Application/Services/CombatResultReporter.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="c04"></a>
#### C04 · combat.consumable-used.v1 · ConsumableUsed

**Contrat seul** · Objet effectivement utilisé en combat.

- **Existant.** Contrat prévu. Le débit réel passe par Reward. Un événement de journal local indique l’action.
- **Champs du contrat ou de la lecture**   `combat_id`, `command_id`, `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `item.item_definition_id`, `item.item_instance_id`, `quantity`
- **Travail proposé.** Relier la commande et le débit à R07 par un identifiant unique. Distinguer action appliquée et inventaire débité.
- **Champs à ajouter ou à matérialiser**   `use_id`, `action_seq`, `run_id`
- **Clé métier**   combat + command_id + use_id  ·  **Cible proposée**   `combat_item_use`
- **Statistiques**   144, 278
- **Sources**   [CombatInstance.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/Entities/CombatInstance.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="c05"></a>
#### C05 · combat.combat-completed.v1 · CombatCompleted

**Contrat seul** · Confirmation après acceptation, confirmation Reward requise si victoire.

- **Existant.** Aucun émetteur conforme repéré. Si injecté, les boss vaincus comptent pour tous les participants transmis. Le contrat actuel ne donne pas les KO individuels.
- **Champs du contrat ou de la lecture**   `result.combat_id`, `result.dungeon_id`, `result.game_session_id`, `result.outcome`, `result.participants[].player_id`, `result.participants[].hero_id`, `result.participants[].clan_id_at_occurrence`, `result.monster_results[].monster.monster_instance_id`, `result.monster_results[].monster.monster_type_id`, `result.monster_results[].monster.level`, `result.monster_results[].monster.rank`, `result.monster_results[].outcome`, `result.started_at`, `result.turn_count`, `result.ended_at`, `dungeon_acceptance_id`, `rewards_confirmation_id`
- **Travail proposé.** Publier la confirmation avec les vrais justificatifs ou joindre le résultat C03 à D04 via une nouvelle projection validée. Ne jamais inventer un ID de confirmation. Filtrer les KO et départs, respecter la date ended_at.
- **Champs à ajouter ou à matérialiser**   `heroes[].hero_id`, `heroes[].knocked_out`, `heroes[].hp_end`, `heroes[].hp_max_end`, `heroes[].mana_end`, `heroes[].eligible`, `heroes[].reason`, `encounter_id`, `result.monster_results[].monster.element_id`, `bestiary_version`
- **Clé métier**   combat_id + monster_instance_id + hero_id  ·  **Cible proposée**   `combat_result + monster_result`
- **Statistiques**   1, 12, 13, 14, 136, 137, 138, 139, 140, 142, 147, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 159, 163, 166, 195, 320
- **Sources**   [GameEventPlayerActionDecoder.cs](../../../Leaderboard.Infrastructure/Warehouse/GameEventPlayerActionDecoder.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="c06"></a>
#### C06 · gRPC ReportCombatResult · ReportCombatResultRequest

**Autre flux** · Rapport de Combat accepté par Dungeon.

- **Existant.** RPC avec PV, mana, KO par héros et éléments de carte vaincus. La réponse donne run_status. Aucun accès direct Leaderboard.
- **Champs du contrat ou de la lecture**   `command_id`, `combat_id`, `run_id`, `encounter_id`, `outcome`, `heroes[].hero_id`, `heroes[].current_hp`, `heroes[].current_mana`, `heroes[].knocked_out`, `defeated_element_ids[]`, `ended_at`
- **Travail proposé.** Propager les données utiles dans D04 ou C05, y compris les identifiants de monstres distincts des éléments. Pas de second crédit.
- **Clé métier**   combat_id + encounter_id  ·  **Cible proposée**   `source de D04 et C05`
- **Statistiques**   142, 143
- **Sources**   [CombatResultReporter.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Application/Services/CombatResultReporter.cs) · [dungeon_combat_v1.proto](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Contracts/Protos/dungeon_combat_v1.proto)

<a id="c07"></a>
#### C07 · CombatActionResolved

**Proposé** · Une commande exécutée ou une passe automatique.

- **Existant.** FightAction offre Attack, Ability, Item, Defend et Pass. Plusieurs FightEvent peuvent provenir d’une seule action.
- **Travail proposé.** Émettre seulement les actions appliquées et identifier l’origine automatique. C02 et C04 peuvent être des vues de ce fait, sans nouvel envoi redondant.
- **Champs à ajouter ou à matérialiser**   `combat_id`, `action_seq`, `command_id`, `actor_fighter_id`, `turn_seq`, `kind`, `origin`, `applied`, `skill_id`, `use_id`, `mana_spent`
- **Clé métier**   combat_id + action_seq  ·  **Cible proposée**   `combat_action`
- **Statistiques**   145, 146, 162, 163, 164, 165, 167, 169, 170, 171, 196, 197, 198, 222
- **Sources**   [FightActionType.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/Enums/FightActionType.cs)

<a id="c08"></a>
#### C08 · CombatEffectResolved

**Proposé** · Une résolution par cible et effet, dans l’ordre serveur.

- **Existant.** FightEvent expose Sequence, Turn, Type, ActorId, TargetId, Amount, Label et IsCritical. Données locales. Le libellé ne suffit pas pour l’attribution.
- **Travail proposé.** Exporter le journal normalisé. Ajouter le lien d’action et la source des effets différés. Relever potentiels avant défense et plafonnement pour les mesures avancées. Un lot par combat est possible.
- **Champs à ajouter ou à matérialiser**   `combat_id`, `effect_seq`, `action_seq`, `turn_seq`, `source_fighter_id`, `target_fighter_id`, `source_kind`, `source_effect_seq`, `kind`, `resolution`, `amount`, `hp_before`, `hp_after`, `hp_max`, `critical`, `crit_eligible`, `dodge_eligible`, `defending`, `raw_amount`, `after_defense`, `effect_code`
- **Clé métier**   combat_id + effect_seq  ·  **Cible proposée**   `combat_effect`
- **Statistiques**   141, 162, 163, 164, 165, 187, 188, 189, 190, 191, 192, 193, 194, 195, 196, 197, 198, 199, 200, 201, 202, 203, 204, 205, 206, 207, 208, 209, 210, 211, 212, 213, 214, 215, 216, 217, 218, 219, 220, 221, 222, 223, 224, 225, 226, 286, 287
- **Sources**   [FightEvent.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/ValueObjects/FightEvent.cs)

<a id="c09"></a>
#### C09 · HeroTurnResolved

**Proposé** · Un tour personnel résolu.

- **Existant.** TurnStarted, TurnTimedOut et Passed existent dans le journal local. Temps de commande complet absent.
- **Travail proposé.** Dater au serveur et qualifier le tour. Une expiration suivie d’une passe automatique ne vaut pas deux tours.
- **Champs à ajouter ou à matérialiser**   `combat_id`, `hero_id`, `turn_seq`, `started_at`, `command_received_at`, `ended_at`, `resolution`, `action_seq`
- **Clé métier**   combat + turn_seq + héros  ·  **Cible proposée**   `hero_turn`
- **Statistiques**   145, 146, 168, 172, 173, 186, 193
- **Sources**   [FightEventType.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/Enums/FightEventType.cs)

<a id="c10"></a>
#### C10 · CombatEvidenceClosed

**Proposé** · Clôture des séquences du combat.

- **Existant.** Aucune garantie de complétude événementielle par cible dans la collecte.
- **Travail proposé.** Inclure dans le même lot que C05 si possible. Déclarer les zéros, bornes de séquences et nombre de combattants connus. Valider avant les défis d’absence.
- **Champs à ajouter ou à matérialiser**   `combat_id`, `revision`, `action_count`, `effect_count`, `turn_count`, `skill_count`, `item_use_count`, `fighter_count`, `last_effect_seq`, `complete`
- **Clé métier**   combat_id + révision  ·  **Cible proposée**   `combat_coverage`
- **Statistiques**   141, 144, 145, 146, 194, 199, 200, 201, 204, 205, 206, 207, 208, 286, 287
- **Sources**   [CombatInstance.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/Entities/CombatInstance.cs)

<a id="c11"></a>
#### C11 · BestiaryPublished

**Proposé** · Version du bestiaire accessible.

- **Existant.** Les instantanés rencontrés ne donnent pas les espèces jamais croisées.
- **Travail proposé.** Fournir le catalogue versionné sous forme de référentiel. Inclure les règles d’accès et les dates de validité.
- **Champs à ajouter ou à matérialiser**   `version`, `monster_type_id`, `rank`, `eligibility`, `valid_from`, `valid_to`
- **Clé métier**   version + type de monstre  ·  **Cible proposée**   `bestiary`
- **Statistiques**   166
- **Sources**   [MonsterDefinition.cs](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/Entities/MonsterDefinition.cs)

<a id="c12"></a>
#### C12 · gRPC CreateCombat · CreateCombatRequest

**Autre flux** · Dungeon prépare une rencontre et donne les droits de spectateur.

- **Existant.** Les participants vivants et les identifiants de joueurs spectateurs sont séparés. Une autorisation de voir le combat ne prouve aucune présence à l’écran.
- **Champs du contrat ou de la lecture**   `session_id`, `encounter_id`, `command_id`, `encounter_type`, `run_id`, `floor`, `room_id`, `participants[].hero_id`, `participants[].current_hp`, `participants[].current_mana`, `participants[].player_id`, `monsters[].element_id`, `monsters[].is_boss`, `dungeon_level`, `spectator_player_ids[]`, `reply.combat_id`, `reply.session_id`, `reply.encounter_id`, `reply.encounter_type`, `reply.status`, `reply.participants[].fighter_id`, `reply.participants[].type`, `reply.participants[].external_id`, `reply.participants[].name`, `reply.participants[].level`, `reply.participants[].current_hp`, `reply.participants[].max_hp`, `reply.participants[].current_mana`, `reply.participants[].max_mana`, `reply.participants[].attack`, `reply.participants[].defense`, `reply.participants[].speed`, `reply.participants[].state`, `reply.participants[].abilities[].ability_id`, `reply.participants[].abilities[].name`, `reply.participants[].abilities[].mana_cost`, `reply.participants[].abilities[].target_type`, `reply.participants[].abilities[].power`, `reply.participants[].effects[].effect_id`, `reply.participants[].effects[].name`, `reply.participants[].effects[].kind`, `reply.participants[].effects[].remaining_turns`, `reply.participants[].class_code`, `reply.participants[].sprite_key`, `reply.participants[].is_boss`, `reply.run_id`
- **Travail proposé.** Rattacher la réponse acceptée à C01. Ne compter que les combattants. Garder la distinction de rôle si une analyse de présence est nécessaire.
- **Champs à ajouter ou à matérialiser**   `participants[].role`, `accepted_at`
- **Clé métier**   run + rencontre + commande  ·  **Cible proposée**   `combat_start + fighter`
- **Statistiques**   Contrôle des combattants · 125-146,147-150,159
- **Sources**   [EncounterCombatStarter.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Services/EncounterCombatStarter.cs) · [combat_combat_v1.proto](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Contracts/Protos/combat_combat_v1.proto)

### Reward

<a id="r01"></a>
#### R01 · rewards.combat-xp.v1 · CombatXp

**File XP dédiée** · Tirage d’un combat gagné, destinataires encore debout en v2.

- **Existant.** Reçu sur leaderboard.combat-xp hors collecte. Le registre conserve seulement les crédits après filtre des départs. Étage, difficulté et version ne sont pas persistés. Le champ party_size du source Reward reste inaccessible au client 7.0.0.
- **Champs du contrat ou de la lecture**   `message_id`, `combat.message_id`, `combat.combat_id`, `combat.run_id`, `combat.game_session_id`, `combat.dungeon_level`, `combat.floor`, `combat.occurred_at`, `combat.participants[].player_id`, `combat.participants[].hero_id`, `combat.won`, `combat.party_size`, `amount`, `formula_version`
- **Travail proposé.** Persister en SQL le contexte transmis avant filtrage, y compris la version et la liste proposée. La formule v1 ne prouve pas la survie. Ne pas recompter la réduction de groupe.
- **Clé métier**   combat_id puis combat_id + hero_id  ·  **Cible proposée**   `combat_xp_context`
- **Statistiques**   Amont des crédits · 1-3,13-15,56-74,100-101,312,317
- **Sources**   [RabbitMqCombatXpConsumer.cs](../../../Leaderboard.Infrastructure/Messaging/RabbitMqCombatXpConsumer.cs) · [reward_combat_xp_v1.proto](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Protos/reward_combat_xp_v1.proto)

<a id="r02"></a>
#### R02 · rewards.item-granted.v1 · ItemGranted

**Contrat seul** · Une ligne effectivement créditée au bénéficiaire.

- **Existant.** Contrat sans émetteur de collecte repéré. RewardItem conserve déjà identifiant de ligne, objet, quantité et rareté. Le bénéficiaire peut différer des autres participants.
- **Champs du contrat ou de la lecture**   `reward_id`, `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `item.item_definition_id`, `item.item_instance_id`, `quantity`, `source.type`, `source.source_id`
- **Travail proposé.** Publier la quantité ajoutée de RewardItem, jamais le solde de pile. Pour une pile, omettre item_instance_id car sa présence impose une quantité de 1. Dédupliquer par ligne. Conserver le sous-type réel Boss, Monster ou Chest, distinct du type de source du contrat.
- **Champs à ajouter ou à matérialiser**   `grant_line_id`, `run_id`, `combat_id`, `enemy_id`, `chest_id`, `source_detail`, `distribution`, `rarity`, `category`, `catalog_version`, `acquisition_kind`
- **Clé métier**   reward_id + grant_line_id + hero_id  ·  **Cible proposée**   `reward_line`
- **Statistiques**   252, 253, 254, 255, 257, 258, 259, 260, 261, 262, 263, 264, 265, 266, 268
- **Sources**   [RewardItem.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/RewardItem.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="r03"></a>
#### R03 · rewards.chest-loot-generated.v1 · ChestLootGenerated

**Format distinct** · Premier tirage du contenu d’un coffre.

- **Existant.** Outbox spécifique Reward avec rareté et quantité, sans preuve de transfert. La difficulté de butin NORMAL ne remplace pas le niveau du donjon.
- **Champs du contrat ou de la lecture**   `command_id`, `reward_id`, `dungeon_run_id`, `chest_id`, `loot_table_id`, `floor`, `difficulty`, `items[].item_id`, `items[].name`, `items[].rarity`, `items[].quantity`
- **Travail proposé.** Conserver comme contexte optionnel et corréler par coffre. N’accorder aucun objet sur ce seul fait.
- **Clé métier**   dungeon_run_id + chest_id  ·  **Cible proposée**   `chest_generation`
- **Statistiques**   Contexte du coffre · 245-248,256,267
- **Sources**   [ChestLootOutboxMessages.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Application/Messaging/ChestLootOutboxMessages.cs) · [reward_events_v1.proto](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Protos/reward_events_v1.proto)

<a id="r04"></a>
#### R04 · logs.reward.chest-loot-claim.v1 · ChestLootClaimLog

**Format distinct** · Tentative de récupération.

- **Existant.** Journal spécifique avec résultat et nombre transféré, hors contrat de collecte. Un log de tentative n’est pas un reçu d’inventaire.
- **Champs du contrat ou de la lecture**   `hero_id`, `dungeon_run_id`, `chest_id`, `outcome`, `transferred_item_count`
- **Travail proposé.** Émettre un fait métier de réclamation confirmée ou en attente avec identifiant et révision. Transfert atomique. Lier chaque ligne R02 uniquement après validation, annuler le lot entier en cas de refus.
- **Champs à ajouter ou à matérialiser**   `claim_id`, `reward_id`, `status`, `reason`, `revision`, `transferred_line_ids`
- **Clé métier**   run + coffre + héros + tentative  ·  **Cible proposée**   `chest_claim`
- **Statistiques**   256, 267
- **Sources**   [ClaimChestContentsCommandHandler.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Application/Features/ChestUseCase/ClaimChestContents/ClaimChestContentsCommandHandler.cs) · [reward_events_v1.proto](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Protos/reward_events_v1.proto)

<a id="r05"></a>
#### R05 · rewards.item-equipped.v1 · ItemEquipped

**Contrat seul** · Pose confirmée sur un emplacement.

- **Existant.** Le contrat attend une instance et un emplacement. R06 gère plusieurs emplacements et retraits.
- **Champs du contrat ou de la lecture**   `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `item_instance_id`, `slot`, `previous_item_instance_id`
- **Travail proposé.** Normaliser R06 vers une vue équivalente. Lors d’une pose à deux mains compter un seul changement. Choisir R06 comme source unique.
- **Champs à ajouter ou à matérialiser**   `change_id`
- **Clé métier**   héros + changement + emplacement  ·  **Cible proposée**   `equipment_slot`
- **Statistiques**   Alternative à R06 · 269-271
- **Sources**   [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="r06"></a>
#### R06 · rewards.equipment-changed.v1 · EquipmentChanged

**Format distinct** · Équipement ou retrait confirmé.

- **Existant.** Outbox Reward avec plusieurs slots et instances déplacées, sans correspondance exacte de chaque ancien slot. Format spécifique.
- **Champs du contrat ou de la lecture**   `hero_id`, `item_instance_id`, `item_id`, `change`, `slot_codes[]`, `displaced_item_instance_ids[]`
- **Travail proposé.** Adapter la pose et le retrait comme une opération atomique, figer avant et après par slot, y compris les déplacements automatiques.
- **Champs à ajouter ou à matérialiser**   `change_id`, `player_id`, `run_id`, `equipment_seq`, `slots[].code`, `slots[].before_id`, `slots[].after_id`, `rarity`, `catalog_version`
- **Clé métier**   change_id + emplacement  ·  **Cible proposée**   `equipment_change`
- **Statistiques**   269, 270, 271, 272, 273, 274, 275, 277
- **Sources**   [InventoryOutboxMessages.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Application/Messaging/InventoryOutboxMessages.cs) · [reward_events_v1.proto](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Protos/reward_events_v1.proto)

<a id="r07"></a>
#### R07 · rewards.inventory-item-consumed.v1 · InventoryItemConsumed

**Format distinct** · Débit d’inventaire confirmé.

- **Existant.** BagConsumption.TakeUnit retire une unité et écrit l’outbox. remaining_quantity est le stock après usage. Ni run ni combat ni contexte dans ce message. Une fiole vide reste à zéro.
- **Champs du contrat ou de la lecture**   `hero_id`, `item_instance_id`, `item_id`, `idempotency_key`, `remaining_quantity`
- **Travail proposé.** Émettre la quantité débitée, les effets et l’origine. Distinguer combat, exploration et autres usages. Conserver la même référence dans Combat et Dungeon.
- **Champs à ajouter ou à matérialiser**   `use_id`, `player_id`, `run_id`, `combat_id`, `context`, `is_flask`, `quantity`, `effect_codes`, `catalog_version`
- **Clé métier**   use_id + héros  ·  **Cible proposée**   `item_consumption`
- **Statistiques**   279, 280, 281, 282, 283, 284, 285
- **Sources**   [BagConsumption.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Application/Features/InventoryUseCase/BagConsumption.cs) · [reward_events_v1.proto](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Protos/reward_events_v1.proto)

<a id="r08"></a>
#### R08 · RunEquipmentCaptured

**Proposé** · État de départ et modifications pendant le run.

- **Existant.** Sessions d’inventaire et états d’équipement dans Reward. Pas de vue temporelle Leaderboard.
- **Travail proposé.** Publier le contenu initial même vide, les emplacements autorisés, puis les révisions. Distinguer arme absente et état inconnu.
- **Champs à ajouter ou à matérialiser**   `run_id`, `hero_id`, `snapshot_id`, `revision`, `effective_at`, `allowed_slots`, `slots[].slot`, `slots[].instance_id`, `slots[].definition_id`, `slots[].is_weapon`, `slots[].rarity`, `complete`
- **Clé métier**   run + héros + révision  ·  **Cible proposée**   `run_equipment`
- **Statistiques**   274, 276, 277
- **Sources**   [RunEquipmentState.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/RunEquipmentState.cs)

<a id="r09"></a>
#### R09 · ItemCatalogPublished

**Proposé** · Définition accessible par version.

- **Existant.** Item et règles existent. Les gains seuls ne donnent pas le dénominateur de collection.
- **Travail proposé.** Fournir un référentiel versionné des objets accessibles, catégories, raretés et effets.
- **Champs à ajouter ou à matérialiser**   `version`, `item_definition_id`, `class_codes`, `rarity`, `category`, `effect_codes`, `accessible`, `valid_from`, `valid_to`
- **Clé métier**   version + définition + classe  ·  **Cible proposée**   `item_catalog`
- **Statistiques**   268, 275
- **Sources**   [Item.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Item.cs)

<a id="r10"></a>
#### R10 · rewards.gold-earned.v1 · GoldEarned

**Contrat seul** · Crédit d’or définitivement acquis.

- **Existant.** Le contrat distingue les portefeuilles joueur et héros. Aucun émetteur conforme identifié. amount est entier, alors que le modèle monétaire utilise decimal.
- **Champs du contrat ou de la lecture**   `gold_transaction_id`, `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `amount`, `source.type`, `source.source_id`, `player_wallet_id`, `hero_wallet_id`
- **Travail proposé.** Définir l’unité mineure et isoler les sources de jeu. Réconcilier avec R11 par identifiant de transaction, une seule attribution.
- **Champs à ajouter ou à matérialiser**   `currency`, `scale`, `origin`
- **Clé métier**   gold_transaction_id + portefeuille  ·  **Cible proposée**   `gold_credit`
- **Statistiques**   288, 289, 292
- **Sources**   [WalletLedgerEntry.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/WalletLedgerEntry.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="r11"></a>
#### R11 · WalletEntryPosted

**Proposé** · Écriture définitive ou changement de réserve.

- **Existant.** Wallet, WalletHold et WalletLedgerEntry existent. Aucun flux analytique complet constaté.
- **Travail proposé.** Distinguer crédit, débit, transfert, réserve, libération, frais et remboursement. Émettre le solde initial et les écritures ordonnées en unités mineures entières.
- **Champs à ajouter ou à matérialiser**   `wallet_id`, `owner_id`, `owner_kind`, `transaction_id`, `ledger_seq`, `currency`, `scale`, `kind`, `status`, `delta_minor`, `balance_after_minor`, `held_after_minor`, `reversal_of`, `market_id`
- **Clé métier**   wallet_id + ledger_seq  ·  **Cible proposée**   `wallet_entry`
- **Statistiques**   290, 291, 293, 296, 300
- **Sources**   [WalletLedgerEntry.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/WalletLedgerEntry.cs)

<a id="r12"></a>
#### R12 · MarketSettlementRecorded

**Futur** · Vente réglée, annulation ou remboursement.

- **Existant.** MarketplaceTransaction contient acheteur, vendeur, annonce, montant et statut. Aucune collecte de règlement identifiée.
- **Travail proposé.** Publier les deux parties et les lignes transférées. Un seul règlement donne deux perspectives. Relier débits et frais via R11.
- **Champs à ajouter ou à matérialiser**   `market_id`, `revision`, `buyer_id`, `seller_id`, `owner_kind`, `listing_id`, `status`, `lines[].line_id`, `lines[].quantity`, `gross_minor`, `fee_minor`, `refund_minor`, `currency`, `settlement_ids`
- **Clé métier**   market_id + révision + ligne  ·  **Cible proposée**   `market_settlement`
- **Statistiques**   294, 295, 296, 297, 300
- **Sources**   [MarketplaceTransaction.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/MarketplaceTransaction.cs)

<a id="r13"></a>
#### R13 · RunInventoryClosed

**Proposé** · Bilan d’inventaire par participant.

- **Existant.** Aucun bilan de couverture analytique repéré.
- **Travail proposé.** Fournir les volumes et l’état initial pour prouver qu’aucun événement n’est perdu. Inclure les charges utilisées. Exclure les remplissages et distinguer zéro et absence de bilan.
- **Champs à ajouter ou à matérialiser**   `run_id`, `hero_id`, `revision`, `exploration_use_count`, `combat_use_count`, `refill_count`, `use_count`, `grant_line_count`, `gear_change_count`, `initial_snapshot_id`, `complete`
- **Clé métier**   run + héros + révision  ·  **Cible proposée**   `inventory_coverage`
- **Statistiques**   266, 277, 285
- **Sources**   [RunInventorySession.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/RunInventorySession.cs)

<a id="r14"></a>
#### R14 · TradeSettled

**Futur** · Échange finalisé entre deux participants.

- **Existant.** Trade et TradeItem existent côté Reward. Pas de message conforme de finalisation.
- **Travail proposé.** Qualifier les parties comme comptes ou héros, confirmer les transferts et les annulations. Garder les partenaires privés.
- **Champs à ajouter ou à matérialiser**   `trade_id`, `revision`, `initiator_id`, `counterparty_id`, `owner_kind`, `status`, `transfer_ids`, `settled_at`
- **Clé métier**   trade_id + révision  ·  **Cible proposée**   `trade`
- **Statistiques**   298, 299
- **Sources**   [Trade.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Trade.cs)

<a id="r15"></a>
#### R15 · gRPC RefillRunFlasks · RefillRunFlasksRequest

**Autre flux** · Remplissage à l’entrée du run, une fois par héros.

- **Existant.** La classe définit la cible en charges. Mage, 3 de vie et 2 de mana. Autres, 4 de vie. Le booléen refilled ne détaille pas les piles. Une place manquante peut empêcher la création.
- **Champs du contrat ou de la lecture**   `hero_id`, `run_id`, `class_code`, `reply.refilled`
- **Travail proposé.** Conserver les quantités avant et après par type et les échecs. Exclure le remplissage des gains, consommations et changements d’étage.
- **Champs à ajouter ou à matérialiser**   `refill_id`, `applied_at`, `stacks[].item_id`, `stacks[].before`, `stacks[].after`, `stacks[].status`
- **Clé métier**   run + héros + type de fiole  ·  **Cible proposée**   `flask_refill`
- **Statistiques**   Isoler les recharges · 252-255,278-285
- **Sources**   [RefillRunFlasksCommandHandler.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Application/Features/InventoryUseCase/RefillRunFlasks/RefillRunFlasksCommandHandler.cs) · [reward_inventory_v1.proto](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Protos/reward_inventory_v1.proto)

<a id="r16"></a>
#### R16 · gRPC UseRunConsumable · UseRunConsumableRequest

**Autre flux** · Utilisation en exploration.

- **Existant.** La requête fournit l’instance et les effets utiles, sans identifiant de run. La réponse indique les effets et le rejeu. Une demande peut être refusée.
- **Champs du contrat ou de la lecture**   `hero_id`, `item_instance_id`, `idempotency_key`, `useful_effects[]`, `reply.item_instance_id`, `reply.remaining_quantity`, `reply.effects[].effect_code`, `reply.effects[].value_type`, `reply.effects[].value`, `reply.effects[].duration_turns`, `reply.already_used`
- **Travail proposé.** Transmettre le run. Relier le débit R07 et les effets D11 avec une référence serveur stable. Écarter les refus et les rejeux.
- **Champs à ajouter ou à matérialiser**   `run_id`, `use_id`, `applied_at`
- **Clé métier**   héros + opération  ·  **Cible proposée**   `item_consumption`
- **Statistiques**   Origine du débit hors combat · 279-285
- **Sources**   [InventoryGrpcService.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Presentation/Grpc/Services/InventoryGrpcService.cs) · [reward_inventory_v1.proto](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Protos/reward_inventory_v1.proto) · [reward_combat_v1.proto](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Protos/reward_combat_v1.proto)

<a id="r17"></a>
#### R17 · gRPC ConsumeCombatConsumable · ConsumeCombatConsumableRequest

**Autre flux** · Débit pour un usage en combat.

- **Existant.** La requête porte le run et la référence d’objet du run. Le combat manque. La réponse indique le solde après débit.
- **Champs du contrat ou de la lecture**   `hero_id`, `run_id`, `run_item_id`, `idempotency_key`, `reply.run_item_id`, `reply.remaining_quantity`
- **Travail proposé.** Relier le combat, le débit R07 et l’action C04 par une référence stable. Séparer effet appliqué et unité débitée. Ne jamais additionner ces flux.
- **Champs à ajouter ou à matérialiser**   `combat_id`, `use_id`, `action_id`, `applied_at`
- **Clé métier**   run + héros + opération  ·  **Cible proposée**   `item_consumption`
- **Statistiques**   Origine du débit en combat · 144,278-279,281-285
- **Sources**   [CombatInventoryGrpcService.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Presentation/Grpc/Services/CombatInventoryGrpcService.cs) · [reward_combat_v1.proto](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Protos/reward_combat_v1.proto)

### Progression

<a id="x01"></a>
#### X01 · progression.xp-awarded.v1 · XpAwarded

**Collecte câblée** · Crédit persisté par héros.

- **Existant.** Leaderboard publie puis recollecte. Cumul max projeté, montant agrégé par joueur. Source Combat avec source_id = combat_id. Date métier du combat, correlation_id de session.
- **Champs du contrat ou de la lecture**   `xp_award_id`, `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `amount`, `total_xp_after`, `source.type`, `source.source_id`
- **Travail proposé.** Joindre X03 pour run_id et session_id, R01 pour contexte. Ne pas additionner crédit SQL et message, ni les cumuls. Enrichissement de clan si activé.
- **Clé métier**   xp_award_id et couple combat + héros  ·  **Cible proposée**   `xp_award`
- **Statistiques**   1, 2, 3, 5, 12, 56, 57, 58, 59, 317, 321, 322
- **Sources**   [RabbitMqXpAwardPublisher.cs](../../../Leaderboard.Infrastructure/Messaging/RabbitMqXpAwardPublisher.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="x02"></a>
#### X02 · progression.level-up.v1 · LevelUp

**Collecte câblée** · Montée effective, un événement même si plusieurs niveaux.

- **Existant.** Niveau final et variation par joueur. Le registre conserve les niveaux avant et après.
- **Champs du contrat ou de la lecture**   `actor.player_id`, `actor.hero_id`, `actor.clan_id_at_occurrence`, `previous_level`, `new_level`, `xp_award_id`
- **Travail proposé.** Projeter le delta et les seuils franchis avec la date du crédit. Versionner la courbe pour préserver l’explication historique.
- **Champs à ajouter ou à matérialiser**   `curve_version`
- **Clé métier**   xp_award_id + héros  ·  **Cible proposée**   `level_change`
- **Statistiques**   3, 5, 56, 57, 58, 59, 71, 72, 73, 74
- **Sources**   [RabbitMqXpAwardPublisher.cs](../../../Leaderboard.Infrastructure/Messaging/RabbitMqXpAwardPublisher.cs) · [collection_events_v1.proto](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)

<a id="x03"></a>
#### X03 · hero_xp_awards

**SQL local** · Crédit transactionnel avant publication.

- **Existant.** Registre SQL hors Mongo. Id, PlayerId, HeroId, CombatId, RunId, SessionId, SourceMessageId, Amount, TotalXpAfter, PreviousLevel, NewLevel, LevelUpId, OccurredAt et PublishedAt. Exclure les anciennes lignes sans combat.
- **Champs du contrat ou de la lecture**   `Id`, `HeroId`, `PlayerId`, `CombatId`, `PreviousLevel`, `NewLevel`, `LevelUpId`, `RunId`, `SessionId`, `SourceMessageId`, `Amount`, `TotalXpAfter`, `OccurredAt`, `PublishedAt`
- **Travail proposé.** Réutiliser le registre. Conserver si nécessaire le temps d’écriture séparé du temps de combat et la version de courbe. Lier le contexte R01 via SourceMessageId.
- **Champs à ajouter ou à matérialiser**   `credited_at`, `curve_version`
- **Clé métier**   combat_id + hero_id  ·  **Cible proposée**   `hero_xp_awards`
- **Statistiques**   2, 3, 13, 14, 15, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 77, 78, 79, 100, 101, 312
- **Sources**   [HeroXpAward.cs](../../../Leaderboard.Domain/Entities/HeroXpAward.cs)

### Leaderboard

<a id="l01"></a>
#### L01 · Publication du classement

**SQL local** · Une génération complète.

- **Existant.** Génération active, règles publiées, date de consolidation, total XP, classe, score, niveau, première et dernière activités projetées. Rang calculé à la lecture.
- **Champs du contrat ou de la lecture**   `ActiveGenerationId`, `RankingRules`, `PreviousGenerationId`, `HistoryGenerationId`, `ActivatedAt`, `ConsolidatedUntil`, `HeroId`, `PlayerId`, `HeroClassId`, `TotalXp`, `Score`, `Level`, `FirstSeenAt`, `LastActivityAt`
- **Travail proposé.** Conserver les composantes et leurs indicateurs de couverture par génération. Rangs par score puis hero_id. La dernière activité de la projection ne couvre pas toutes les actions.
- **Champs à ajouter ou à matérialiser**   `rule_version`, `components[].key`, `components[].value`, `components[].weight`, `components[].covered`
- **Clé métier**   generation_id + héros  ·  **Cible proposée**   `ranking_publication`
- **Statistiques**   1, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 19, 20, 21, 22, 23, 24, 25, 26, 121, 311
- **Sources**   [PostgresWarehouseStore.cs](../../../Leaderboard.Infrastructure/Persistence/Warehouse/PostgresWarehouseStore.cs)

<a id="l02"></a>
#### L02 · RankingPeriodClosed

**Proposé** · Calendrier et bornes de période.

- **Existant.** RankingPeriod et HeroPeriodScore supportent les démos. Le classement réel sert le cumul.
- **Travail proposé.** Définir calendrier UTC, fenêtre semi-ouverte, version de barème et limite de retard. Produire des contributions datées avec attribution au héros.
- **Champs à ajouter ou à matérialiser**   `period_id`, `kind`, `start_at`, `end_at`, `cutoff_at`, `rules_version`, `revision`, `final`
- **Clé métier**   period_id + révision  ·  **Cible proposée**   `ranking_period`
- **Statistiques**   14, 15, 16, 17, 18, 22, 23, 24, 317, 321, 322
- **Sources**   [HeroRankingQueries.cs](../../../Leaderboard.Infrastructure/Persistence/Repositories/HeroRankingQueries.cs)

<a id="l03"></a>
#### L03 · RankSnapshotRecorded

**Proposé** · Relevé publié ou clôture officielle.

- **Existant.** Rangs courants disponibles. Les générations techniques ne garantissent pas des relevés journaliers ou de fin de saison.
- **Travail proposé.** Persister les relevés comparables et la population. Distinguer rang absent et premier classement. Geler les podiums à la clôture selon une règle explicite.
- **Champs à ajouter ou à matérialiser**   `snapshot_id`, `generation_id`, `period_id`, `scope`, `class_code`, `sort_key`, `hero_id`, `rank`, `population`, `score`, `captured_at`, `final`, `rule_version`
- **Clé métier**   relevé + périmètre + héros  ·  **Cible proposée**   `rank_history`
- **Statistiques**   19, 20, 21, 22, 23, 24, 25, 26
- **Sources**   [HeroRankingQueries.cs](../../../Leaderboard.Infrastructure/Persistence/Repositories/HeroRankingQueries.cs)

<a id="l04"></a>
#### L04 · Agrégats d’actions joueur

**SQL local** · Une contribution par joueur, type et message.

- **Existant.** TotalActions, LastActionAt, ActionCount et ValueTotal par type. Le décodeur ne crée pas d’action pour une suppression de compte.
- **Champs du contrat ou de la lecture**   `PlayerId`, `TotalActions`, `LastActionAt`, `ActionType`, `ActionCount`, `ValueTotal`
- **Travail proposé.** Conserver la relation message et acteur à l’ingestion pour de nouveaux axes. Définir les types inclus pour ne pas gonfler les totaux lors de nouveaux flux.
- **Champs à ajouter ou à matérialiser**   `action_unit`, `inclusion_version`
- **Clé métier**   message_id + player_id + action_type  ·  **Cible proposée**   `player_action`
- **Statistiques**   303, 304, 305, 306
- **Sources**   [PlayerActionAggregator.cs](../../../Leaderboard.Domain/Services/PlayerActionAggregator.cs)

<a id="l05"></a>
#### L05 · AchievementRulePublished

**Proposé** · Version de règle et population éligible.

- **Existant.** Règles attendues dans Azure 363 à 366, aucun registre fonctionnel repéré.
- **Travail proposé.** Versionner la condition, l’unité, le filtre et les dates. Conserver le libellé et le périmètre après retrait. Le suivi peut rester local.
- **Champs à ajouter ou à matérialiser**   `achievement_id`, `version`, `label`, `stat_key`, `operator`, `target`, `scope`, `eligible_filter`, `active_from`, `retired_at`, `retroactive`
- **Clé métier**   achievement_id + version  ·  **Cible proposée**   `achievement_rule`
- **Statistiques**   323, 324, 325, 326, 327, 328, 329, 330
- **Sources**   [Azure #363](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/363)

<a id="l06"></a>
#### L06 · AchievementGranted

**Proposé** · Première attribution validée.

- **Existant.** Aucun événement de succès existant repéré.
- **Travail proposé.** Journal durable hors reconstruction des agrégats. Unique par héros et succès, même si les seuils changent. Référence au fait déclencheur et à la règle initiale.
- **Champs à ajouter ou à matérialiser**   `hero_id`, `achievement_id`, `rule_version`, `first_granted_at`, `achieved_at`, `observed_value`, `evidence_id`, `generation_id`
- **Clé métier**   hero_id + achievement_id  ·  **Cible proposée**   `achievement_grant`
- **Statistiques**   323, 325, 326, 327, 328, 329, 330
- **Sources**   [Azure #366](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/366)

<a id="l07"></a>
#### L07 · AchievementProgressEvaluated

**Proposé** · Évaluation par héros, règle et date.

- **Existant.** Aucun suivi de progression des succès repéré.
- **Travail proposé.** Conserver aussi les éligibles sans attribution. Pour un ratio figer la population, la version et la date. Lier dynamiquement à l’indicateur de la règle.
- **Champs à ajouter ou à matérialiser**   `hero_id`, `achievement_id`, `version`, `as_of`, `eligible`, `measured_value`, `complete`, `cohort_id`
- **Clé métier**   héros + règle + version + date de référence  ·  **Cible proposée**   `achievement_progress`
- **Statistiques**   324, 326, 327, 329, 330
- **Sources**   [Azure #365](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/365)

<a id="l08"></a>
#### L08 · EvidenceValidated

**Proposé** · Complétude d’un périmètre avant un record ou un défi.

- **Existant.** Le statut de publication confirme le calcul des reçus disponibles. Il ne garantit pas la présence de tous les événements de la partie.
- **Travail proposé.** Comparer les identifiants, séquences et totaux uniques reçus aux déclarations D14, C10 ou R13 applicables. Bloquer les défis négatifs si un flux requis manque.
- **Champs à ajouter ou à matérialiser**   `scope`, `scope_id`, `hero_id`, `stream`, `revision`, `expected`, `actual`, `gaps`, `coverage_from`, `verified_at`, `status`
- **Clé métier**   périmètre + instance + héros + flux + révision  ·  **Cible proposée**   `coverage_check`
- **Statistiques**   141, 144, 145, 146, 194, 236, 237, 238, 242, 247, 248, 251, 266, 277, 285, 286, 287
- **Sources**   [WarehouseRebuildRunner.cs](../../../Leaderboard.Application/Features/WarehouseRebuildUseCase/RunWarehouseRebuild/WarehouseRebuildRunner.cs)

## Correspondance des 330 clés

### Classement

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 1 | `score` | Score partiel | [L01](#l01), [X01](#x01), [D01](#d01), [D02](#d02), [C05](#c05) | Résultats de monstres confirmés et éligibilité par héros pour les deux composantes de boss. |
| 2 | `total-xp` | SQL ou API | [X01](#x01), [X03](#x03) | Lire le cumul du registre ou de la publication selon la fraîcheur demandée. |
| 3 | `level` | SQL ou API | [X01](#x01), [X02](#x02), [X03](#x03) | Réutiliser HeroProgress. Versionner la courbe si elle évolue. |
| 4 | `win-rate` | SQL ou API | [D01](#d01), [D02](#d02) | Conserver le dénominateur réel. |
| 5 | `last-activity` | SQL ou API | [P03](#p03), [X01](#x01), [X02](#x02), [L01](#l01) | Le tri actuel existe. P03 n’est pas garanti. Pour les parties sans gain utiliser last_run_at. |
| 6 | `rank` | SQL ou API | [L01](#l01), [P05](#p05) | Calculer sur la population complète avant recherche. Le score publié est disponible, avec la limite des boss. |
| 7 | `class_rank` | SQL ou API | [L01](#l01), [P05](#p05) | Recalculer après filtrage de classe. |
| 8 | `ranked_heroes` | SQL ou API | [L01](#l01), [P05](#p05) | Calculer sur la population complète avant recherche. Le score publié est disponible, avec la limite des boss. |
| 9 | `share_outranked` | SQL ou API | [L01](#l01), [P05](#p05) | Calculer sur la population complète avant recherche. Le score publié est disponible, avec la limite des boss. |
| 10 | `points_to_next` | SQL ou API | [L01](#l01), [P05](#p05) | Calculer sur la population complète avant recherche. Le score publié est disponible, avec la limite des boss. |
| 11 | `points_to_top_50` | SQL ou API | [L01](#l01), [P05](#p05) | Calculer sur la population complète avant recherche. Le score publié est disponible, avec la limite des boss. |
| 12 | `score_breakdown` | Score partiel | [L01](#l01), [X01](#x01), [D01](#d01), [D02](#d02), [C05](#c05) | Résultats de monstres confirmés et éligibilité par héros pour les deux composantes de boss. |
| 13 | `score_per_run` | Score partiel | [D01](#d01), [D02](#d02), [X03](#x03), [C05](#c05), [L01](#l01) | Joindre les monstres par run et ne retenir que les parties closes. |
| 14 | `period_score` | Score partiel | [L02](#l02), [L01](#l01), [X03](#x03), [D01](#d01), [D02](#d02), [C05](#c05) | Figer le calendrier et les monstres éligibles à ended_at. Une version limitée à XP et victoires est calculable. |
| 15 | `period_xp` | Calcul local à créer | [X03](#x03), [L02](#l02) | Définir les bornes UTC et publier les agrégats par période. |
| 16 | `period_wins` | Calcul local à créer | [D01](#d01), [D02](#d02), [L02](#l02) | Appliquer les bornes à la fin, conserver les dénominateurs et publier. |
| 17 | `period_runs` | Calcul local à créer | [D01](#d01), [D02](#d02), [L02](#l02) | Appliquer les bornes à la fin, conserver les dénominateurs et publier. |
| 18 | `period_win_rate` | Calcul local à créer | [D01](#d01), [D02](#d02), [L02](#l02) | Appliquer les bornes à la fin, conserver les dénominateurs et publier. |
| 19 | `rank_delta` | Calcul local à créer | [L01](#l01), [L03](#l03) | Historiser les relevés datés comparables par population, tri et règle. Ne pas inventer les anciens rangs. |
| 20 | `best_rank` | Calcul local à créer | [L01](#l01), [L03](#l03) | Historiser les relevés datés comparables par population, tri et règle. Ne pas inventer les anciens rangs. |
| 21 | `best_class_rank` | Calcul local à créer | [L01](#l01), [L03](#l03), [P05](#p05) | Historiser les rangs par classe de chaque relevé. |
| 22 | `top_50_finishes` | Calcul local à créer | [L01](#l01), [L02](#l02), [L03](#l03) | Figer chaque clôture de saison officielle, son effectif, sa règle et la position. |
| 23 | `podium_finishes` | Calcul local à créer | [L01](#l01), [L02](#l02), [L03](#l03) | Figer chaque clôture de saison officielle, son effectif, sa règle et la position. |
| 24 | `seasons_won` | Calcul local à créer | [L01](#l01), [L02](#l02), [L03](#l03) | Figer chaque clôture de saison officielle, son effectif, sa règle et la position. |
| 25 | `top_50_days` | Calcul local à créer | [L01](#l01), [L03](#l03) | Persister un relevé journalier UTC et définir le jour de comparaison hebdomadaire. |
| 26 | `best_rank_gain` | Calcul local à créer | [L01](#l01), [L03](#l03) | Persister un relevé journalier UTC et définir le jour de comparaison hebdomadaire. |

### Donjons

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 27 | `dungeons_started` | SQL ou API | [D01](#d01) | Exclure les départs inconnus des analyses de taille. Déduire party_size de la liste complète. |
| 28 | `games_completed` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 29 | `dungeons_completed` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 30 | `runs_lost` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 31 | `runs_abandoned` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 32 | `final_floor` | SQL ou API | [D01](#d01), [D02](#d02) | L’étage est celui du groupe. |
| 33 | `deepest_floor` | SQL ou API | [D01](#d01), [D02](#d02) | L’étage est celui du groupe. |
| 34 | `run_ended_at` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 35 | `last_run_at` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 36 | `loss_rate` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 37 | `abandonment_rate` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 38 | `decided_win_rate` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 39 | `runs_awaiting_result` | SQL ou API | [D01](#d01), [D02](#d02) | Rechercher les départs sans résultat, tolérer les arrivées tardives. |
| 40 | `first_run_at` | Brut à projeter | [D01](#d01) | Projeter started_at par run et héros. Une reprise initiale peut être nécessaire. |
| 41 | `last_win_at` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 42 | `first_win_at` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 43 | `attempts_to_first_win` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 44 | `current_win_streak` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 45 | `best_win_streak` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 46 | `recovery_wins` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 47 | `last_ten_win_rate` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 48 | `wins_per_day_best` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 49 | `avg_final_floor` | SQL ou API | [D01](#d01), [D02](#d02) | L’étage est celui du groupe. |
| 50 | `run_duration` | Brut à projeter | [D01](#d01), [D02](#d02) | Conserver started_at. Pour un tri compétitif ajouter aussi difficulté et version D01, absentes du départ actuel. |
| 51 | `total_run_time` | Brut à projeter | [D01](#d01), [D02](#d02) | Conserver started_at. Pour un tri compétitif ajouter aussi difficulté et version D01, absentes du départ actuel. |
| 52 | `median_win_time` | Brut à projeter | [D01](#d01), [D02](#d02) | Conserver started_at. Pour un tri compétitif ajouter aussi difficulté et version D01, absentes du départ actuel. |
| 53 | `fastest_win` | Brut à projeter | [D01](#d01), [D02](#d02) | Conserver started_at. Pour un tri compétitif ajouter aussi difficulté et version D01, absentes du départ actuel. |
| 54 | `longest_run` | Brut à projeter | [D01](#d01), [D02](#d02) | Conserver started_at. Pour un tri compétitif ajouter aussi difficulté et version D01, absentes du départ actuel. |
| 55 | `active_run_time` | Donnée à compléter | [D01](#d01), [D02](#d02), [D13](#d13) | Intervalles d’activité et motif de pause hors attente. Les bornes seules ne suffisent pas. |

### Progression

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 56 | `xp_into_level` | SQL ou API | [X01](#x01), [X02](#x02), [X03](#x03) | Réutiliser HeroProgress. Versionner la courbe si elle évolue. |
| 57 | `xp_for_next_level` | SQL ou API | [X01](#x01), [X02](#x02), [X03](#x03) | Réutiliser HeroProgress. Versionner la courbe si elle évolue. |
| 58 | `xp_remaining` | SQL ou API | [X01](#x01), [X02](#x02), [X03](#x03) | Réutiliser HeroProgress. Versionner la courbe si elle évolue. |
| 59 | `level_progress` | SQL ou API | [X01](#x01), [X02](#x02), [X03](#x03) | Réutiliser HeroProgress. Versionner la courbe si elle évolue. |
| 60 | `last_combat_xp` | SQL ou API | [X03](#x03) | Exclure les anciennes lignes sans combat. Le registre ne recense pas les défaites de combat. |
| 61 | `run_xp` | SQL ou API | [X03](#x03), [D01](#d01), [D02](#d02) | Rapprocher par les trois identifiants. Contrôler la fin des crédits avant de figer un record. |
| 62 | `best_run_xp` | SQL ou API | [X03](#x03), [D01](#d01), [D02](#d02) | Rapprocher par les trois identifiants. Contrôler la fin des crédits avant de figer un record. |
| 63 | `avg_run_xp` | SQL ou API | [X03](#x03), [D01](#d01), [D02](#d02) | Rapprocher par les trois identifiants. Contrôler la fin des crédits avant de figer un record. |
| 64 | `best_combat_xp` | SQL ou API | [X03](#x03) | Exclure les anciennes lignes sans combat. Le registre ne recense pas les défaites de combat. |
| 65 | `avg_combat_xp` | SQL ou API | [X03](#x03) | Exclure les anciennes lignes sans combat. Le registre ne recense pas les défaites de combat. |
| 66 | `rewarded_combats` | SQL ou API | [X03](#x03) | Exclure les anciennes lignes sans combat. Le registre ne recense pas les défaites de combat. |
| 67 | `xp_on_losses` | SQL ou API | [X03](#x03), [D01](#d01), [D02](#d02) | Rapprocher par les trois identifiants. Contrôler la fin des crédits avant de figer un record. |
| 68 | `xp_on_abandonment` | SQL ou API | [X03](#x03), [D01](#d01), [D02](#d02) | Rapprocher par les trois identifiants. Contrôler la fin des crédits avant de figer un record. |
| 69 | `xp_per_hour` | Brut à projeter | [X03](#x03), [D01](#d01), [D02](#d02) | Projeter la date de départ et ne compter que les durées valides. |
| 70 | `best_day_xp` | SQL ou API | [X03](#x03) | Exclure les anciennes lignes sans combat. Le registre ne recense pas les défaites de combat. |
| 71 | `levels_gained` | SQL ou API | [X03](#x03), [X02](#x02) | Le registre suffit pour les crédits actuels. X02 est la notification du même passage. |
| 72 | `max_levels_per_award` | SQL ou API | [X03](#x03), [X02](#x02) | Le registre suffit pour les crédits actuels. X02 est la notification du même passage. |
| 73 | `max_levels_per_run` | SQL ou API | [X03](#x03), [X02](#x02) | Le registre suffit pour les crédits actuels. X02 est la notification du même passage. |
| 74 | `level_reached_at` | SQL ou API | [X03](#x03), [X02](#x02) | Le registre suffit pour les crédits actuels. X02 est la notification du même passage. |
| 75 | `hero_created_at` | Donnée à compléter | [P03](#p03) | Émettre la création réelle ou importer la date depuis Player. |
| 76 | `time_to_first_win` | Brut à projeter | [D01](#d01), [D02](#d02) | Conserver started_at. Pour un tri compétitif ajouter aussi difficulté et version D01, absentes du départ actuel. |
| 77 | `active_days` | Brut à projeter | [D01](#d01), [D02](#d02), [X03](#x03) | Projeter les départs puis dédupliquer les dates UTC par héros. |
| 78 | `active_day_streak` | Brut à projeter | [D01](#d01), [D02](#d02), [X03](#x03) | Projeter les départs puis dédupliquer les dates UTC par héros. |
| 79 | `best_active_day_streak` | Brut à projeter | [D01](#d01), [D02](#d02), [X03](#x03) | Projeter les départs puis dédupliquer les dates UTC par héros. |

### Difficulté

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 80 | `dungeon_level` | Donnée à compléter | [P10](#p10) | Transmettre le niveau initial et les variations individuelles validées, y compris les niveaux inchangés. |
| 81 | `run_difficulty` | Donnée à compléter | [D01](#d01) | Ajouter dungeon_level au départ, même sans combat ou en défaite. |
| 82 | `highest_difficulty_won` | Donnée à compléter | [D01](#d01), [D02](#d02) | Joindre le niveau du run figé à tous les départs. |
| 83 | `highest_difficulty_played` | Donnée à compléter | [D01](#d01) | Ajouter dungeon_level au départ, même sans combat ou en défaite. |
| 84 | `difficulty_wins` | Donnée à compléter | [D01](#d01), [D02](#d02) | Joindre le niveau du run figé à tous les départs. |
| 85 | `difficulty_win_rate` | Donnée à compléter | [D01](#d01), [D02](#d02) | Joindre le niveau du run figé à tous les départs. |
| 86 | `above_level_wins` | Donnée à compléter | [D01](#d01), [D02](#d02), [P09](#p09) | Transmettre le niveau individuel de départ et la difficulté réellement jouée. |
| 87 | `max_difficulty_gap_won` | Donnée à compléter | [D01](#d01), [D02](#d02), [P09](#p09) | Transmettre le niveau individuel de départ et la difficulté réellement jouée. |
| 88 | `first_try_difficulties` | Donnée à compléter | [D01](#d01), [D02](#d02) | Joindre le niveau du run figé à tous les départs. |
| 89 | `difficulty_levels_gained` | Donnée à compléter | [P10](#p10) | Transmettre le niveau initial et les variations individuelles validées, y compris les niveaux inchangés. |

### Coopération

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 90 | `runs_solo` | SQL ou API | [D01](#d01) | Exclure les départs inconnus des analyses de taille. Déduire party_size de la liste complète. |
| 91 | `runs_in_party` | SQL ou API | [D01](#d01) | Exclure les départs inconnus des analyses de taille. Déduire party_size de la liste complète. |
| 92 | `party_size` | SQL ou API | [D01](#d01) | Exclure les départs inconnus des analyses de taille. Déduire party_size de la liste complète. |
| 93 | `solo_completed` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 94 | `party_completed` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 95 | `solo_wins` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 96 | `party_wins` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 97 | `solo_win_rate` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 98 | `party_win_rate` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 99 | `wins_by_party_size` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 100 | `solo_xp` | SQL ou API | [D01](#d01), [X03](#x03) | Utiliser les montants nets. Aucune seconde réduction. |
| 101 | `party_xp` | SQL ou API | [D01](#d01), [X03](#x03) | Utiliser les montants nets. Aucune seconde réduction. |
| 102 | `distinct_teammates` | SQL ou API | [D01](#d01) | Exclure les départs inconnus des analyses de taille. Déduire party_size de la liste complète. |
| 103 | `winning_teammates` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 104 | `wins_with_same_teammate` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 105 | `full_party_wins` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 106 | `last_survivor_wins` | Donnée à compléter | [D01](#d01), [D02](#d02), [P02](#p02), [P07](#p07), [D04](#d04), [D14](#d14) | Exiger un seul vainqueur, tous les autres KO confirmés à la fin et aucun départ individuel. Une absence dans D02 ne suffit pas. |
| 107 | `team_won_without_hero` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 108 | `mixed_class_wins` | Donnée à compléter | [P09](#p09), [D01](#d01), [D02](#d02) | Figer class_code du roster au démarrage y compris pour un héros supprimé ensuite. |
| 109 | `same_class_wins` | Donnée à compléter | [P09](#p09), [D01](#d01), [D02](#d02) | Figer class_code du roster au démarrage y compris pour un héros supprimé ensuite. |
| 110 | `best_solo_streak` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 111 | `best_party_streak` | SQL ou API | [D01](#d01), [D02](#d02) | Rapprocher le départ et le résultat par run et session. Le calcul actuel garde les sortants dans le groupe initial. Ordonner les séries par ended_at puis message_id. |
| 112 | `hosted_wins` | Brut à projeter | [P01](#p01), [D01](#d01), [D02](#d02) | Exiger le même héros à la création et à la victoire. Ne pas transférer la création à un remplaçant ou à un propriétaire ultérieur. |

### Lobbies

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 113 | `lobbies_joined` | SQL ou API | [P01](#p01) | Conserver le compteur existant, créateur inclus. |
| 114 | `lobbies_created` | Brut à projeter | [P01](#p01) | Conserver le marqueur de création par entrée. |
| 115 | `lobbies_as_guest` | Brut à projeter | [P01](#p01) | Conserver le marqueur de création par entrée. |
| 116 | `distinct_lobbies` | Brut à projeter | [P01](#p01) | Projeter les entrées par session avant le décompte distinct. |
| 117 | `lobby_rejoins` | Brut à projeter | [P01](#p01), [P02](#p02), [D01](#d01) | Vérifier deux entrées du héros séparées par une sortie du joueur avant le début du run. Ne pas deviner l’ordre en cas d’égalité ambiguë, ajouter transition_seq. |
| 118 | `lobby_departures` | Donnée à compléter | [P02](#p02), [D01](#d01), [P07](#p07) | Ajouter phase et run_id à P02. Le motif volontaire est commun au lobby et au donjon. Conserver les cas historiques ambigus à part. |
| 119 | `lobby_start_rate` | Donnée à compléter | [P01](#p01), [P08](#p08), [D01](#d01) | Ajouter une preuve de fermeture même sans lancement pour obtenir la cohorte exacte. |
| 120 | `lobby_wait_time` | Brut à projeter | [P01](#p01), [P02](#p02), [D01](#d01) | Joindre la dernière entrée valide du joueur par session et player_id. Attribuer cette attente au héros du départ. Le temps par héros sélectionné nécessite P15. |
| 121 | `matchmaking_percentile` | SQL ou API | [L01](#l01) | Appliquer HeroRankScale dans Player, y compris les cas seul et non classé. |
| 122 | `matchmaking_wait` | Donnée à compléter | [P11](#p11) | Exporter chaque attente résolue avec sa cause de sortie. |
| 123 | `matchmaking_runs` | Donnée à compléter | [P09](#p09), [D01](#d01) | Transmettre origin et le groupe de matchmaking à la création du run. |
| 124 | `matchmaking_wins` | Donnée à compléter | [P09](#p09), [D01](#d01), [D02](#d02) | Figer l’origine de la session sur le départ. |

### Combat

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 125 | `combats_fought` | Flux à adapter | [D04](#d04) | Rendre disponibles toutes les résolutions et la présence du statut KO, même quand aucun crédit n’est émis. |
| 126 | `combats_won` | Flux à adapter | [D04](#d04), [P07](#p07) | Conserver les participants éligibles, la date et l’ordre de résolution dans Leaderboard. |
| 127 | `combats_lost` | Flux à adapter | [D04](#d04) | Rendre disponibles toutes les résolutions et la présence du statut KO, même quand aucun crédit n’est émis. |
| 128 | `combat_win_rate` | Flux à adapter | [D04](#d04), [P07](#p07) | Conserver les participants éligibles, la date et l’ordre de résolution dans Leaderboard. |
| 129 | `knockouts` | Flux à adapter | [D04](#d04) | Rendre disponibles toutes les résolutions et la présence du statut KO, même quand aucun crédit n’est émis. |
| 130 | `knockout_floor` | Flux à adapter | [D04](#d04) | Projeter le premier KO confirmé avec son étage. |
| 131 | `knockout_rate` | Flux à adapter | [D04](#d04) | Rendre disponibles toutes les résolutions et la présence du statut KO, même quand aucun crédit n’est émis. |
| 132 | `combat_wins_by_floor` | Flux à adapter | [D04](#d04), [P07](#p07) | Publier l’issue par héros, conserver l’étage et l’éligibilité. |
| 133 | `max_combats_in_run` | Flux à adapter | [D04](#d04) | Rendre disponibles toutes les résolutions et la présence du statut KO, même quand aucun crédit n’est émis. |
| 134 | `best_combat_streak` | Flux à adapter | [D04](#d04), [P07](#p07) | Conserver les participants éligibles, la date et l’ordre de résolution dans Leaderboard. |
| 135 | `combat_team_only_wins` | Flux à adapter | [D04](#d04) | Rendre disponibles toutes les résolutions et la présence du statut KO, même quand aucun crédit n’est émis. |
| 136 | `combat_time` | Publication à activer | [C05](#c05) | Publier le résultat confirmé, conserver les timestamps du combat et la présence de chaque combattant. |
| 137 | `avg_combat_time` | Publication à activer | [C05](#c05) | Publier le résultat confirmé, conserver les timestamps du combat et la présence de chaque combattant. |
| 138 | `combat_turns` | Publication à activer | [C05](#c05) | Projeter les tours globaux par combat confirmé. |
| 139 | `avg_turns_to_win` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Publier les tours et lier la victoire éligible. |
| 140 | `fewest_turns_win` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Publier les tours et lier la victoire éligible. |
| 141 | `flawless_combat_wins` | Donnée à compléter | [D04](#d04), [P07](#p07), [C08](#c08), [C10](#c10), [L08](#l08) | Exiger un journal complet des pertes de PV sur toute la rencontre. |
| 142 | `low_hp_wins` | Donnée à compléter | [C01](#c01), [C05](#c05), [D04](#d04), [P07](#p07), [C06](#c06) | Exporter hp_end et le maximum applicable à la fin avec victoire personnelle. |
| 143 | `one_hp_wins` | Flux à adapter | [C06](#c06), [D04](#d04), [P07](#p07) | Reporter les PV terminaux dans la projection par héros. |
| 144 | `no_item_combat_wins` | Donnée à compléter | [D04](#d04), [P07](#p07), [C04](#c04), [C10](#c10), [L08](#l08) | Prouver l’absence d’usage avec un total de contrôle explicite par combat. |
| 145 | `no_skill_combat_wins` | Donnée à compléter | [D04](#d04), [P07](#p07), [C01](#c01), [C07](#c07), [C09](#c09), [C10](#c10), [L08](#l08) | Publier attaques, compétences et expirations, avec séquences complètes. |
| 146 | `no_timeout_wins` | Donnée à compléter | [D04](#d04), [P07](#p07), [C01](#c01), [C07](#c07), [C09](#c09), [C10](#c10), [L08](#l08) | Publier attaques, compétences et expirations, avec séquences complètes. |

### Bestiaire

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 147 | `bosses_killed` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Fournir les identités d’instance, rangs et issues confirmés. Une attribution par héros encore éligible et monstre. |
| 148 | `secondary_bosses_killed` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Fournir les identités d’instance, rangs et issues confirmés. Une attribution par héros encore éligible et monstre. |
| 149 | `monsters_defeated` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Fournir les identités d’instance, rangs et issues confirmés. Une attribution par héros encore éligible et monstre. |
| 150 | `normal_monsters_defeated` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Fournir les identités d’instance, rangs et issues confirmés. Une attribution par héros encore éligible et monstre. |
| 151 | `monster_types_defeated` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Transmettre des types stables et les associer aux instances vaincues et héros éligibles. |
| 152 | `monster_kills_by_type` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Transmettre des types stables et les associer aux instances vaincues et héros éligibles. |
| 153 | `highest_monster_level` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Figer le niveau à la rencontre et l’issue individuelle. |
| 154 | `largest_pack_defeated` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Conserver aussi les monstres survivants et les combats perdus pour les dénominateurs. |
| 155 | `boss_fights` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Conserver aussi les monstres survivants et les combats perdus pour les dénominateurs. |
| 156 | `boss_win_rate` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Conserver aussi les monstres survivants et les combats perdus pour les dénominateurs. |
| 157 | `distinct_bosses` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Transmettre des types stables et les associer aux instances vaincues et héros éligibles. |
| 158 | `fastest_boss` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07), [D01](#d01) | Joindre identité du boss, niveau, durée et effectif au résultat confirmé. |
| 159 | `max_bosses_per_run` | Publication à activer | [C05](#c05), [D04](#d04), [P07](#p07) | Fournir les identités d’instance, rangs et issues confirmés. Une attribution par héros encore éligible et monstre. |
| 160 | `final_boss_wins` | Donnée à compléter | [D09](#d09), [D04](#d04), [P07](#p07) | Figer le rôle du gardien, final ou intermédiaire, et l’issue éligible. Ne pas assimiler étage et rang de monstre. |
| 161 | `floor_guardians_defeated` | Donnée à compléter | [D09](#d09), [D04](#d04), [P07](#p07) | Figer le rôle du gardien, final ou intermédiaire, et l’issue éligible. Ne pas assimiler étage et rang de monstre. |
| 162 | `killing_blows` | Donnée à compléter | [C01](#c01), [C07](#c07), [C08](#c08) | Relier chaque KO à une cible, ses contributeurs et une action source. Exclure les héros des cibles éliminées. |
| 163 | `boss_killing_blows` | Donnée à compléter | [C01](#c01), [C07](#c07), [C08](#c08), [C05](#c05) | Ajouter la correspondance entre fighter_id, instance de boss et auteur. |
| 164 | `assists` | Donnée à compléter | [C01](#c01), [C07](#c07), [C08](#c08) | Relier chaque KO à une cible, ses contributeurs et une action source. Exclure les héros des cibles éliminées. |
| 165 | `max_kills_one_action` | Donnée à compléter | [C01](#c01), [C07](#c07), [C08](#c08) | Relier chaque KO à une cible, ses contributeurs et une action source. Exclure les héros des cibles éliminées. |
| 166 | `bestiary_completion` | Donnée à compléter | [C05](#c05), [D04](#d04), [P07](#p07), [C11](#c11) | Figer le dénominateur de bestiaire accessible et sa version. |

### Actions et compétences

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 167 | `actions_performed` | Donnée à compléter | [C01](#c01), [C07](#c07) | Un identifiant par commande appliquée et origine volontaire ou automatique. |
| 168 | `hero_turns` | Donnée à compléter | [C09](#c09) | Exporter tour personnel et résolution terminale, sans doubler une passe. |
| 169 | `basic_attacks` | Donnée à compléter | [C01](#c01), [C07](#c07) | Un identifiant par commande appliquée et origine volontaire ou automatique. |
| 170 | `defend_actions` | Donnée à compléter | [C01](#c01), [C07](#c07) | Un identifiant par commande appliquée et origine volontaire ou automatique. |
| 171 | `passes` | Donnée à compléter | [C01](#c01), [C07](#c07) | Un identifiant par commande appliquée et origine volontaire ou automatique. |
| 172 | `timed_out_turns` | Donnée à compléter | [C09](#c09) | Exporter tour personnel et résolution terminale, sans doubler une passe. |
| 173 | `timeout_rate` | Donnée à compléter | [C09](#c09) | Exporter tour personnel et résolution terminale, sans doubler une passe. |
| 174 | `skills_used` | Publication à activer | [C02](#c02) | Publier les exécutions, même gratuites, avec une identité de compétence stable. |
| 175 | `skill_uses_by_id` | Publication à activer | [C02](#c02) | Publier les exécutions, même gratuites, avec une identité de compétence stable. |
| 176 | `distinct_skills_used` | Publication à activer | [C02](#c02) | Publier les exécutions, même gratuites, avec une identité de compétence stable. |
| 177 | `mana_spent` | Publication à activer | [C02](#c02) | Publier les exécutions, même gratuites, avec une identité de compétence stable. |
| 178 | `max_mana_per_combat` | Publication à activer | [C02](#c02) | Publier les exécutions, même gratuites, avec une identité de compétence stable. |
| 179 | `skill_targets_applied` | Publication à activer | [C02](#c02) | Projeter les résolutions individuelles par commande et cible. |
| 180 | `skill_targets_dodged` | Publication à activer | [C02](#c02) | Projeter les résolutions individuelles par commande et cible. |
| 181 | `max_skill_targets` | Publication à activer | [C02](#c02) | Projeter les résolutions individuelles par commande et cible. |
| 182 | `offensive_skills` | Donnée à compléter | [C02](#c02) | Enrichir avec catégorie et mode de ciblage au moment du lancement. |
| 183 | `support_skills` | Donnée à compléter | [C02](#c02) | Enrichir avec catégorie et mode de ciblage au moment du lancement. |
| 184 | `aoe_casts` | Donnée à compléter | [C02](#c02) | Enrichir avec catégorie et mode de ciblage au moment du lancement. |
| 185 | `max_distinct_skills_run` | Publication à activer | [C02](#c02), [D04](#d04) | Joindre par combat_id et regrouper par run et héros. |
| 186 | `turn_response_time` | Donnée à compléter | [C09](#c09) | Enregistrer le début jouable et la réception de commande au serveur. |

### Dégâts et survie

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 187 | `damage_dealt` | Donnée à compléter | [C01](#c01), [C08](#c08) | Exporter dégâts effectifs avec identités, action source, type de cible et lien combat vers run. |
| 188 | `damage_taken` | Donnée à compléter | [C01](#c01), [C08](#c08) | Exporter dégâts effectifs avec identités, action source, type de cible et lien combat vers run. |
| 189 | `max_hit` | Donnée à compléter | [C01](#c01), [C08](#c08) | Exporter dégâts effectifs avec identités, action source, type de cible et lien combat vers run. |
| 190 | `max_action_damage` | Donnée à compléter | [C01](#c01), [C08](#c08) | Exporter dégâts effectifs avec identités, action source, type de cible et lien combat vers run. |
| 191 | `max_combat_damage` | Donnée à compléter | [C01](#c01), [C08](#c08) | Exporter dégâts effectifs avec identités, action source, type de cible et lien combat vers run. |
| 192 | `max_run_damage` | Donnée à compléter | [C01](#c01), [C08](#c08) | Exporter dégâts effectifs avec identités, action source, type de cible et lien combat vers run. |
| 193 | `damage_per_turn` | Donnée à compléter | [C01](#c01), [C08](#c08), [C09](#c09) | Joindre les tours personnels résolus, tours passés compris. |
| 194 | `damage_per_combat` | Donnée à compléter | [C01](#c01), [C08](#c08), [D04](#d04), [C10](#c10), [L08](#l08) | Compter aussi les combats sans dégâts avec un journal complet. |
| 195 | `boss_damage` | Donnée à compléter | [C01](#c01), [C08](#c08), [C05](#c05) | Relier la cible à une instance de boss, hors escortes. |
| 196 | `basic_attack_damage` | Donnée à compléter | [C01](#c01), [C07](#c07), [C08](#c08), [C02](#c02) | Attribuer chaque effet à sa commande et son coût de mana, distinguer attaque de base et compétence. |
| 197 | `skill_damage` | Donnée à compléter | [C01](#c01), [C07](#c07), [C08](#c08), [C02](#c02) | Attribuer chaque effet à sa commande et son coût de mana, distinguer attaque de base et compétence. |
| 198 | `damage_per_mana` | Donnée à compléter | [C01](#c01), [C07](#c07), [C08](#c08), [C02](#c02) | Attribuer chaque effet à sa commande et son coût de mana, distinguer attaque de base et compétence. |
| 199 | `hit_attempts` | Donnée à compléter | [C01](#c01), [C08](#c08), [C10](#c10) | Exporter les tentatives ordonnées par cible avec admissibilité critique et esquive. Exclure les effets de soin. |
| 200 | `hits_landed` | Donnée à compléter | [C01](#c01), [C08](#c08), [C10](#c10) | Exporter les tentatives ordonnées par cible avec admissibilité critique et esquive. Exclure les effets de soin. |
| 201 | `accuracy` | Donnée à compléter | [C01](#c01), [C08](#c08), [C10](#c10) | Exporter les tentatives ordonnées par cible avec admissibilité critique et esquive. Exclure les effets de soin. |
| 202 | `critical_hits` | Donnée à compléter | [C01](#c01), [C08](#c08) | Exporter dégâts effectifs avec identités, action source, type de cible et lien combat vers run. |
| 203 | `critical_damage` | Donnée à compléter | [C01](#c01), [C08](#c08) | Exporter dégâts effectifs avec identités, action source, type de cible et lien combat vers run. |
| 204 | `critical_rate` | Donnée à compléter | [C01](#c01), [C08](#c08), [C10](#c10) | Exporter les tentatives ordonnées par cible avec admissibilité critique et esquive. Exclure les effets de soin. |
| 205 | `best_critical_streak` | Donnée à compléter | [C01](#c01), [C08](#c08), [C10](#c10) | Exporter les tentatives ordonnées par cible avec admissibilité critique et esquive. Exclure les effets de soin. |
| 206 | `dodges` | Donnée à compléter | [C01](#c01), [C08](#c08), [C10](#c10) | Exporter les tentatives ordonnées par cible avec admissibilité critique et esquive. Exclure les effets de soin. |
| 207 | `dodge_rate` | Donnée à compléter | [C01](#c01), [C08](#c08), [C10](#c10) | Exporter les tentatives ordonnées par cible avec admissibilité critique et esquive. Exclure les effets de soin. |
| 208 | `best_dodge_streak` | Donnée à compléter | [C01](#c01), [C08](#c08), [C10](#c10) | Exporter les tentatives ordonnées par cible avec admissibilité critique et esquive. Exclure les effets de soin. |
| 209 | `defended_hits` | Donnée à compléter | [C01](#c01), [C08](#c08) | Figer defending à l’impact et les valeurs avant et après défense pour mesurer la réduction réelle. |
| 210 | `damage_prevented` | Donnée à compléter | [C01](#c01), [C08](#c08) | Figer defending à l’impact et les valeurs avant et après défense pour mesurer la réduction réelle. |
| 211 | `max_survived_hit` | Donnée à compléter | [C01](#c01), [C08](#c08), [D04](#d04), [P07](#p07) | Capturer les PV avant et après chaque effet ainsi que le maximum applicable. |
| 212 | `min_hp_win_ratio` | Donnée à compléter | [C01](#c01), [C08](#c08), [D04](#d04), [P07](#p07) | Capturer les PV avant et après chaque effet ainsi que le maximum applicable. |

### Soins et soutien

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 213 | `healing_done` | Donnée à compléter | [C01](#c01), [C08](#c08) | Conserver l’auteur réel, la cible, la source différée et les PV avant le soin. Relier les deux combattants à leur héros. |
| 214 | `ally_healing` | Donnée à compléter | [C01](#c01), [C08](#c08) | Conserver l’auteur réel, la cible, la source différée et les PV avant le soin. Relier les deux combattants à leur héros. |
| 215 | `self_healing` | Donnée à compléter | [C01](#c01), [C08](#c08) | Conserver l’auteur réel, la cible, la source différée et les PV avant le soin. Relier les deux combattants à leur héros. |
| 216 | `healing_received` | Donnée à compléter | [C01](#c01), [C08](#c08) | Conserver l’auteur réel, la cible, la source différée et les PV avant le soin. Relier les deux combattants à leur héros. |
| 217 | `max_heal` | Donnée à compléter | [C01](#c01), [C08](#c08) | Conserver l’auteur réel, la cible, la source différée et les PV avant le soin. Relier les deux combattants à leur héros. |
| 218 | `max_ally_healing_combat` | Donnée à compléter | [C01](#c01), [C08](#c08) | Conserver l’auteur réel, la cible, la source différée et les PV avant le soin. Relier les deux combattants à leur héros. |
| 219 | `allies_healed` | Donnée à compléter | [C01](#c01), [C08](#c08) | Conserver l’auteur réel, la cible, la source différée et les PV avant le soin. Relier les deux combattants à leur héros. |
| 220 | `emergency_heals` | Donnée à compléter | [C01](#c01), [C08](#c08) | Conserver l’auteur réel, la cible, la source différée et les PV avant le soin. Relier les deux combattants à leur héros. |
| 221 | `mana_restored` | Donnée à compléter | [C01](#c01), [C08](#c08) | Conserver l’auteur réel, la cible, la source différée et les PV avant le soin. Relier les deux combattants à leur héros. |
| 222 | `healing_per_mana` | Donnée à compléter | [C01](#c01), [C08](#c08), [C02](#c02), [C07](#c07) | Rattacher les soins aux compétences payantes et éviter de multiplier le coût par le nombre de cibles. |
| 223 | `support_wins` | Donnée à compléter | [C01](#c01), [C08](#c08), [D04](#d04), [P07](#p07), [D01](#d01) | Associer soin positif sur un allié et victoire personnelle dans le même combat. |
| 224 | `overhealing` | Donnée à compléter | [C01](#c01), [C08](#c08) | Exporter le montant théorique avant plafonnement et le montant réellement rendu. |
| 225 | `buffs_applied` | Donnée à compléter | [C01](#c01), [C08](#c08) | Émettre chaque bonus effectivement appliqué avec source, type et bénéficiaire. |
| 226 | `debuffs_applied` | Mécanique à confirmer | [C01](#c01), [C08](#c08) | Confirmer la mécanique, mesurer les malus appliqués et attribuables par cible. |

### Exploration

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 227 | `floor_transitions` | Publication à activer | [D03](#d03) | Publier chaque transition validée y compris les retours. |
| 228 | `floors_visited` | Donnée à compléter | [D01](#d01), [D03](#d03) | Figer le statut vivant ou fantôme à chaque arrivée. |
| 229 | `deepest_floor_alive` | Donnée à compléter | [D01](#d01), [D03](#d03) | Figer le statut vivant ou fantôme à chaque arrivée. |
| 230 | `rooms_explored` | Donnée à compléter | [D07](#d07) | Visites individuelles identifiées par salle, étage, héros et run, hors fantômes. |
| 231 | `rooms_by_type` | Donnée à compléter | [D06](#d06), [D07](#d07) | Relier l’entrée aux caractéristiques de la salle générée, variante secrète comprise. |
| 232 | `treasure_rooms` | Donnée à compléter | [D06](#d06), [D07](#d07) | Relier l’entrée aux caractéristiques de la salle générée, variante secrète comprise. |
| 233 | `secret_rooms` | Donnée à compléter | [D06](#d06), [D07](#d07) | Relier l’entrée aux caractéristiques de la salle générée, variante secrète comprise. |
| 234 | `secret_variants` | Donnée à compléter | [D06](#d06), [D07](#d07) | Relier l’entrée aux caractéristiques de la salle générée, variante secrète comprise. |
| 235 | `max_rooms_run` | Donnée à compléter | [D07](#d07) | Visites individuelles identifiées par salle, étage, héros et run, hors fantômes. |
| 236 | `exploration_rate` | Donnée à compléter | [D06](#d06), [D07](#d07), [D14](#d14), [L08](#l08) | Dénominateur accessible de même version et ensemble de visites complet. |
| 237 | `full_floors` | Donnée à compléter | [D06](#d06), [D07](#d07), [D14](#d14), [L08](#l08) | Dénominateur accessible de même version et ensemble de visites complet. |
| 238 | `full_exploration_wins` | Donnée à compléter | [D06](#d06), [D07](#d07), [D14](#d14), [L08](#l08), [D01](#d01), [D02](#d02) | Figer le nombre attendu d’étages et de salles, et toutes les visites avant la victoire. |
| 239 | `steps` | Donnée à compléter | [D08](#d08) | Projeter les pas ordonnés et cases distinctes en vie. Ne jamais utiliser un déplacement de fantôme. |
| 240 | `unique_tiles` | Donnée à compléter | [D08](#d08) | Projeter les pas ordonnés et cases distinctes en vie. Ne jamais utiliser un déplacement de fantôme. |
| 241 | `backtrack_rate` | Donnée à compléter | [D08](#d08) | Projeter les pas ordonnés et cases distinctes en vie. Ne jamais utiliser un déplacement de fantôme. |
| 242 | `fewest_steps_win` | Donnée à compléter | [D08](#d08), [D01](#d01), [D02](#d02), [D14](#d14), [L08](#l08) | Comparer les pas en solo à carte et difficulté comparables après contrôle de couverture. |
| 243 | `encounters_triggered` | Donnée à compléter | [D09](#d09) | Identité du déclencheur et types de silhouettes, distincts des monstres du combat. |
| 244 | `mob_encounters_by_kind` | Donnée à compléter | [D09](#d09) | Identité du déclencheur et types de silhouettes, distincts des monstres du combat. |
| 245 | `chests_opened` | Donnée à compléter | [D05](#d05) | Ajouter l’ouvreur et normaliser l’étage, puis adapter le format. |
| 246 | `max_chests_run` | Donnée à compléter | [D05](#d05) | Ajouter l’ouvreur et normaliser l’étage, puis adapter le format. |
| 247 | `all_chests_wins` | Donnée à compléter | [D01](#d01), [D02](#d02), [D05](#d05), [D06](#d06), [D14](#d14), [L08](#l08) | Identifier les coffres accessibles générés et les ouvertures personnelles exhaustives, au moins une possibilité. |
| 248 | `chests_skipped_wins` | Donnée à compléter | [D01](#d01), [D02](#d02), [D05](#d05), [D06](#d06), [D14](#d14), [L08](#l08) | Identifier les coffres accessibles générés et les ouvertures personnelles exhaustives, au moins une possibilité. |
| 249 | `gate_first` | Donnée à compléter | [D10](#d10), [D03](#d03), [D01](#d01) | Capturer la première arrivée d’un vivant et sa transition en groupe. |
| 250 | `trap_hits` | Mécanique à confirmer | [D12](#d12) | Publier le déclenchement si la mécanique devient active. |
| 251 | `trapless_wins` | Mécanique à confirmer | [D12](#d12), [D06](#d06), [D14](#d14), [L08](#l08), [D01](#d01), [D02](#d02) | Au moins un piège actif et couverture de toutes les activations personnelles. |

### Butin et collection

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 252 | `rewards_earned` | Publication à activer | [R02](#r02) | Émettre une ligne par attribution effective, avec identifiant de ligne stable et quantité ajoutée pour les piles. Exclure les recharges. |
| 253 | `items_received` | Publication à activer | [R02](#r02) | Émettre une ligne par attribution effective, avec identifiant de ligne stable et quantité ajoutée pour les piles. Exclure les recharges. |
| 254 | `distinct_items` | Publication à activer | [R02](#r02) | Émettre une ligne par attribution effective, avec identifiant de ligne stable et quantité ajoutée pour les piles. Exclure les recharges. |
| 255 | `rewards_by_source` | Publication à activer | [R02](#r02) | Émettre une ligne par attribution effective, avec identifiant de ligne stable et quantité ajoutée pour les piles. Exclure les recharges. |
| 256 | `chest_claims` | Donnée à compléter | [R04](#r04) | Confirmer la réclamation ou le statut courant en attente par révision, sans compter les refus comme prises. |
| 257 | `boss_loot` | Donnée à compléter | [R02](#r02) | Ventiler les attributions par sous-type de source et par mode de distribution, au bénéficiaire réel. |
| 258 | `monster_loot` | Donnée à compléter | [R02](#r02) | Ventiler les attributions par sous-type de source et par mode de distribution, au bénéficiaire réel. |
| 259 | `unique_party_loot` | Donnée à compléter | [R02](#r02) | Ventiler les attributions par sous-type de source et par mode de distribution, au bénéficiaire réel. |
| 260 | `loot_by_rarity` | Donnée à compléter | [R02](#r02) | Exporter les valeurs à la date du crédit, la quantité, la définition et le mode d’acquisition. |
| 261 | `rare_or_better` | Donnée à compléter | [R02](#r02) | Exporter les valeurs à la date du crédit, la quantité, la définition et le mode d’acquisition. |
| 262 | `epic_or_better` | Donnée à compléter | [R02](#r02) | Exporter les valeurs à la date du crédit, la quantité, la définition et le mode d’acquisition. |
| 263 | `legendary_items` | Donnée à compléter | [R02](#r02) | Exporter les valeurs à la date du crédit, la quantité, la définition et le mode d’acquisition. |
| 264 | `distinct_legendaries` | Donnée à compléter | [R02](#r02) | Exporter les valeurs à la date du crédit, la quantité, la définition et le mode d’acquisition. |
| 265 | `items_by_category` | Donnée à compléter | [R02](#r02) | Exporter les valeurs à la date du crédit, la quantité, la définition et le mode d’acquisition. |
| 266 | `best_loot_run` | Donnée à compléter | [R02](#r02), [R13](#r13), [L08](#l08), [D02](#d02) | Joindre le run et vérifier la réception de toutes les lignes avant le record. |
| 267 | `loot_pending_capacity` | Donnée à compléter | [R04](#r04) | Confirmer la réclamation ou le statut courant en attente par révision, sans compter les refus comme prises. |
| 268 | `item_collection_rate` | Donnée à compléter | [R02](#r02), [R09](#r09), [P05](#p05) | Calculer le dénominateur accessible et versionné, même pour les objets jamais gagnés. |

### Équipement et objets

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 269 | `equipment_changes` | Flux à adapter | [R06](#r06) | Adapter R06 avec une identité de changement. Pour le remplacement par slot, compléter l’état avant et après. R05 est une représentation alternative. |
| 270 | `equipment_replacements` | Flux à adapter | [R06](#r06) | Adapter R06 avec une identité de changement. Pour le remplacement par slot, compléter l’état avant et après. R05 est une représentation alternative. |
| 271 | `slots_used` | Flux à adapter | [R06](#r06) | Adapter R06 avec une identité de changement. Pour le remplacement par slot, compléter l’état avant et après. R05 est une représentation alternative. |
| 272 | `items_unequipped` | Flux à adapter | [R06](#r06) | Adapter R06, distinguer retrait volontaire et déplacement implicite. |
| 273 | `distinct_equipped_items` | Flux à adapter | [R06](#r06) | Adapter R06, distinguer retrait volontaire et déplacement implicite. |
| 274 | `full_loadout` | Donnée à compléter | [R06](#r06), [R08](#r08) | Initialiser les slots, enregistrer les changements atomiques et la compatibilité à deux mains. |
| 275 | `best_gear_rarity` | Donnée à compléter | [R06](#r06), [R09](#r09) | Figer la rareté à la date de pose ou joindre la bonne version du catalogue. |
| 276 | `wins_by_weapon` | Donnée à compléter | [R08](#r08), [D01](#d01), [D02](#d02) | Figer les armes au départ par héros. |
| 277 | `unarmed_wins` | Donnée à compléter | [R08](#r08), [R06](#r06), [R13](#r13), [D14](#d14), [L08](#l08), [D01](#d01), [D02](#d02) | État initial complet et toutes les révisions d’équipement du run, sous réserve qu’une partie sans arme soit permise. |
| 278 | `consumables_used` | Publication à activer | [C04](#c04) | Publier la consommation appliquée avec use_id pour la réconciliation. Aucun cumul avec les débits Reward. |
| 279 | `items_consumed` | Flux à adapter | [R07](#r07) | Adapter le message, compter le débit confirmé une fois. Inclure les charges consommées et exclure les recharges. |
| 280 | `exploration_consumables` | Donnée à compléter | [R07](#r07) | Exporter contexte combat ou exploration, définition, quantité, indicateur de fiole et effets figés. |
| 281 | `healing_potions` | Donnée à compléter | [R07](#r07) | Exporter contexte combat ou exploration, définition, quantité, indicateur de fiole et effets figés. |
| 282 | `mana_potions` | Donnée à compléter | [R07](#r07) | Exporter contexte combat ou exploration, définition, quantité, indicateur de fiole et effets figés. |
| 283 | `buff_potions` | Donnée à compléter | [R07](#r07) | Exporter contexte combat ou exploration, définition, quantité, indicateur de fiole et effets figés. |
| 284 | `consumables_by_item` | Donnée à compléter | [R07](#r07) | Exporter contexte combat ou exploration, définition, quantité, indicateur de fiole et effets figés. |
| 285 | `no_consumable_wins` | Donnée à compléter | [R07](#r07), [R13](#r13), [D14](#d14), [L08](#l08), [D01](#d01), [D02](#d02) | Couverture confirmée des deux contextes et rattachement au run, même pour zéro usage. Inclure les charges de fioles. |
| 286 | `no_heal_wins` | Donnée à compléter | [D01](#d01), [D02](#d02), [D11](#d11), [D14](#d14), [C01](#c01), [C08](#c08), [C10](#c10), [L08](#l08) | Exiger tous les effets en exploration et au combat, sources alliées et régénération comprises. Vérifier les séquences de chaque combat attendu. |
| 287 | `no_damage_wins` | Donnée à compléter | [D01](#d01), [D02](#d02), [D11](#d11), [D14](#d14), [C01](#c01), [C08](#c08), [C10](#c10), [L08](#l08) | Exiger tous les effets en exploration et au combat, sources alliées et régénération comprises. Vérifier les séquences de chaque combat attendu. |

### Économie

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 288 | `gold_earned` | Publication à activer | [R10](#r10) | Publier les crédits d’or de jeu dans une unité fixée, hors transferts et reventes. |
| 289 | `gold_by_source` | Publication à activer | [R10](#r10) | Publier les crédits d’or de jeu dans une unité fixée, hors transferts et reventes. |
| 290 | `gold_balance` | Donnée à compléter | [R11](#r11) | Solde initial, séquence d’écritures définitives, réserves actives et soldes après mouvement. |
| 291 | `gold_spent` | Donnée à compléter | [R11](#r11) | Solde initial, séquence d’écritures définitives, réserves actives et soldes après mouvement. |
| 292 | `largest_gold_gain` | Publication à activer | [R10](#r10) | Publier les crédits d’or de jeu dans une unité fixée, hors transferts et reventes. |
| 293 | `peak_gold_balance` | Donnée à compléter | [R11](#r11) | Solde initial, séquence d’écritures définitives, réserves actives et soldes après mouvement. |
| 294 | `purchases_made` | Mécanique à confirmer | [R12](#r12) | Règlement final, parties et quantités réellement transférées, hors simples réservations. |
| 295 | `sales_completed` | Mécanique à confirmer | [R12](#r12) | Règlement final, parties et quantités réellement transférées, hors simples réservations. |
| 296 | `sale_revenue` | Mécanique à confirmer | [R12](#r12), [R11](#r11) | Réconcilier frais et produit net des ventes avec écritures et remboursements. |
| 297 | `items_sold` | Mécanique à confirmer | [R12](#r12) | Règlement final, parties et quantités réellement transférées, hors simples réservations. |
| 298 | `trades_completed` | Mécanique à confirmer | [R14](#r14) | Publier uniquement les échanges finalisés, résoudre les propriétaires et dédupliquer les partenaires. |
| 299 | `trading_partners` | Mécanique à confirmer | [R14](#r14) | Publier uniquement les échanges finalisés, résoudre les propriétaires et dédupliquer les partenaires. |
| 300 | `market_fees` | Mécanique à confirmer | [R12](#r12), [R11](#r11) | Réconcilier frais et produit net des ventes avec écritures et remboursements. |

### Compte

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 301 | `account_sessions` | SQL ou API | [P06](#p06) | Lire le profil courant, calculer nombre et niveau maximum des héros actifs. |
| 302 | `account_ng_plus` | SQL ou API | [P06](#p06) | Lire le profil courant, calculer nombre et niveau maximum des héros actifs. |
| 303 | `account_actions` | SQL ou API | [L04](#l04) | Séparer les unités par type. Le catalogue des messages inclus doit rester comparable après extension. |
| 304 | `account_last_action` | SQL ou API | [L04](#l04) | Séparer les unités par type. Le catalogue des messages inclus doit rester comparable après extension. |
| 305 | `account_actions_by_type` | SQL ou API | [L04](#l04) | Séparer les unités par type. Le catalogue des messages inclus doit rester comparable après extension. |
| 306 | `account_value_by_type` | SQL ou API | [L04](#l04) | Séparer les unités par type. Le catalogue des messages inclus doit rester comparable après extension. |
| 307 | `account_max_level` | SQL ou API | [P06](#p06) | Lire le profil courant, calculer nombre et niveau maximum des héros actifs. |
| 308 | `active_heroes` | SQL ou API | [P06](#p06) | Lire le profil courant, calculer nombre et niveau maximum des héros actifs. |
| 309 | `classes_played` | SQL ou API | [P05](#p05), [P06](#p06), [D01](#d01) | Dédupliquer par classe, état courant du compte uniquement. |
| 310 | `classes_with_win` | SQL ou API | [P05](#p05), [P06](#p06), [D01](#d01), [D02](#d02) | Figer la preuve si un succès doit survivre au retrait d’un héros. |
| 311 | `account_best_rank` | SQL ou API | [P06](#p06), [L01](#l01) | Ignorer les héros sans rang. |
| 312 | `account_total_xp` | SQL ou API | [P06](#p06), [X03](#x03) | Sommer une seule valeur par héros actif. |
| 313 | `account_won_runs` | SQL ou API | [P06](#p06), [D01](#d01), [D02](#d02) | Dédupliquer le run sur le périmètre des héros actifs. Pour une carrière complète, conserver les propriétaires historiques de D01. |
| 314 | `account_teammates` | Brut à projeter | [D01](#d01) | Projeter le propriétaire au départ, exclure son propre compte et compter les autres comptes distincts. |

### Clans

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 315 | `clan_active_heroes` | Mécanique à confirmer | [P12](#p12), [D01](#d01) | Figer le clan au départ et la date d’activité par héros et compte. |
| 316 | `clan_active_players` | Mécanique à confirmer | [P12](#p12), [D01](#d01) | Figer le clan au départ et la date d’activité par héros et compte. |
| 317 | `clan_xp` | Mécanique à confirmer | [P12](#p12), [X01](#x01), [D01](#d01), [L02](#l02) | Clan à la date de chaque fait, joueurs actifs, période et barème du tableau distinct des clans. |
| 318 | `clan_wins` | Mécanique à confirmer | [P12](#p12), [D01](#d01), [D02](#d02) | Clan de chaque héros à l’instant pertinent, puis décompte distinct du run par clan. |
| 319 | `clan_full_party_wins` | Mécanique à confirmer | [P12](#p12), [D01](#d01), [D02](#d02) | Clan de chaque héros à l’instant pertinent, puis décompte distinct du run par clan. |
| 320 | `clan_bosses` | Mécanique à confirmer | [P12](#p12), [C05](#c05), [D04](#d04), [P07](#p07) | Figer le clan à la fin du combat et dédupliquer les instances créditées entre membres. |
| 321 | `clan_xp_per_player` | Mécanique à confirmer | [P12](#p12), [X01](#x01), [D01](#d01), [L02](#l02) | Clan à la date de chaque fait, joueurs actifs, période et barème du tableau distinct des clans. |
| 322 | `clan_rank` | Mécanique à confirmer | [P12](#p12), [X01](#x01), [D01](#d01), [L02](#l02) | Clan à la date de chaque fait, joueurs actifs, période et barème du tableau distinct des clans. |

### Succès

| Nº | Clé | Chemin | Références directes | À prévoir |
| --- | --- | --- | --- | --- |
| 323 | `achievements_unlocked` | Calcul local à créer | [L05](#l05), [L06](#l06) | Conserver identifiant, première date, libellé et version de règle durablement. |
| 324 | `achievement_progress` | Calcul local à créer | [L05](#l05), [L07](#l07) | Résoudre stat_key vers la donnée, son périmètre, sa cible et son état de couverture. |
| 325 | `achievement_unlocked_at` | Calcul local à créer | [L05](#l05), [L06](#l06) | Conserver identifiant, première date, libellé et version de règle durablement. |
| 326 | `achievement_completion` | Calcul local à créer | [L05](#l05), [L06](#l06), [L07](#l07) | Figer les succès accessibles et actifs, joindre les attributions historiques. |
| 327 | `achievements_remaining` | Calcul local à créer | [L05](#l05), [L06](#l06), [L07](#l07) | Figer les succès accessibles et actifs, joindre les attributions historiques. |
| 328 | `latest_achievement` | Calcul local à créer | [L05](#l05), [L06](#l06) | Conserver identifiant, première date, libellé et version de règle durablement. |
| 329 | `rarest_achievement` | Calcul local à créer | [L05](#l05), [L06](#l06), [L07](#l07) | Mesurer les détenteurs et éligibles de la même cohorte à version et date identiques. |
| 330 | `achievement_unlock_rate` | Calcul local à créer | [L05](#l05), [L06](#l06), [L07](#l07) | Mesurer les détenteurs et éligibles de la même cohorte à version et date identiques. |

## Repères techniques complémentaires

Références distantes vérifiées le 23 décembre 2026. Neuf dépôts sur dev et platform-gitops sur main, faute de branche dev. combat-backend 4680b90, dotnet-backend-template d64ddf7, dungeon-backend d31cb53, frontend-game ef6c422, frontend-public 695cc06, frontend-template 381f52e, leaderboard-backend 01b1828, platform-gitops d22c992, player-backend 2fce6b0, reward-backend 017d6ef. Azure Boards relu. Trafic et déploiement non vérifiés.

- [LeaveRunCommand.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/LeaveRun/LeaveRunCommand.cs)
- [LeaveDungeonRunCommand.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Features/DungeonRunUseCase/LeaveDungeonRun/LeaveDungeonRunCommand.cs)
- [DungeonRun.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Entities/DungeonRun.cs)
- [EncounterCombatStarter.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Services/EncounterCombatStarter.cs)
- [CombatXpLedger.cs](../../../Leaderboard.Infrastructure/Persistence/CombatXpLedger.cs)
- [Flasks.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Flasks.cs)
- [Inventory.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Inventory.cs)
- [Reward.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Reward.cs)
- [leaderboardApi.ts](https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/37a3509a47d7f6b09f549cabb13b7e469932d6bb/app/features/leaderboard/api/leaderboardApi.ts)
- [GameSessionRepository.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Infrastructure/Persistence/Repositories/GameSessionRepository.cs)
- [ADR-GLOB-015-group-rewards-and-ranking.md](../../adr/ADR-GLOB-015-group-rewards-and-ranking.md)
- [Azure #363](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/363)
- [Azure #365](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/365)
- [Azure #366](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/366)
- [Azure #375](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/375)
- [Azure #376](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/376)
- [Azure #377](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/377)
- [GameEventContract.cs](../../../Leaderboard.Contracts/Collection/V1/GameEventContract.cs)
- [RawEventDocument.cs](../../../Leaderboard.Infrastructure/Persistence/Mongo/RawEventDocument.cs)
- [RawEventBatchProcessor.cs](../../../Leaderboard.Infrastructure/Messaging/RawEventBatchProcessor.cs)
- [GameEventHeroRankingDecoder.cs](../../../Leaderboard.Infrastructure/Warehouse/GameEventHeroRankingDecoder.cs)
- [WarehouseRunParticipant.cs](../../../Leaderboard.Infrastructure/Persistence/Warehouse/WarehouseRunParticipant.cs)
- [HeroCounterDefinition.cs](../../../Leaderboard.Domain/ValueObjects/HeroCounterDefinition.cs)
- [RankingCatalogue.cs](../../../Leaderboard.Domain/ValueObjects/RankingCatalogue.cs)
- [MatchEndTrigger.cs](../../../Leaderboard.Infrastructure/Warehouse/MatchEndTrigger.cs)
- [PlayerActionAggregator.cs](../../../Leaderboard.Domain/Services/PlayerActionAggregator.cs)
- [HeroRankingQueries.Profiles.cs](../../../Leaderboard.Infrastructure/Persistence/Repositories/HeroRankingQueries.Profiles.cs)
- [HeroRankProvider.cs](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/MatchmakingUseCase/HeroRankProvider.cs)
- [OpenChestCommandHandler.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Features/DungeonRunUseCase/OpenChest/OpenChestCommandHandler.cs)
- [OutboxMessages.cs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Messaging/OutboxMessages.cs)
- [RecordCombatXpCommandHandler.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Application/Features/RewardUseCase/RecordCombatXp/RecordCombatXpCommandHandler.cs)
- [CombatResolutionDecoder.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Infrastructure/Messaging/CombatResolutionDecoder.cs)
- [Leaderboard.Infrastructure.csproj](../../../Leaderboard.Infrastructure/Leaderboard.Infrastructure.csproj)
- [Reward.Contracts.csproj](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Contracts/Reward.Contracts.csproj)
- [appsettings.json](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Presentation/appsettings.json)
- [MessagingServiceRegistration.cs](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Infrastructure/Messaging/MessagingServiceRegistration.cs)
- [leaderboard-definitions.json](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/f1f112944b986ee7e17c7928f05a797749ea601e/platform/rabbitmq/leaderboard-definitions.json)
- [rabbitmq.yaml](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/f1f112944b986ee7e17c7928f05a797749ea601e/apps/rewards/overlays/k3s/rabbitmq.yaml)
- [data-services.yaml](https://github.com/ProjectLanternDI3P1P2/platform-gitops/blob/f1f112944b986ee7e17c7928f05a797749ea601e/apps/leaderboard/overlays/k3s/data-services.yaml)
- [group-ranking.md](../../group-ranking.md)
- [progression.md](../../collection/progression.md)
- [Azure #358](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/358)
- [Azure #361](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/361)
- [Azure #364](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/364)
- [Azure #369](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/369)
- [Azure #650](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/650)
- [Azure #1319](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1319)
