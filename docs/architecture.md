# Architecture et règles métier

Cette synthèse complète les [documents d’architecture transversale](architecture)
et les [ADR existants](adr), qui restent conservés dans le dépôt.

## Responsabilités

| Service | Autorité métier |
| --- | --- |
| Player | Comptes, héros actifs, noms/classes, sessions, départs et appartenance des héros |
| Dungeon | Départ et difficulté du run, composition initiale, exploration et résultat accepté |
| Combat | Combattants, tours, actions, effets et preuve terminale |
| Reward | Inventaire, portefeuille, tirage et montant net des récompenses |
| Leaderboard / Progression | Registre individuel d'XP, niveau, faits, classement, périodes et succès |

Le site héberge les écrans de classement et les journaux. Le jeu conserve l'XP live.
La gateway valide le JWT Keycloak et remplace les en-têtes d'identité ; Leaderboard
résout le compte et contrôle l'appartenance auprès de Player pour les lectures privées.

## Circuits et stockage

```mermaid
flowchart TD
    D[Dungeon accepte le résultat] -->|D04 : file dédiée| R[Reward : règlement et montant net]
    D -->|D04 : file dédiée| C[Combat : confirmations]
    D -->|D04 : file dédiée| A[Leaderboard : acceptation et présence]
    R -->|R18| C
    R -->|CombatXp| X[Leaderboard : registre XP]
    C -->|C05| B[Collecteur brut MongoDB]
    X -->|XpAwarded / LevelUp| B
    B --> F[Faits SQL et rapprochement des preuves]
    A --> F
    F --> G[Génération publiée : scores, statistiques, succès]
```

La collecte lit les cinq échanges `*.events`. Elle conserve le corps AMQP original
dans MongoDB avant l'ACK, avec statut de validation, même pour les types inconnus,
messages invalides et doublons. Les circuits dédiés D04, R18 et XP sur les échanges
`*.progression` ont des files indépendantes par service. Le collecteur ne verse pas d'XP.

PostgreSQL conserve les registres métier et les projections. Une **génération** est
un état publié du warehouse ; un **rebuild** en construit un nouveau avec checkpoints.
Les lecteurs gardent la génération précédente jusqu'à la transaction d'activation.
La projection **v9** réutilise les faits SQL introduits en v8 et applique les incréments.
Une ancienne projection ou un nouveau décodage peut exiger le brut MongoDB conservé.
Un champ jamais émis ne peut pas être reconstitué par un rejeu.

Une seule reconstruction peut être en attente ou en cours. Les fins de partie
réveillent le worker ; un contrôle périodique vérifie aussi faits, profils et règles.
Les réglages et opérations sont dans l'[exploitation](deployment-configuration.md).

## XP et déduplication

Reward conserve un tirage unique par combat gagné. La formule 2 exclut les héros KO
et réduit de **15 %** le montant d'un run démarré à plusieurs héros, arrondi à
l'entier inférieur et jamais sous 1. Le message porte le montant déjà net.
Les crédits de formule 1 ne prouvent pas le même état KO des bénéficiaires.

Leaderboard vérifie les départs via Player. Un départ strictement antérieur à la
fin du combat exclut le héros ; l'égalité ne l'exclut pas. La première décision
acceptée est conservée au rejeu. Une indisponibilité de Player laisse le traitement
en attente ; elle ne permet pas de supposer la présence.

| Registre | Rôle |
| --- | --- |
| `combat_xp_receipts` | Premier message Reward accepté, contexte et version de formule du combat |
| `combat_xp_decisions` | Bénéficiaires proposés, présence et dates du contrôle |
| `hero_xp_awards` | Crédits réellement versés, unicité `(combat_id, hero_id)`, cumul, niveaux et événements d'outbox |

Les décisions, crédits et événements de sortie sont transactionnels et protégés par
des verrous pris dans un ordre stable. Une reprise conserve les identifiants persistés.
Recalculer une projection ne relance jamais un tirage ni un crédit métier.

Les gains acquis restent après un KO, départ ou échec ultérieur. Une clôture de
donjon ne donne aucun bonus d'XP. Le coût du niveau N au suivant vaut
`100 × N × (N + 9)` ; après n passages, le seuil est
`100 × n × (n + 1) × (n + 14) / 3`. L'XP excédentaire est reportée.
Le niveau XP et le niveau personnel de donjon sont deux notions distinctes.

## Résultats et groupes

La taille de groupe vient du départ D01, jamais du nombre de survivants.
`runs_solo` et `runs_in_party` distinguent les runs démarrés seul ou à plusieurs.
Une taille inconnue reste inconnue. Les coéquipiers affichés sont résolus depuis
les profils actifs et leurs références publiques.

La politique de résultats conserve le groupe initial dans les parties terminées.
À la victoire collective, seuls les héros du résultat gagnent individuellement ;
les autres reçoivent une défaite. Un abandon collectif prime. Une absence ne prouve
pas un KO, et une déconnexion SignalR ne constitue pas un départ. Un changement de
ce dénominateur doit être explicite et versionné.

## Score et périodes

Le score par défaut vaut **XP + 50 × donjons gagnés + 5 × boss + 2 × mini-boss**.
Les coefficients publiés font partie de la génération. Seules huit entrées sont
pondérables : `total-xp`, `level`, `lobbies_joined`, `dungeons_started`,
`games_completed`, `dungeons_completed`, `bosses_killed`, `secondary_bosses_killed`.
Les multiplicateurs sont des entiers non négatifs et doivent être identiques sur les répliques.

C05 apporte les monstres confirmés, avec rapprochement de D04 et de l'éligibilité.
Une victoire exige la confirmation Reward ; un KO, départ anticipé ou défaut de
preuve exclut les points concernés. C03 ne donne pas une seconde fois les points.
Une victoire de donjon seule ne prouve pas une élimination de boss.

Les semaines commencent le lundi à 00 h UTC, les saisons sont des trimestres UTC,
avec borne finale exclue. La première publication après la borne clôt la période.
Un fait tardif peut produire une révision avec les coefficients déjà publiés.
Les classements périodiques utilisent les quatre composantes du barème initial ;
une configuration de cumul plus large n'étend pas ce calcul périodique.
Un podium officiel exige une saison close et couverte, avec au moins trois héros.

## Preuves et succès

D14 annonce les combats et flux attendus ; C10 et R13 ferment leurs périmètres.
Les contrôles rapprochent séquences, identités, révisions et états de ressources.
La révision maximale fait foi. Une absence des preuves D04 et C05 peut être
détectée si le combat figure dans un bilan attendu conservé.

Une preuve absente ou contradictoire ne vaut pas zéro. Les défis « sans dégât »,
« sans soin » ou « sans consommable » attendent tous les flux requis. Une recharge
de fiole n'est ni du butin ni une consommation ; R07 mesure le débit, l'effet mesure
l'application. Les mouvements de portefeuille distinguent revenu, réservation et
dépense ; une séquence incohérente suspend le portefeuille concerné.

Les succès ont une règle versionnée, une évaluation et une première attribution
persistée hors de la génération. Une correction des compteurs ne révoque pas
silencieusement une attribution acquise. La rareté utilise la cohorte de la version.
Les 100 règles actuelles et leur lecture sont décrites dans l'[API](statistics-explorer.md).

## Identité et suppressions

Les noms, classes et liens publics viennent de Player. Le contrôle périodique des
profils peut déclencher une publication sans nouvelle partie. Un appel de profils
en échec ne permet pas de conclure à une suppression.

Un héros supprimé sort des classements et snapshots ; son exclusion empêche qu'un
rejeu partiel recrée le lien au propriétaire. Les crédits XP restent dans leur registre.
Les contributions et succès de compte déjà consolidés survivent à la suppression
d'un héros, sauf objectifs explicitement liés aux héros actifs. La suppression du
compte purge son journal et ses contributions ; un marqueur bloque sa recréation au rejeu.

## Choix techniques et limites

.NET 10, Clean Architecture, CQRS/MediatR, validation FluentValidation, EF Core et
PostgreSQL, MongoDB append-only, RabbitMQ/Protobuf, clients gRPC, sérialisation JSON
System.Text.Json, mapping explicite, configuration `IOptions`, journaux Serilog et
OpenTelemetry. Les dépôts possèdent leurs données et partagent des contrats, sans
bibliothèque métier commune. Les conventions sont dans [Développement](GIT_RULES.md).

Le recalcul des preuves reste global en présence de faits nouveaux ; une publication
de profils seule peut les réutiliser. La fenêtre incrémentale relit la dernière
minute de réception et déduplique les messages déjà publiés. Un import conservant
un très ancien horodatage de réception peut nécessiter un rattrapage explicite.
La rétention, les reprises et la charge doivent être qualifiées avant d'annoncer
une garantie de couverture ou de délai.
