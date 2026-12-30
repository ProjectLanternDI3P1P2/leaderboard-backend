# Lantern · Plan d’action pour les 330 statistiques et les succès

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `Lantern-plan-action.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../passation/README.md) pour reprendre le service.

[Classeur de travail](Lantern-plan-action.xlsx) · [Plan JSON](Lantern-plan-action.json) · [Inventaire de départ](Lantern-inventaire-collecte.md) · [Règles des statistiques](Lantern-statistiques.md) · [Versions et Azure Boards](Lantern-revue-dev.md)

**Objectif de la première livraison** — Conserver les données détaillées déjà reçues et rendre 102 mesures calculables sur l’historique couvert. Pendant ce travail, préparer les preuves de fin de combat. Elles conditionnent le score complet et une partie des succès.

Le plan propose 80 actions. Elles concernent les 69 fiches de l’inventaire, une nouvelle confirmation entre services, sept travaux transverses et trois actions d’interface. Les 501 lignes de champs regroupent 433 propositions de l’inventaire et 68 compléments de conception, notamment les métadonnées de reprise et les preuves de résultat. Les 361 lignes existantes sont séparées dans l’onglet **Présents**. Un champ défini dans un contrat peut encore manquer en production.

## Ordre de livraison proposé

| Lot | Objectif | Actions | Clés du lot | Cumul | P0 | P1 | P2 | Idées de succès | Condition de sortie |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A | Conserver et exploiter l’existant | 18 | 102 | 102 | 38 | 61 | 3 | 0 | Faits rejouables, contrôles des doublons et de la confidentialité, premières projections à parité sur un échantillon complet. |
| B | Fiabiliser le score et ouvrir les succès | 21 | 71 | 173 | 16 | 46 | 9 | 23 | Rapprochement des combats et du score, première attribution unique et contrôle des 54 P0. Seuls les résultats confirmés sont publiés. |
| C | Prouver les actions et les défis | 26 | 126 | 299 | 0 | 118 | 8 | 13 | Réconcilier les bilans par héros. Tester un effet, un combat et un débit manquants, puis leur livraison tardive. |
| D | Compléter les contextes et l’économie | 10 | 13 | 312 | 0 | 4 | 9 | 0 | Contrôler les dénominateurs, les versions de référentiels, les intervalles et les soldes privés. |
| F | Activer selon les règles de jeu | 5 | 18 | 330 | 0 | 0 | 18 | 0 | Valider séparément malus, pièges, marché, échanges et clans. Attendre la couverture de chaque mécanisme avant publication. |

Les lots A à D visent 312 statistiques. F signifie « futur ». Le lot F regroupe 18 mesures dont la mécanique ou le règlement doit être confirmé. Les chiffres sont des cibles de livraison avec des données complètes. Ils ne mesurent pas la couverture en production. Les 54 priorités métier P0 sont réparties entre A et B. Les 36 succès sont des exemples de recette. Une mesure disponible en A peut encore gagner en précision après enrichissement des flux en B.

- **A** exploite les 84 mesures accessibles via SQL ou API et les 18 dépendantes du brut. Les rangs utilisent le score publié avec son état de couverture. Les ambiguïtés historiques restent signalées.
- **B** complète les sources, les périodes et le score. Les 23 premiers exemples de succès deviennent testables si leurs preuves sont présentes. Pour la statistique 106, contrôler les états finaux et la présence de chaque membre.
- **C** ajoute les journaux détaillés. Il rend testables les 13 autres exemples. Commencer les captures coûteuses à reconstituer dès que leur schéma est stable, même si les écrans arrivent plus tard.
- **D** complète les dénominateurs et référentiels. Les options P13 et P15 sont utiles en cas de besoin de synchronisation ou d’analyse par sélection de héros.
- **F** réserve huit statistiques de clan, cinq de marché, deux d’échange, deux de pièges et une de malus. Les activer séparément.

## À lancer en premier

1. **Leaderboard et Plateforme** — Valider les règles de départ et de score, installer les tables de faits, les contrôles de couverture et les files dédiées. Livrer le lecteur versionné avant les nouvelles publications.
2. **Player et Dungeon** — Figer dès l’entrée le joueur, le héros et l’heure. Garder la liste initiale même si le groupe se réduit. Définir ensemble la phase et la date effective d’une sortie. Intégrer P09 dans D01.
3. **Combat, Dungeon et Reward** — Tester une victoire et une défaite complètes avec D04, R18 et C05 avant de compter les boss. Les tests de score sur messages simulés ne prouvent pas cette livraison.
4. **Progression** — Conserver la décision d’éligibilité de chaque héros et le contexte du gain avant filtrage. Ne jamais rejouer un crédit pour rétablir un historique analytique.

## Décisions à prendre avant publication

| Sujet | Proposition et conséquence |
|---|---|
| Sortie individuelle | Reproduire d’abord le calcul actuel de games_completed, qui garde les participants initiaux. L’ADR-GLOB-015 proposé exclurait les sortants. Conserver les états nécessaires aux deux lectures. Versionner le choix avant de recalculer séries, victoires et défaites. |
| Résultat de combat | Dungeon crée une acceptation durable sur victoire et défaite. Reward confirme le traitement définitif des victoires. R18 est la solution proposée si aucune confirmation équivalente ne peut être réutilisée. Le service Combat assemble C05. Les champs heroes[].eligible et heroes[].reason sont déterminés par Leaderboard lors du rapprochement avec P07. L’XP suit toujours son circuit dédié. |
| Score et éligibilité | Conserver le barème par défaut, XP + 50 par victoire de donjon + 5 par boss + 2 par mini-boss. Les composantes de boss exigent des monstres vaincus identifiés et un héros éligible. Une composante attendue mais manquante reste indisponible. |
| Rétroactivité | Activer par défaut une règle à partir de sa date d’effet et de la première couverture complète. Une reprise antérieure exige une décision explicite et des faits vérifiables. Préserver les attributions passées. |
| Coût et historique | Garder les faits par héros, action, cible et effet. Grouper les journaux par combat ou étage et conserver les séquences. Mesurer volume et retard avant généralisation. Une agrégation seule perd les preuves des futurs records. |

## Guide par squad

Chaque ligne porte un ordre de travail tel que **B.09** et une référence métier telle que **D04**. Les tâches indépendantes peuvent avancer en parallèle. Les dépendances désignent une capacité disponible. Pour une instance de jeu, les conditions d’émission dépendent du résultat, notamment pour R18. Les lettres devant les champs indiquent le lot qui les requiert. Les types et la distinction entre publication, RPC et stockage figurent dans **Champs**.

| Responsabilité | Actions | Clés directes | Dont P0 | Premier objectif |
| --- | --- | --- | --- | --- |
| [Leaderboard](#s0) | 13 | 57 | 10 | Installer les faits détaillés et le contrôle de couverture avant les agrégats. |
| [Player](#s1) | 15 | 77 | 14 | Distinguer départ de lobby et départ de partie. Figer les niveaux du héros. |
| [Dungeon](#s2) | 14 | 167 | 38 | Conserver le groupe initial et les états finaux. Confirmer chaque combat accepté. |
| [Combat](#s3) | 13 | 97 | 5 | Produire un résultat terminal vérifiable, puis les actions et effets ordonnés. |
| [Reward](#s4) | 18 | 46 | 0 | Confirmer le traitement des victoires, séparer gains, recharges et débits. |
| [Progression](#s5) | 3 | 36 | 12 | Conserver le contexte du gain et la décision d’éligibilité par combat. |
| [Plateforme](#s6) | 1 | 0 | 0 | Vérifier en environnement les files, les rejets et la capacité de reprise. |
| [Site public](#s7) | 2 | 0 | 0 | Afficher les six compteurs du héros et les données manquantes. |
| [Jeu](#s8) | 1 | 0 | 0 | Utiliser les rangs publiés et les filtres du service. |

Les nombres de clés par squad reflètent les liens directs de l’inventaire. Une clé peut avoir plusieurs sources. Les travaux transverses et clients ne sont pas des sources de gameplay. Progression fait partie du service Leaderboard.

<a id="s0"></a>
### Leaderboard

<a id="t01"></a>
#### A.01 · T01 · Contrat et règles de calcul

**Cadrer** · Proposition du plan

Valider la sémantique du départ, de la victoire, du KO, de la présence et des compteurs. Versionner le barème et définir une date de début par mesure.

- **Recette** — Un sortant, un KO et un abandon collectif ont trois raisons distinctes. Les résultats actuels restent reproductibles.

<a id="t02"></a>
#### A.02 · T02 · Ingestion et tables de faits

**Outiller** · Proposition du plan · Dépend de [T01](#t01)

Partager les schémas avec les producteurs. Accepter les valeurs zéro légitimes et les bilans vides. Préparer les migrations, le lecteur versionné, les clés métier et le suivi des lots.

- **Champs** — **A** `fact_id`, `source_message_id`, `fact_key`, `occurred_at`, `received_at`, `schema_version`, `revision`, `source_seq`, `supersedes_id`, `checkpoint`
- **Recette** — Rejouer les mêmes données dans le désordre donne les mêmes lignes et totaux. Un message illisible reste traçable et ne compte pas.

<a id="l08"></a>
#### A.04 · L08 · EvidenceValidated

**Créer en SQL** · Proposé · [Fiche L08](Lantern-inventaire-collecte.md#l08) · Dépend de [T02](#t02)

Enregistrer la couverture par source, version et héros. Exposer les états complet, en attente, incomplet et inconnu. Ajouter les contrôles métier à chaque nouveau lot.

- **Champs** — **A** `scope`, `scope_id`, `hero_id`, `stream`, `revision`, `expected`, `actual`, `gaps`, `coverage_from`, `verified_at`, `status`, `reason`, `rules_version`
- **Clé métier** — périmètre + instance + héros + flux + révision
- **Statistiques directes** — 141, 144–146, 194, 236–238, 242, 247–248, 251, 266, 277, 285–287
- **Contrôle ou source amont** — 106, 162–165, 187–193, 195–225, 323–330
- **Recette** — Un trou de séquence bloque le succès concerné. Après réception tardive, réévaluer seulement le périmètre affecté.

<a id="l04"></a>
#### A.15 · L04 · Agrégats d’actions joueur

**Étendre en SQL** · SQL local · [Fiche L04](Lantern-inventaire-collecte.md#l04) · Dépend de [T02](#t02)

Figer l’unité et les types inclus. Conserver la relation message, joueur et type même lors de l’ajout de nouveaux journaux.

- **Champs** — **A** `action_unit`, `inclusion_version`
- **Clé métier** — message_id + player_id + action_type
- **Statistiques directes** — 303–306
- **Recette** — Une action multicible ne devient pas trois commandes. L’ajout d’un flux diagnostic ne gonfle pas le total historique.

<a id="l01"></a>
#### A.16 · L01 · Publication du classement

**Étendre en SQL** · SQL local · [Fiche L01](Lantern-inventaire-collecte.md#l01) · Dépend de [D02](#d02) · [X01](#x01) · [X02](#x02) · [P05](#p05) · [L08](#l08)

Projeter les composantes couvertes. Servir la dernière génération complète. En B, raccorder les boss après validation de C05 et D04.

- **Champs** — **A** `rule_version`, `components[].key`, `components[].value`, `components[].weight`, `components[].covered`
- **Clé métier** — generation_id + héros
- **Statistiques directes** — 1, 5–14, 19–26, 121, 311
- **Recette** — Chaque point est explicable. Une source de boss absente est signalée. Le filtre de classe recalcule le rang avant pagination.

<a id="t04"></a>
#### A.17 · T04 · Reprise initiale et calculs disponibles

**Projeter** · Proposition du plan · Dépend de [L01](#l01) · [L04](#l04) · [P01](#p01) · [P06](#p06)

Relire le brut utile une fois si disponible. Matérialiser les faits avant agrégation, dater les lacunes et comparer les résultats aux compteurs existants.

- **Recette** — Un changement de formule sur les faits conservés donne le même résultat qu’une reprise témoin sans nouvelle lecture du brut.

<a id="l02"></a>
#### B.14 · L02 · RankingPeriodClosed

**Créer en SQL** · Proposé · [Fiche L02](Lantern-inventaire-collecte.md#l02) · Dépend de [L01](#l01) · [C05](#c05)

Définir semaine et saison en UTC, règles de clôture et correction. Agréger XP au crédit, victoire à la clôture et boss à la fin acceptée.

- **Champs** — **B** `period_id`, `kind`, `start_at`, `end_at`, `cutoff_at`, `rules_version`, `revision`, `final`
- **Clé métier** — period_id + révision
- **Statistiques directes** — 14–18, 22–24, 317, 321–322
- **Recette** — Un fait exactement à la borne de fin passe dans la période suivante. Une arrivée tardive révise le bon intervalle.

<a id="l03"></a>
#### B.15 · L03 · RankSnapshotRecorded

**Créer en SQL** · Proposé · [Fiche L03](Lantern-inventaire-collecte.md#l03) · Dépend de [L02](#l02)

Conserver publiquement les rangs autorisés et en interne la population de référence par date, classe, tri et version. Capturer les premiers relevés dès que possible.

- **Champs** — **B** `snapshot_id`, `generation_id`, `period_id`, `scope`, `class_code`, `sort_key`, `hero_id`, `rank`, `population`, `score`, `captured_at`, `final`, `rule_version`
- **Clé métier** — relevé + périmètre + héros
- **Statistiques directes** — 19–26
- **Recette** — Deux relevés comparables permettent une variation. Hors classement reste distinct de zéro. Un podium ne compte qu’à la clôture officielle.

<a id="l05"></a>
#### B.16 · L05 · AchievementRulePublished

**Créer en SQL** · Proposé · [Fiche L05](Lantern-inventaire-collecte.md#l05) · Dépend de [L08](#l08)

Définir règles par héros, niveaux de preuve, fenêtres, version et rétroactivité. Démarrer avec des seuils sur gains et victoires confirmés.

- **Champs** — **B** `achievement_id`, `version`, `label`, `stat_key`, `operator`, `target`, `scope`, `eligible_filter`, `active_from`, `retired_at`, `retroactive`, `window_kind`, `required_streams`, `required_versions`, `evidence_policy`, `unit`
- **Clé métier** — achievement_id + version
- **Statistiques directes** — 323–330
- **Recette** — Un changement de seuil crée une version. Une règle retirée reste consultable pour les attributions passées.

<a id="l07"></a>
#### B.17 · L07 · AchievementProgressEvaluated

**Créer en SQL** · Proposé · [Fiche L07](Lantern-inventaire-collecte.md#l07) · Dépend de [L05](#l05) · [L08](#l08)

Évaluer les héros concernés à la clôture puis après correction. Figer les cohortes et conditions de chaque version pour les taux et raretés.

- **Champs** — **B** `hero_id`, `achievement_id`, `version`, `as_of`, `eligible`, `measured_value`, `complete`, `cohort_id`, `coverage_status`, `period_id`
- **Clé métier** — héros + règle + version + date de référence
- **Statistiques directes** — 324, 326–327, 329–330
- **Contrôle ou source amont** — 323, 325, 328
- **Recette** — Inclure les éligibles sans succès. Une mesure incomplète ne débloque rien. Une cohorte vide donne un taux indisponible.

<a id="l06"></a>
#### B.18 · L06 · AchievementGranted

**Créer en SQL** · Proposé · [Fiche L06](Lantern-inventaire-collecte.md#l06) · Dépend de [L05](#l05) · [L07](#l07)

Journal durable distinct des projections. Contrainte unique par héros et succès. Conserver la preuve et la première date. Notification éventuelle après validation de la transaction.

- **Champs** — **B** `hero_id`, `achievement_id`, `rule_version`, `first_granted_at`, `achieved_at`, `observed_value`, `evidence_id`, `generation_id`, `evidence_revision`
- **Clé métier** — hero_id + achievement_id
- **Statistiques directes** — 323, 325–330
- **Recette** — Deux évaluations concurrentes, un recalcul et un changement de seuil conservent une attribution et sa première date.

<a id="t05"></a>
#### B.19 · T05 · Validation du score et des premiers succès

**Vérifier** · Proposition du plan · Dépend de [T04](#t04) · [C05](#c05) · [D14](#d14) · [L02](#l02) · [L03](#l03) · [L06](#l06) · [P03](#p03) · [P10](#p10)

Comparer les résultats avant et après sur une génération isolée. Autoriser les indicateurs validés et conserver le barème publié par génération.

- **Recette** — Valider les 54 P0, le cas sans confirmation Reward, les départs et le délai cible inférieur à cinq minutes après clôture complète.

<a id="t06"></a>
#### C.26 · T06 · Preuves des succès avancés

**Réconcilier** · Proposition du plan · Dépend de [D14](#d14) · [C10](#c10) · [R13](#r13) · [D11](#d11) · [D07](#d07) · [D08](#d08) · [D09](#d09) · [D05](#d05) · [D03](#d03) · [R04](#r04) · [L08](#l08) · [L07](#l07)

Finaliser les bilans D14 par flux activé. Rapprocher combats attendus, compteurs, séquences et versions. Évaluer les seuls succès concernés.

- **Contrôle ou source amont** — 242, 247–248, 251, 277, 285–287
- **Recette** — Tester un combat entier manquant, des effets retardés et un run valide à zéro. Un trou sur les coffres ne bloque pas un succès de soin.

<a id="s1"></a>
### Player

<a id="p04"></a>
#### A.05 · P04 · Suppression de compte

**Conserver** · Collecte câblée · [Fiche P04](Lantern-inventaire-collecte.md#p04) · Dépend de [T02](#t02)

Tester le retrait des identités dans les vues et toutes les nouvelles projections. Ne pas recopier les noms dans les faits.

- **Champs** — Réutiliser les champs existants.
- **Clé métier** — player_id + message_id
- **Contrôle ou source amont** — 6–11, 121, 301–302, 307–313
- **Recette** — Une suppression suivie d’une reconstruction ne réaffiche pas le profil.

<a id="p05"></a>
#### A.06 · P05 · Profils de classement

**Réutiliser l’API** · API consultée · [Fiche P05](Lantern-inventaire-collecte.md#p05) · Dépend de [P04](#p04)

Relire les héros actifs et les classes par lots. Ne jamais utiliser leur classe courante comme preuve historique.

- **Champs** — Réutiliser les champs existants.
- **Clé métier** — hero_id
- **Statistiques directes** — 6–11, 21, 268, 309–310
- **Recette** — Un héros invisible ne revient pas via un classement filtré.

<a id="p06"></a>
#### A.07 · P06 · Profil public

**Réutiliser l’API** · API consultée · [Fiche P06](Lantern-inventaire-collecte.md#p06) · Dépend de [P04](#p04)

Distinguer le périmètre actuel du compte de celui du héros historique. Vérifier la définition de CompletedSessionCount.

- **Champs** — Réutiliser les champs existants.
- **Clé métier** — player_id + hero_id
- **Statistiques directes** — 301–302, 307–313
- **Recette** — Un profil sans héros actif est valide. Deux héros ne doublent pas le nombre de sessions du compte.

<a id="p01"></a>
#### A.08 · P01 · ParticipantJoined

**Projeter puis enrichir** · Collecte câblée · [Fiche P01](Lantern-inventaire-collecte.md#p01) · Dépend de [T02](#t02)

Projeter date, joueur, héros, session et créateur à chaque entrée. Ajouter l’ordre et la provenance dans le lot B.

- **Champs** — **B** `transition_seq`, `origin`
- **Clé métier** — session + héros + transition
- **Statistiques directes** — 112–117, 119–120
- **Recette** — Une nouvelle livraison ne compte pas. Une sortie suivie d’une nouvelle entrée valide compte deux fois au total.

<a id="p14"></a>
#### B.01 · P14 · LeaveDungeonRun

**Tracer le RPC** · Autre flux · [Fiche P14](Lantern-inventaire-collecte.md#p14) · Dépend de [T02](#t02)

Conserver la confirmation de Dungeon. Répercuter la sortie effective dans P02. Le RPC reste interne.

- **Champs** — **B** `transition_id`, `hero_id`, `effective_at`
- **Clé métier** — run + joueur
- **Contrôle ou source amont** — 1, 12–14, 28–31, 106–107, 118, 126, 128, 132, 134, 139–161, 166, 211–212, 223, 320
- **Recette** — Un refus, une répétition ou une réponse left=false ne produit aucune nouvelle sortie.

<a id="p02"></a>
#### B.02 · P02 · ParticipantLeft

**Modifier** · Collecte câblée · [Fiche P02](Lantern-inventaire-collecte.md#p02) · Dépend de [P14](#p14) · [P01](#p01)

Ajouter phase et run au départ confirmé. Utiliser une séquence commune aux transitions du joueur dans la session. Le motif volontaire seul est insuffisant.

- **Champs** — **B** `phase`, `run_id`, `effective_at`, `transition_seq`
- **Clé métier** — session + héros + transition
- **Statistiques directes** — 106, 117–118, 120
- **Contrôle ou source amont** — 1, 12–14, 126, 128, 132, 134, 139–161, 166, 211–212, 223, 320
- **Recette** — Deux départs volontaires, l’un avant et l’autre après le lancement, donnent une seule sortie de lobby.

<a id="p07"></a>
#### B.03 · P07 · Départs et éligibilité

**Conserver la décision** · API consultée · [Fiche P07](Lantern-inventaire-collecte.md#p07) · Dépend de [P02](#p02) · [X03](#x03)

Progression garde la décision par combat et héros avec le résultat de la lecture Player. Rejouer avec la décision historique.

- **Champs** — **B** `left_at`, `eligibility_checked_at`, `reason`, `run_id`, `combat_id`, `hero_id`, `combat_ended_at`, `eligible`, `decision_version`
- **Clé métier** — session + run + héros
- **Statistiques directes** — 106, 118, 126, 128, 132, 134, 139–161, 166, 211–212, 223, 320
- **Contrôle ou source amont** — 1, 12–14
- **Recette** — Un départ strictement antérieur à la fin exclut le crédit. À égalité, la règle actuelle ne l’exclut pas. Une API indisponible ne prouve aucune présence.

<a id="p03"></a>
#### B.04 · P03 · HeroCreated

**Activer le contrat** · Contrat seul · [Fiche P03](Lantern-inventaire-collecte.md#p03) · Dépend de [T03](#t03)

Publier à la création persistée avec la date réelle, la classe et le niveau initial. Reprendre uniquement les créations historiques datées.

- **Champs** — **B** `initial_dungeon_level`
- **Clé métier** — hero_id
- **Statistiques directes** — 5, 75
- **Recette** — Un héros sans XP est initialisé une seule fois. La première XP ne remplace jamais la date de création.

<a id="p09"></a>
#### B.05 · P09 · RunRosterFrozen

**Enrichir D01** · Proposé · [Fiche P09](Lantern-inventaire-collecte.md#p09) · Dépend de [D01](#d01)

Fournir au démarrage une ligne par héros avec propriétaire, classe, niveaux et origine. Dungeon incorpore ces champs dans D01. Éviter un deuxième événement de départ.

- **Champs** — **B** `run_id`, `game_session_id`, `hero_id`, `player_id`, `class_code`, `dungeon_level_at_start`, `hero_level_at_start`, `origin`, `matchmaking_group_id` · **F** `clan_id_at_start`
- **Clé métier** — run + héros
- **Statistiques directes** — 86–87, 108–109, 123–124
- **Recette** — Une montée de niveau ou un changement ultérieur de classe ne modifie pas le contexte du départ.

<a id="p10"></a>
#### B.06 · P10 · DungeonProgressRecorded

**Créer** · Proposé · [Fiche P10](Lantern-inventaire-collecte.md#p10) · Dépend de [P09](#p09) · [D02](#d02)

Publier le résultat individuel de progression, y compris les refus et les valeurs inchangées. Importer le niveau courant des anciens héros sans inventer le passé.

- **Champs** — **B** `run_id`, `game_session_id`, `hero_id`, `dungeon_level_before`, `dungeon_level_after`, `eligible`, `reason`, `effective_at`
- **Clé métier** — run + héros
- **Statistiques directes** — 80, 89
- **Recette** — Distinguer niveau de donjon, difficulté jouée, niveau d’XP et NG+ sur un même exemple.

<a id="p08"></a>
#### D.01 · P08 · LobbyClosed

**Créer** · Proposé · [Fiche P08](Lantern-inventaire-collecte.md#p08) · Dépend de [P01](#p01) · [P02](#p02)

Couvrir lancement, annulation et expiration même sans run. Définir la cohorte des lobbies clos.

- **Champs** — **D** `game_session_id`, `closed_at`, `outcome`, `run_id`, `transition_seq`
- **Clé métier** — session + transition
- **Statistiques directes** — 119
- **Recette** — Un lancement et une fermeture sans lancement sur deux sessions rejointes donnent 50 %.

<a id="p11"></a>
#### D.02 · P11 · MatchmakingEntryResolved

**Créer** · Proposé · [Fiche P11](Lantern-inventaire-collecte.md#p11) · Dépend de [P09](#p09)

Figer l’entrée en file, son issue et le groupe formé. Distinguer expiration et annulation.

- **Champs** — **D** `queue_entry_id`, `hero_id`, `entered_at`, `resolved_at`, `outcome`, `group_id`, `game_session_id`, `rank_at_entry`
- **Clé métier** — queue_entry_id
- **Statistiques directes** — 122
- **Recette** — Une recherche annulée ne rallonge pas le délai moyen des recherches réussies.

<a id="p15"></a>
#### D.03 · P15 · LobbyHeroChanged

**Option de détail** · Proposé · [Fiche P15](Lantern-inventaire-collecte.md#p15) · Dépend de [P01](#p01)

Si le temps par sélection est souhaité, garder chaque changement sans recréer une adhésion. L’attente actuelle se mesure par joueur.

- **Champs** — **D** `game_session_id`, `player_id`, `previous_hero_id`, `hero_id`, `changed_at`, `transition_seq`
- **Clé métier** — session + joueur + transition
- **Contrôle ou source amont** — 112–120
- **Recette** — Un changement de héros conserve une seule entrée et le temps d’attente initial.

<a id="p13"></a>
#### D.04 · P13 · HeroVisibilityChanged

**Option de synchronisation** · Proposé · [Fiche P13](Lantern-inventaire-collecte.md#p13) · Dépend de [P05](#p05)

Si le rafraîchissement par API ne suffit pas, invalider les caches par révision pour chaque changement de visibilité.

- **Champs** — **D** `hero_id`, `player_id`, `visible`, `effective_at`, `revision`
- **Clé métier** — héros + version
- **Contrôle ou source amont** — 6–11, 301–302, 307–313
- **Recette** — Une révision ancienne reçue après un retrait ne réactive pas le profil.

<a id="p12"></a>
#### F.01 · P12 · ClanMembershipChanged

**Conditionnel** · Futur · [Fiche P12](Lantern-inventaire-collecte.md#p12) · Dépend de [P09](#p09) · [L02](#l02)

Après validation de la mécanique de clan, dater les adhésions et renseigner le clan à l’occurrence dans les acteurs de tous les producteurs concernés.

- **Champs** — **F** `hero_id`, `player_id`, `clan_id`, `effective_at`, `membership_seq`, `known`, `member_kind`
- **Clé métier** — héros + date effective + séquence
- **Statistiques directes** — 315–322
- **Recette** — Un changement de clan ne déplace pas les gains antérieurs. Sans clan et clan inconnu restent distincts.

<a id="s2"></a>
### Dungeon

<a id="d01"></a>
#### A.09 · D01 · DungeonRunStarted

**Projeter puis enrichir** · Collecte câblée · [Fiche D01](Lantern-inventaire-collecte.md#d01) · Dépend de [T02](#t02)

Conserver immédiatement occurred_at comme started_at, propriétaire, héros et étage initial par run. En B, intégrer le contexte P09 et la difficulté réelle.

- **Champs** — **A** `started_at`, `party_size` · **B** `dungeon_level`, `generator_version`, `ruleset_version` · **C** `floor_count`, `room_count`
- **Clé métier** — dungeon_id = run_id + game_session_id + hero_id
- **Statistiques directes** — 1, 4, 12–14, 16–18, 27–55, 61–63, 67–69, 76–79, 81–88, 90–112, 117–120, 123–124, 158, 223, 228–229, 238, 242, 247–249, 251, 276–277, 285–287, 309–310, 313–319, 321–322
- **Contrôle ou source amont** — 266
- **Recette** — Une partie de trois héros terminée à deux reste une partie de trois. La durée reste calculable après reconstruction.

<a id="d02"></a>
#### A.10 · D02 · DungeonRunEnded

**Projeter puis enrichir** · Collecte câblée · [Fiche D02](Lantern-inventaire-collecte.md#d02) · Dépend de [D01](#d01)

Conserver issue collective, étage, heure et ensemble terminal. Produire une ligne par héros initial et garder séparément sortie et état final. En B, relier D14.

- **Champs** — **A** `ended_at`, `personal_outcome`, `outcome_policy_version` · **B** `completion_revision`, `terminal_combat_id`, `coverage_id`
- **Clé métier** — run + session + message terminal + héros
- **Statistiques directes** — 1, 4, 12–14, 16–18, 28–39, 41–55, 61–63, 67–69, 76–79, 82, 84–88, 93–99, 103–112, 124, 238, 242, 247–248, 251, 266, 276–277, 285–287, 310, 313, 318–319
- **Contrôle ou source amont** — 160–161
- **Recette** — Une clôture reçue en premier est réconciliée. Un terminal contradictoire à révision égale déclenche une alerte.

<a id="d04"></a>
#### B.09 · D04 · CombatResolved

**Adapter et diffuser** · Autre flux · [Fiche D04](Lantern-inventaire-collecte.md#d04) · Dépend de [C06](#c06) · [T03](#t03)

À l’acceptation persistée, fournir la même preuve à Combat et à Leaderboard via des liaisons indépendantes. Préserver la livraison à Reward et les résultats perdus.

- **Champs** — **B** `encounter_id`, `dungeon_acceptance_id`, `resolution_seq`, `participants[].state_known`, `time_origin`, `combat_ended_at`
- **Clé métier** — combat_id + héros
- **Statistiques directes** — 106, 125–135, 139–161, 166, 185, 194, 211–212, 223, 320
- **Contrôle ou source amont** — 1, 12–14, 136–138, 163, 195
- **Recette** — Une défaite sans XP et une victoire avec un KO sont toutes deux présentes. Le même combat conserve le même identifiant d’acceptation après reprise.

<a id="d14"></a>
#### B.13 · D14 · RunEvidenceClosed

**Créer** · Proposé · [Fiche D14](Lantern-inventaire-collecte.md#d14) · Dépend de [D02](#d02) · [D04](#d04) · [P02](#p02)

Figer présence et état final par participant initial, y compris les sortants. En C, ajouter la liste des combats attendus et les bilans de chaque flux activé.

- **Champs** — **B** `run_id`, `hero_id`, `revision`, `final_state`, `presence_until`, `exit_reason`, `coverage_start`, `complete` · **C** `expected_combat_ids`, `streams[].kind`, `streams[].count`, `streams[].last_seq`, `streams[].first_seq`, `streams[].revision`
- **Clé métier** — run + héros + révision
- **Statistiques directes** — 106, 236–238, 242, 247–248, 251, 277, 285–287
- **Recette** — Un seul vainqueur après un départ ne débloque pas Dernier debout. Exiger tous les autres KO et aucune sortie.

<a id="d03"></a>
#### C.12 · D03 · FloorEntered

**Activer et enrichir** · Contrat seul · [Fiche D03](Lantern-inventaire-collecte.md#d03) · Dépend de [D01](#d01)

Émettre les transitions ordonnées, retours inclus, avec présence et état de chaque héros. L’étage initial vient de D01.

- **Champs** — **C** `participants[].is_ghost`, `transition_seq`
- **Clé métier** — transition_id + héros
- **Statistiques directes** — 227–229, 249
- **Recette** — Un aller-retour donne deux transitions. Le premier étage vaut un dans les vues.

<a id="d06"></a>
#### C.13 · D06 · FloorLayoutPublished

**Créer** · Proposé · [Fiche D06](Lantern-inventaire-collecte.md#d06) · Dépend de [D01](#d01)

Figer les salles et coffres réellement accessibles, même si le héros ne les trouve jamais. Conserver la version du générateur.

- **Champs** — **C** `run_id`, `floor_number`, `generator_version`, `rooms[].room_key`, `rooms[].type`, `rooms[].template_id`, `rooms[].accessible`, `chests[].chest_id`, `chests[].accessible` · **F** `traps_active`, `traps[].trap_id`, `traps[].accessible`
- **Clé métier** — run + étage + version
- **Statistiques directes** — 231–234, 236–238, 247–248, 251
- **Recette** — Une salle inaccessible ne rend pas impossible un étage exploré à 100 %.

<a id="d07"></a>
#### C.14 · D07 · RoomEntered

**Créer** · Proposé · [Fiche D07](Lantern-inventaire-collecte.md#d07) · Dépend de [D06](#d06)

Enregistrer l’entrée par héros, apparition incluse. Séparer la visite physique de la révélation de carte du groupe.

- **Champs** — **C** `run_id`, `floor_number`, `hero_id`, `room_key`, `movement_seq`, `is_ghost`, `entry_kind`
- **Clé métier** — run + étage + héros + séquence
- **Statistiques directes** — 230–238
- **Recette** — Deux visites d’une salle ne font qu’une salle unique. Un fantôme ne la découvre pas.

<a id="d08"></a>
#### C.15 · D08 · MovementApplied

**Créer par lots** · Proposé · [Fiche D08](Lantern-inventaire-collecte.md#d08) · Dépend de [D06](#d06)

Conserver les pas validés ordonnés par héros, avec origine, type et coordonnées, compressés par étage.

- **Champs** — **C** `run_id`, `hero_id`, `floor_number`, `steps[].seq`, `steps[].x`, `steps[].y`, `steps[].kind`, `steps[].is_ghost`
- **Clé métier** — run + héros + mouvement
- **Statistiques directes** — 239–242
- **Recette** — Une téléportation et un déplacement fantôme ne gonflent pas les pas normaux. Une séquence manquante bloque le record.

<a id="d09"></a>
#### C.16 · D09 · EncounterTriggered

**Créer** · Proposé · [Fiche D09](Lantern-inventaire-collecte.md#d09) · Dépend de [D04](#d04)

Figer l’initiateur, les éléments de carte et la fonction du gardien. Lier la rencontre au combat accepté par encounter_id.

- **Champs** — **C** `run_id`, `encounter_id`, `floor_number`, `room_key`, `initiator_hero_id`, `trigger`, `guardian_role`, `mobs[].element_id`, `mobs[].kind`
- **Clé métier** — run + encounter_id
- **Statistiques directes** — 160–161, 243–244
- **Recette** — Un boss ordinaire ne donne pas une victoire contre le gardien final. Un déclenchement partagé a un seul initiateur.

<a id="d05"></a>
#### C.17 · D05 · ChestOpened

**Adapter** · Format distinct · [Fiche D05](Lantern-inventaire-collecte.md#d05) · Dépend de [D06](#d06)

Ajouter l’ouvreur actif et relier le coffre au plan et à Reward. Convertir l’étage interne une seule fois.

- **Champs** — **C** `opener_hero_id`, `opener_player_id`, `floor_number`, `room_key`, `command_id`, `chest_id`
- **Clé métier** — run + étage + element_id
- **Statistiques directes** — 245–248
- **Recette** — Un coffre ouvert à deux a un seul ouvreur. L’ouverture ne prouve aucun transfert.

<a id="d11"></a>
#### C.18 · D11 · ExplorationEffectApplied

**Créer** · Proposé · [Fiche D11](Lantern-inventaire-collecte.md#d11) · Dépend de [R16](#r16)

Mesurer les effets réels hors combat, y compris soins, régénération et pertes. Joindre les consommables au débit par use_id.

- **Champs** — **C** `run_id`, `effect_id`, `hero_id`, `floor_number`, `source_kind`, `use_id`, `hp_before`, `hp_after`, `mana_before`, `mana_after`, `seq`
- **Clé métier** — run + effect_id
- **Statistiques directes** — 286–287
- **Recette** — Une perte de 10 suivie d’un soin de 10 invalide le succès sans dégâts malgré un solde net nul.

<a id="d10"></a>
#### D.05 · D10 · GateReached

**Créer** · Proposé · [Fiche D10](Lantern-inventaire-collecte.md#d10) · Dépend de [D03](#d03)

Conserver la première arrivée et l’ordre à chaque porte par transition et héros vivant.

- **Champs** — **D** `run_id`, `hero_id`, `floor_number`, `gate_seq`, `is_ghost`, `transition_id`
- **Clé métier** — run + étage + héros + séquence
- **Statistiques directes** — 249
- **Recette** — Un retour près de la même porte ne crée pas un nouveau premier arrivé.

<a id="d13"></a>
#### D.06 · D13 · RunActivityIntervalClosed

**Créer** · Proposé · [Fiche D13](Lantern-inventaire-collecte.md#d13) · Dépend de [D01](#d01) · [D02](#d02)

Définir avec Player les états pause, attente et activité. Enregistrer des intervalles disjoints et leur règle.

- **Champs** — **D** `run_id`, `hero_id`, `interval_seq`, `started_at`, `ended_at`, `state`, `policy_version`
- **Clé métier** — run + héros + interval_seq
- **Statistiques directes** — 55
- **Recette** — Une pause de cinq minutes dans une partie de vingt minutes donne quinze minutes actives sans autre interruption.

<a id="d12"></a>
#### F.02 · D12 · TrapTriggered

**Conditionnel** · Futur · [Fiche D12](Lantern-inventaire-collecte.md#d12) · Dépend de [D06](#d06) · [D11](#d11)

Après confirmation des pièges jouables, identifier activation, victime et effet. Inclure l’état des pièges dans D06.

- **Champs** — **F** `run_id`, `hero_id`, `floor_number`, `trap_id`, `activation_seq`, `effect_id`
- **Clé métier** — run + trap_id + activation_seq
- **Statistiques directes** — 250–251
- **Recette** — Un run sans piège accessible n’accorde pas un succès d’évitement.

<a id="s3"></a>
### Combat

<a id="c12"></a>
#### B.07 · C12 · CreateCombat

**Réutiliser le RPC** · Autre flux · [Fiche C12](Lantern-inventaire-collecte.md#c12) · Dépend de [D01](#d01)

Dungeon transmet les acteurs. Combat fige les combattants réellement admis et écarte les autorisations de spectateur de tout décompte.

- **Champs** — **B** `participants[].role`, `accepted_at`
- **Clé métier** — run + rencontre + commande
- **Contrôle ou source amont** — 1, 12–14, 106, 125–166, 185, 194–195, 211–212, 223, 320
- **Recette** — Un héros KO au premier combat qui observe le deuxième n’a joué qu’un combat.

<a id="c06"></a>
#### B.08 · C06 · ReportCombatResult

**Réutiliser le RPC** · Autre flux · [Fiche C06](Lantern-inventaire-collecte.md#c06) · Dépend de [C12](#c12)

Conserver PV, mana, KO, heure et commande du résultat. Dungeon crée la preuve d’acceptation à la persistance dans D04.

- **Champs** — Réutiliser les champs existants.
- **Clé métier** — combat_id + encounter_id
- **Statistiques directes** — 142–143
- **Contrôle ou source amont** — 1, 12–14, 106, 125–141, 144–161, 163, 166, 185, 194–195, 211–212, 223, 320
- **Recette** — Un rapport rejeté ou retransmis n’ajoute aucun combat accepté.

<a id="c03"></a>
#### B.11 · C03 · CombatResult

**Garder en interne** · Contrat seul · [Fiche C03](Lantern-inventaire-collecte.md#c03) · Dépend de [C06](#c06)

Garder le résultat candidat et ses monstres jusqu’à la confirmation. Le transmettre dans C05. Aucune seconde source de points.

- **Champs** — Réutiliser les champs existants.
- **Clé métier** — combat_id
- **Contrôle ou source amont** — 1, 12–14, 136–140, 142, 147–161, 163, 166, 195, 320
- **Recette** — Le résultat préparatoire et le résultat confirmé d’un combat ne créditent qu’un boss.

<a id="c05"></a>
#### B.12 · C05 · CombatCompleted

**Activer et enrichir** · Contrat seul · [Fiche C05](Lantern-inventaire-collecte.md#c05) · Dépend de [D04](#d04) · [R18](#r18) · [C03](#c03) · [P07](#p07)

Publier après D04 et, pour une victoire, après R18. Joindre monstres, rangs et résultats individuels. Leaderboard applique la présence confirmée et l’éligibilité finale.

- **Champs** — **B** `heroes[].hero_id`, `heroes[].knocked_out`, `heroes[].hp_end`, `heroes[].hp_max_end`, `heroes[].mana_end`, `heroes[].eligible`, `heroes[].reason`, `encounter_id`, `result.monster_results[].monster.element_id`, `bestiary_version`
- **Clé métier** — combat_id + monster_instance_id + hero_id
- **Statistiques directes** — 1, 12–14, 136–140, 142, 147–159, 163, 166, 195, 320
- **Contrôle ou source amont** — 160–161
- **Recette** — Victoire avec un boss et un mini-boss, sept points supplémentaires par héros éligible. Un KO, un sortant exclu et un spectateur gagnent zéro point de boss.

<a id="c01"></a>
#### C.01 · C01 · CombatStarted

**Activer et enrichir** · Contrat seul · [Fiche C01](Lantern-inventaire-collecte.md#c01) · Dépend de [C12](#c12)

Figer le lien combattant, héros ou monstre, salle, niveaux et ressources initiales. Conserver un identifiant stable compatible avec le contrat pour la salle.

- **Champs** — **C** `encounter_id`, `floor_number`, `room_key`, `encounter_type`, `fighters[].fighter_id`, `fighters[].entity_id`, `fighters[].kind`, `fighters[].hp_start`, `fighters[].hp_max`, `fighters[].mana_start`, `fighters[].mana_max`
- **Clé métier** — combat_id + fighter_id
- **Statistiques directes** — 142, 145–146, 162–165, 167, 169–171, 187–226, 286–287
- **Recette** — Les deux instances d’un même monstre et leurs effets restent distinguables. Aucune confusion entre acteur et cible.

<a id="c07"></a>
#### C.02 · C07 · CombatActionResolved

**Créer** · Proposé · [Fiche C07](Lantern-inventaire-collecte.md#c07) · Dépend de [C01](#c01)

Publier une action appliquée avec ordre serveur et origine humaine ou automatique. Regrouper les lots par combat si nécessaire.

- **Champs** — **C** `combat_id`, `action_seq`, `command_id`, `actor_fighter_id`, `turn_seq`, `kind`, `origin`, `applied`, `skill_id`, `use_id`, `mana_spent`
- **Clé métier** — combat_id + action_seq
- **Statistiques directes** — 145–146, 162–165, 167, 169–171, 196–198, 222
- **Recette** — Une commande appliquée à trois cibles donne une action. Une commande rejetée ne compte pas.

<a id="c02"></a>
#### C.03 · C02 · SkillUsed

**Activer le détail** · Contrat seul · [Fiche C02](Lantern-inventaire-collecte.md#c02) · Dépend de [C07](#c07)

Rattacher la compétence à la commande. Figer la version, les cibles et le coût. Utiliser un identifiant de compétence stable.

- **Champs** — **C** `skill_code`, `category`, `target_mode`, `action_seq`, `skill_version`
- **Clé métier** — combat + command_id + cible
- **Statistiques directes** — 174–185, 196–198, 222
- **Recette** — Le coût d’une compétence de zone est compté une seule fois.

<a id="c09"></a>
#### C.04 · C09 · HeroTurnResolved

**Créer** · Proposé · [Fiche C09](Lantern-inventaire-collecte.md#c09) · Dépend de [C07](#c07)

Dater les tours côté serveur. Distinguer action choisie, passe, expiration et automatisme.

- **Champs** — **C** `combat_id`, `hero_id`, `turn_seq`, `started_at`, `command_received_at`, `ended_at`, `resolution`, `action_seq`
- **Clé métier** — combat + turn_seq + héros
- **Statistiques directes** — 145–146, 168, 172–173, 186, 193
- **Recette** — Une expiration puis une passe automatique représentent un seul tour.

<a id="c08"></a>
#### C.05 · C08 · CombatEffectResolved

**Créer** · Proposé · [Fiche C08](Lantern-inventaire-collecte.md#c08) · Dépend de [C07](#c07) · [C09](#c09)

Émettre une résolution par cible et effet, y compris les échecs. Figer PV, mana, potentiels et état de défense. Relier les effets différés à leur auteur.

- **Champs** — **C** `combat_id`, `effect_seq`, `action_seq`, `turn_seq`, `source_fighter_id`, `target_fighter_id`, `source_kind`, `source_effect_seq`, `kind`, `resolution`, `amount`, `hp_before`, `hp_after`, `hp_max`, `critical`, `crit_eligible`, `dodge_eligible`, `defending`, `raw_amount`, `after_defense`, `effect_code`, `mana_before`, `mana_after`, `mana_max`, `heal_potential`, `caused_ko`
- **Clé métier** — combat_id + effect_seq
- **Statistiques directes** — 141, 162–165, 187–226, 286–287
- **Recette** — Un soin de 20 sur 95/100 vaut 5 utiles et 15 excédentaires. Un KO différé reste attribué à sa source.

<a id="c04"></a>
#### C.10 · C04 · ConsumableUsed

**Activer le détail** · Contrat seul · [Fiche C04](Lantern-inventaire-collecte.md#c04) · Dépend de [C07](#c07) · [R17](#r17)

Rattacher l’usage effectivement appliqué à la commande et au débit R07 par use_id. Séparer quantité appliquée et débit.

- **Champs** — **C** `use_id`, `action_seq`, `run_id`
- **Clé métier** — combat + command_id + use_id
- **Statistiques directes** — 144, 278
- **Contrôle ou source amont** — 285
- **Recette** — Un usage vu dans deux systèmes donne une seule consommation globale.

<a id="c10"></a>
#### C.11 · C10 · CombatEvidenceClosed

**Créer** · Proposé · [Fiche C10](Lantern-inventaire-collecte.md#c10) · Dépend de [C01](#c01) · [C02](#c02) · [C04](#c04) · [C08](#c08) · [C09](#c09)

Produire à la clôture les nombres attendus par type, les bornes de séquence et la révision. Contrôler les trous, les doublons et les bilans à zéro.

- **Champs** — **C** `combat_id`, `revision`, `action_count`, `effect_count`, `turn_count`, `skill_count`, `item_use_count`, `fighter_count`, `last_effect_seq`, `complete`, `last_action_seq`, `last_turn_seq`
- **Clé métier** — combat_id + révision
- **Statistiques directes** — 141, 144–146, 194, 199–201, 204–208, 286–287
- **Contrôle ou source amont** — 162–165, 187–193, 195–198, 202–203, 209–225, 285
- **Recette** — S’il manque un effet, le combat sans dégâts est en attente. L’arrivée de l’effet déclenche une réévaluation.

<a id="c11"></a>
#### D.07 · C11 · BestiaryPublished

**Publier un référentiel** · Proposé · [Fiche C11](Lantern-inventaire-collecte.md#c11) · Dépend de [C05](#c05)

Dater les types de monstres accessibles et leur rang. Versionner le dénominateur de collection.

- **Champs** — **D** `version`, `monster_type_id`, `rank`, `eligibility`, `valid_from`, `valid_to`
- **Clé métier** — version + type de monstre
- **Statistiques directes** — 166
- **Recette** — Un nouveau monstre ne diminue pas rétroactivement une complétion déjà acquise.

<a id="t07"></a>
#### F.03 · T07 · Malus dans CombatEffectResolved

**Conditionnel** · Proposition du plan · Dépend de [C08](#c08)

Si les malus sont activés, typer l’effet négatif et distinguer application, résistance et immunité avec les champs existants de C08.

- **Contrôle ou source amont** — 226
- **Recette** — Un malus résisté ne compte pas comme un effet appliqué.

<a id="s4"></a>
### Reward

<a id="r01"></a>
#### A.11 · R01 · CombatXp

**Adapter la lecture** · File XP dédiée · [Fiche R01](Lantern-inventaire-collecte.md#r01) · Dépend de [T03](#t03)

Progression conserve le message dédié avant filtrage. Aligner la bibliothèque Reward.Contracts avec party_size, contrôler la compatibilité des anciens messages et recouper D01.

- **Champs** — **A** `source_message_id`, `received_at`, `schema_version`
- **Clé métier** — combat_id puis combat_id + hero_id
- **Contrôle ou source amont** — 1–3, 5, 12–15, 56–74, 77–79, 100–101, 312, 317, 321–322
- **Recette** — Avec une ancienne version, une taille manquante reste inconnue sans D01. Une victoire n’engendre qu’un crédit par bénéficiaire.

<a id="r18"></a>
#### B.10 · R18 · CombatRewardsConfirmed

**Créer une confirmation** · Proposition du plan · Dépend de [D04](#d04)

Après traitement définitif d’une victoire, retourner à Combat une preuve durable liée à l’acceptation Dungeon. Réutiliser une preuve équivalente si elle existe. Ne déclencher aucun gain par cette confirmation.

- **Champs** — **B** `rewards_confirmation_id`, `combat_id`, `run_id`, `dungeon_acceptance_id`, `status`, `confirmed_at`, `revision`
- **Contrôle ou source amont** — 1, 12–14, 136–140, 142, 147–161, 163, 166, 195, 320
- **Recette** — Un résultat sans bénéficiaire a un statut explicite. Une erreur temporaire bloque la confirmation. Le rejeu renvoie le même identifiant.

<a id="r16"></a>
#### C.06 · R16 · UseRunConsumable

**Modifier le RPC** · Autre flux · [Fiche R16](Lantern-inventaire-collecte.md#r16) · Dépend de [D01](#d01)

Dungeon transmet le run et une référence d’usage stable pendant l’exploration. Distinguer demande et application effective.

- **Champs** — **C** `run_id`, `use_id`, `applied_at`
- **Clé métier** — héros + opération
- **Contrôle ou source amont** — 279–285
- **Recette** — Le rejeu après une coupure ne retire aucune unité supplémentaire.

<a id="r17"></a>
#### C.07 · R17 · ConsumeCombatConsumable

**Modifier le RPC** · Autre flux · [Fiche R17](Lantern-inventaire-collecte.md#r17) · Dépend de [C07](#c07)

Combat propage combat, action et référence d’usage vers Reward. Fixer la correspondance avec command_id.

- **Champs** — **C** `combat_id`, `use_id`, `action_id`, `applied_at`
- **Clé métier** — run + héros + opération
- **Contrôle ou source amont** — 144, 278–279, 281–285
- **Recette** — Une demande refusée ne produit pas de débit. Le même usage est retrouvable dans Combat et Reward.

<a id="r15"></a>
#### C.08 · R15 · RefillRunFlasks

**Tracer le RPC** · Autre flux · [Fiche R15](Lantern-inventaire-collecte.md#r15) · Dépend de [D01](#d01)

Conserver les piles réellement rechargées et les absences de place à l’entrée du run. Utiliser le bilan R13 pour les totaux.

- **Champs** — **C** `refill_id`, `applied_at`, `stacks[].item_id`, `stacks[].before`, `stacks[].after`, `stacks[].status`
- **Clé métier** — run + héros + type de fiole
- **Contrôle ou source amont** — 252–255, 278–285
- **Recette** — Aucun gain de butin et aucune consommation pour une recharge. Pas de recharge au changement d’étage.

<a id="r07"></a>
#### C.09 · R07 · InventoryItemConsumed

**Adapter** · Format distinct · [Fiche R07](Lantern-inventaire-collecte.md#r07) · Dépend de [R16](#r16) · [R17](#r17) · [R15](#r15)

Projeter le débit réel avec son contexte et ses effets figés. Le solde restant ne mesure pas la quantité consommée.

- **Champs** — **C** `use_id`, `player_id`, `run_id`, `combat_id`, `context`, `is_flask`, `quantity`, `effect_codes`, `catalog_version`, `use_seq`
- **Clé métier** — use_id + héros
- **Statistiques directes** — 279–285
- **Contrôle ou source amont** — 278
- **Recette** — Deux charges consommées donnent deux unités même lorsque la fiole reste en stock avec zéro charge.

<a id="r03"></a>
#### C.19 · R03 · ChestLootGenerated

**Réutiliser en interne** · Format distinct · [Fiche R03](Lantern-inventaire-collecte.md#r03) · Dépend de [D05](#d05)

Conserver le lien coffre, lot de butin et identifiants de génération. Relier R04 et R02 sans compter la génération comme gain.

- **Champs** — Réutiliser les champs existants.
- **Clé métier** — dungeon_run_id + chest_id
- **Contrôle ou source amont** — 245–248, 256, 267
- **Recette** — Un butin généré et jamais réclamé n’augmente pas le nombre d’objets acquis.

<a id="r02"></a>
#### C.20 · R02 · ItemGranted

**Activer et enrichir** · Contrat seul · [Fiche R02](Lantern-inventaire-collecte.md#r02) · Dépend de [D01](#d01)

Émettre la quantité ajoutée par ligne définitivement créditée. Garder la source et le bénéficiaire réels. Omettre item_instance_id pour une pile.

- **Champs** — **C** `grant_line_id`, `run_id`, `combat_id`, `enemy_id`, `chest_id`, `source_detail`, `distribution`, `rarity`, `category`, `catalog_version`, `acquisition_kind`, `grant_seq`
- **Clé métier** — reward_id + grant_line_id + hero_id
- **Statistiques directes** — 252–255, 257–266, 268
- **Recette** — Une pile passant de 5 à 8 crédite 3. Une nouvelle livraison crédite zéro. Deux gains sur une même pile restent deux lignes.

<a id="r04"></a>
#### C.21 · R04 · ChestClaimResolved

**Créer un fait métier** · Format distinct · [Fiche R04](Lantern-inventaire-collecte.md#r04) · Dépend de [R03](#r03) · [R02](#r02)

Publier depuis la transaction du coffre, indépendamment du log de tentative. Conserver le motif et la révision pour chaque état.

- **Champs** — **C** `claim_id`, `reward_id`, `status`, `reason`, `revision`, `transferred_line_ids`
- **Clé métier** — run + coffre + héros + tentative
- **Statistiques directes** — 256, 267
- **Recette** — Un coffre refusé faute de place crédite zéro. Une réclamation ultérieure réussie crédite exactement les lignes transférées.

<a id="r08"></a>
#### C.22 · R08 · RunEquipmentCaptured

**Créer** · Proposé · [Fiche R08](Lantern-inventaire-collecte.md#r08) · Dépend de [D01](#d01)

Figer l’équipement initial par héros, y compris un équipement vide, les emplacements autorisés et leur occupation.

- **Champs** — **C** `run_id`, `hero_id`, `snapshot_id`, `revision`, `effective_at`, `allowed_slots`, `slots[].slot`, `slots[].instance_id`, `slots[].definition_id`, `slots[].is_weapon`, `slots[].rarity`, `complete`
- **Clé métier** — run + héros + révision
- **Statistiques directes** — 274, 276–277
- **Recette** — Une arme à deux mains occupe les bons emplacements. Absence d’arme et état inconnu restent distincts.

<a id="r06"></a>
#### C.23 · R06 · EquipmentChanged

**Adapter** · Format distinct · [Fiche R06](Lantern-inventaire-collecte.md#r06) · Dépend de [R08](#r08)

Publier en une opération les états avant et après de chaque emplacement affecté, y compris les retraits automatiques.

- **Champs** — **C** `change_id`, `player_id`, `run_id`, `equipment_seq`, `slots[].code`, `slots[].before_id`, `slots[].after_id`, `rarity`, `catalog_version`
- **Clé métier** — change_id + emplacement
- **Statistiques directes** — 269–275, 277
- **Recette** — Une arme à deux mains équipée compte une fois, même si deux emplacements changent.

<a id="r05"></a>
#### C.24 · R05 · ItemEquipped

**Dériver de R06** · Contrat seul · [Fiche R05](Lantern-inventaire-collecte.md#r05) · Dépend de [R06](#r06)

Ne pas ouvrir de deuxième flux de comptage. Si un consommateur exige R05, l’obtenir depuis l’opération R06 avec la même identité.

- **Champs** — **C** `change_id`
- **Clé métier** — héros + changement + emplacement
- **Contrôle ou source amont** — 269–271
- **Recette** — Le même équipement vu sous les deux formats compte une fois.

<a id="r13"></a>
#### C.25 · R13 · RunInventoryClosed

**Créer** · Proposé · [Fiche R13](Lantern-inventaire-collecte.md#r13) · Dépend de [R02](#r02) · [R06](#r06) · [R07](#r07) · [R08](#r08) · [R15](#r15)

Publier un bilan par héros, même à zéro, une fois les opérations du run rapprochées. Réviser si une attribution tardive devient effective.

- **Champs** — **C** `run_id`, `hero_id`, `revision`, `exploration_use_count`, `combat_use_count`, `refill_count`, `use_count`, `grant_line_count`, `gear_change_count`, `initial_snapshot_id`, `complete`, `last_use_seq`, `last_gear_seq`, `last_grant_seq`
- **Clé métier** — run + héros + révision
- **Statistiques directes** — 266, 277, 285
- **Recette** — Sans bilan ou si un débit manque, aucun succès sans consommable. Un seul usage de fiole l’invalide.

<a id="r09"></a>
#### D.08 · R09 · ItemCatalogPublished

**Publier un référentiel** · Proposé · [Fiche R09](Lantern-inventaire-collecte.md#r09) · Dépend de [R02](#r02) · [R06](#r06)

Figer classes, raretés, effets et accessibilité par définition et version. Inclure les objets accessibles jamais trouvés.

- **Champs** — **D** `version`, `item_definition_id`, `class_codes`, `rarity`, `category`, `effect_codes`, `accessible`, `valid_from`, `valid_to`
- **Clé métier** — version + définition + classe
- **Statistiques directes** — 268, 275
- **Recette** — L’ajout d’un objet dans une version ultérieure conserve le taux historique.

<a id="r11"></a>
#### D.09 · R11 · WalletEntryPosted

**Créer** · Proposé · [Fiche R11](Lantern-inventaire-collecte.md#r11) · Dépend de [T02](#t02)

Garder l’ouverture et les écritures ordonnées en unités monétaires mineures. Séparer disponible, réservé et définitif. Restreindre la lecture au propriétaire.

- **Champs** — **D** `wallet_id`, `owner_id`, `owner_kind`, `transaction_id`, `ledger_seq`, `currency`, `scale`, `kind`, `status`, `delta_minor`, `balance_after_minor`, `held_after_minor`, `reversal_of`, `transaction_source`, `source_id` · **F** `market_id`
- **Clé métier** — wallet_id + ledger_seq
- **Statistiques directes** — 290–291, 293, 296, 300
- **Contrôle ou source amont** — 288–289, 292
- **Recette** — Réserver puis libérer une somme ne crée aucune dépense. Un transfert interne ne crée aucun revenu.

<a id="r10"></a>
#### D.10 · R10 · GoldEarned

**Activer ou dériver** · Contrat seul · [Fiche R10](Lantern-inventaire-collecte.md#r10) · Dépend de [R11](#r11)

Projeter les seuls crédits de jeu validés du registre. Si le contrat commun est requis, reprendre le même identifiant de transaction.

- **Champs** — **D** `currency`, `scale`, `origin`
- **Clé métier** — gold_transaction_id + portefeuille
- **Statistiques directes** — 288–289, 292
- **Recette** — Un gain lu dans le registre et dans GoldEarned ne double pas le montant.

<a id="r12"></a>
#### F.04 · R12 · MarketSettlementRecorded

**Conditionnel** · Futur · [Fiche R12](Lantern-inventaire-collecte.md#r12) · Dépend de [R11](#r11)

Après validation du règlement du marché, relier les deux parties, les lignes, les frais et les remboursements au registre.

- **Champs** — **F** `market_id`, `revision`, `buyer_id`, `seller_id`, `owner_kind`, `listing_id`, `status`, `lines[].line_id`, `lines[].quantity`, `gross_minor`, `fee_minor`, `refund_minor`, `currency`, `settlement_ids`
- **Clé métier** — market_id + révision + ligne
- **Statistiques directes** — 294–297, 300
- **Recette** — Une vente annulée ne crée aucune vente définitive. Une rectification conserve une trace comptable.

<a id="r14"></a>
#### F.05 · R14 · TradeSettled

**Conditionnel** · Futur · [Fiche R14](Lantern-inventaire-collecte.md#r14) · Dépend de [R11](#r11)

Après validation des échanges, relier les transferts des deux parties à une transaction définitive.

- **Champs** — **F** `trade_id`, `revision`, `initiator_id`, `counterparty_id`, `owner_kind`, `status`, `transfer_ids`, `settled_at`
- **Clé métier** — trade_id + révision
- **Statistiques directes** — 298–299
- **Recette** — Une offre refusée ne compte pas. Deux transferts pour le même échange donnent un échange par participant.

<a id="s5"></a>
### Progression

<a id="x03"></a>
#### A.12 · X03 · hero_xp_awards

**Étendre en SQL** · SQL local · [Fiche X03](Lantern-inventaire-collecte.md#x03) · Dépend de [R01](#r01)

Conserver le contexte source, la date d’écriture et la courbe. Séparer décisions refusées et crédits comptabilisés.

- **Champs** — **A** `credited_at`, `curve_version`
- **Clé métier** — combat_id + hero_id
- **Statistiques directes** — 2–3, 13–15, 56–74, 77–79, 100–101, 312
- **Recette** — La somme des montants correspond au registre. Une décision négative ne produit aucune ligne de crédit.

<a id="x01"></a>
#### A.13 · X01 · XpAwarded

**Conserver** · Collecte câblée · [Fiche X01](Lantern-inventaire-collecte.md#x01) · Dépend de [X03](#x03)

Joindre le fait au registre par xp_award_id et au run par X03. Réutiliser le montant net après réduction de groupe.

- **Champs** — Réutiliser les champs existants.
- **Clé métier** — xp_award_id et couple combat + héros
- **Statistiques directes** — 1–3, 5, 12, 56–59, 317, 321–322
- **Recette** — Le même gain reçu en SQL et par événement ne compte qu’une fois. Ne jamais sommer total_xp_after.

<a id="x02"></a>
#### A.14 · X02 · LevelUp

**Enrichir** · Collecte câblée · [Fiche X02](Lantern-inventaire-collecte.md#x02) · Dépend de [X01](#x01)

Figer la courbe et lier les niveaux précédent et suivant au crédit déclencheur.

- **Champs** — **A** `curve_version`
- **Clé métier** — xp_award_id + héros
- **Statistiques directes** — 3, 5, 56–59, 71–74
- **Recette** — Un crédit passant du niveau 4 à 6 fait gagner deux niveaux pour un seul crédit.

<a id="s6"></a>
### Plateforme

<a id="t03"></a>
#### A.03 · T03 · Files et supervision

**Configurer** · Proposition du plan · Dépend de [T02](#t02)

Préparer une file dédiée par consommateur, les liaisons, rejets, alertes et mesures de retard. Tester les paramètres effectifs des producteurs en préproduction.

- **Champs** — **A** `consumer`, `stream`, `lag_seconds`, `rejected_count`, `duplicate_count`, `last_success_at`
- **Recette** — Une panne du collecteur laisse fonctionner Reward. Une reprise ne crédite personne une seconde fois.

<a id="s7"></a>
### Site public

<a id="u01"></a>
#### A.18 · U01 · Catalogue et historique

**Afficher** · Proposition du plan · Dépend de [T04](#t04)

Aligner les six compteurs du héros, ajouter solo et groupe, rendre visibles le périmètre, la date, les composantes manquantes et l’historique de groupe.

- **Recette** — Tester zéro, absence de données, suppression, profil privé, égalité et héros hors du top 50.

<a id="u03"></a>
#### B.21 · U03 · Succès et périodes

**Afficher** · Proposition du plan · Dépend de [T05](#t05)

Afficher période, progression, date, définition et couverture. Masquer les preuves techniques ou privées.

- **Recette** — Un succès acquis reste affiché après retrait de la règle. Une période absente ne bascule pas sur le cumul.

<a id="s8"></a>
### Jeu

<a id="u02"></a>
#### B.20 · U02 · Classement en jeu

**Afficher** · Proposition du plan · Dépend de [T05](#t05)

Lire le même classement que le site avec rang personnel, tri et filtre de classe. Distinguer XP instantanée et classement publié.

- **Recette** — Même génération, même rang sur les deux clients. Un héros hors top 50 voit sa position.

## Passages entre équipes

| Lot | Coordination | Références | Travail partagé | Critère de validation |
| --- | --- | --- | --- | --- |
| A | Toutes les squads → Leaderboard | [T01](#t01) · [T02](#t02) · [T03](#t03) | Définir l’enveloppe et la clé métier avant le déploiement. Conserver E00 pour le contrat commun, adapter E01 pour les formats spécialisés, garder E02 à la réception. | Lecteur compatible et tests sur d’anciens messages avant les producteurs. Nouvelles versions pour un changement de sens. |
| A | Leaderboard → toutes les squads | [T02](#t02) · [L08](#l08) | Renseigner une date de début fiable par flux et version. Distinguer heure métier, réception et écriture. Suivre les révisions et la séquence serveur. | Traiter le brut invalide à part. Un historique absent reste inconnu. |
| A | Player et Dungeon → Leaderboard | [P01](#p01) · [D01](#d01) · [D02](#d02) | Conserver le détail de chaque entrée et participation même sans nouveau champ. Joindre session, run, joueur et héros. Garder la composition de départ intacte. | Les événements en retard sont rattachés au bon run. Sous la règle actuelle une sortie peut mener à une défaite. |
| A | Reward → Progression → Leaderboard | [R01](#r01) · [X03](#x03) · [X01](#x01) · [X02](#x02) | Persister le contexte avant filtrage et les décisions après filtrage. Accorder l’XP depuis le registre uniquement. Garder séparés montant, cumul et version de formule. | Aucun double crédit par combat et héros. Le malus de groupe est déjà appliqué. |
| A | Plateforme et Leaderboard | [T03](#t03) · [T04](#t04) | Mesurer par producteur messages valides, rejetés, retardés, doublons et écarts de journaux. Tester le rejeu hors publication avant de changer de génération. | Retour à la génération précédente possible. Les nouvelles attributions restent dans un registre indépendant. |
| B | Player → Dungeon → Leaderboard | [P01](#p01) · [P02](#p02) · [P09](#p09) · [D01](#d01) · [D02](#d02) · [D14](#d14) | Reprendre P01 avec ordre et provenance. Enrichir D01 du contexte P09, difficulté, version du générateur et des règles. Ajouter révision, dernier combat et lien au bilan dans D02. | Les classes et niveaux restent ceux du lancement. D14 contient les états finaux, les absents et les sortants. |
| B | Player → Progression | [P14](#p14) · [P02](#p02) · [P07](#p07) | Une sortie confirmée enrichit P02. Conserver phase et run. L’API P07 sert à l’éligibilité au moment du combat. Elle ne remplace pas l’historique des sorties. | Définir explicitement l’inclusion du sortant dans games_completed avant de changer les séries ou le taux de victoire. |
| B | Combat → Dungeon → Reward et Combat | [C06](#c06) · [D04](#d04) · [R18](#r18) | Dungeon persiste l’acceptation et diffuse D04 aux destinataires indépendants. Reward confirme le traitement définitif des seules victoires à Combat. | Accepter une confirmation sans bénéficiaire seulement si le statut définitif le justifie. Ne jamais fabriquer une preuve depuis un crédit XP. |
| B | Combat → Leaderboard | [C03](#c03) · [C05](#c05) · [D04](#d04) · [P07](#p07) · [L01](#l01) | C05 reprend le résultat et les preuves. Leaderboard joint les états individuels. Calculer eligible et reason à la projection. C03 seul reste sans effet sur le score. | En cas de preuve absente, garder la composante indisponible. Comparer les totaux sur une publication isolée avant activation. |
| B | Leaderboard → clients | [L01](#l01) · [L02](#l02) · [L03](#l03) · [U01](#u01) · [U02](#u02) · [U03](#u03) | Renvoyer la même génération, le tri, la période, le statut de couverture, la population et les dates. Maintenir les données privées hors du classement public. | Aucun classement saisonnier simulé à partir du cumul. Une saison incomplète le signale. |
| B | Leaderboard → succès | [L05](#l05) · [L07](#l07) · [L06](#l06) · [L08](#l08) | Contrôler le seuil, les versions et la preuve de la statistique cible. Par défaut, attribution prospective après couverture complète. Évaluer les faits tardifs selon la règle applicable à leur date. | Une seule attribution durable par héros et succès. Décider de la reprise historique règle par règle. |
| C | Dungeon et Combat → Reward | [R16](#r16) · [R17](#r17) · [R07](#r07) · [C04](#c04) · [D11](#d11) | Générer une référence d’usage stable côté serveur et la propager. Le débit prouve la quantité, l’action prouve l’application, les effets donnent les valeurs réelles. | Une erreur entre débit et application doit être réconciliée avant un succès dépendant de cet usage. |
| C | Dungeon → Leaderboard | [D01](#d01) · [D06](#d06) · [D14](#d14) | Compléter D01 avec les volumes connus. Si la carte est générée progressivement, émettre le détail D06 par étage et clore le dénominateur dans le bilan. Finaliser les séquences et combats attendus dans D14. | Un étage non généré ou inconnu ne vaut pas zéro salle. Une absence de combat doit être explicite. |
| C | Combat, Dungeon et Reward → Leaderboard | [D14](#d14) · [C10](#c10) · [R13](#r13) · [L08](#l08) | Comparer les identités attendues et les séquences distinctes par héros et par périmètre, pas seulement les totaux. Chaque règle déclare les flux requis. | Un flux hors périmètre ne bloque rien. Un manque sur une source requise bloque le succès jusqu’à correction. |
| D | Reward → Leaderboard | [R11](#r11) · [R10](#r10) · [R09](#r09) | Le registre fait foi pour les montants. Les catalogues versionnés définissent les populations accessibles. Prévoir une base de départ pour les soldes. | Le pic historique est borné à la période couverte. Exclure les transferts internes des gains de jeu. |
| F | Toutes les squads → Leaderboard | [P12](#p12) · [P09](#p09) · [X01](#x01) · [D01](#d01) · [D02](#d02) · [C05](#c05) | Renseigner actor.clan_id_at_occurrence quand la mécanique existe. Pour un groupe commun au lancement utiliser P09. À chaque crédit et victoire prendre le clan du fait. | Ne pas réattribuer rétroactivement des points au clan actuel. Dédupliquer les instances de boss entre membres. |
| F | Dungeon, Combat et Reward | [D06](#d06) · [D12](#d12) · [C08](#c08) · [R11](#r11) · [R12](#r12) · [R14](#r14) | Activer les pièges, malus et règlements uniquement après validation de leur sémantique. Renseigner les pièges accessibles de D06 et le lien de marché de R11. | Réaliser les tests métier F.02 à F.05 avant d’ouvrir les mesures correspondantes. |

## Convention de collecte

- **Champs communs** — Réutiliser E00 sur les messages compatibles. Conserver identifiant du message, transaction, date métier, type, producteur, versions et liens de causalité. Porter le joueur, le héros et, quand il existe, le clan du fait. Les identifiants de session, run, combat et action ne sont ajoutés que lorsque le fait s’y rattache.
- **Évolution** — Respecter les identifiants GUID, les options et les numéros existants. Un champ avec un code texte, une liste vide légitime ou un zéro significatif exige un test de validation. Les colonnes logiques proposées ne sont pas un schéma Protobuf prêt à déployer.
- **Protection** — Garder les clés d’idempotence privées aux services et utiliser une référence métier pour les rapprochements. Exclure les secrets, noms, coordonnées de compte et soldes privés des vues publiques. Vérifier la réconciliation lors d’une suppression.
- **Reprise** — Dédupliquer d’abord la livraison par message, puis chaque ligne par sa clé métier et sa révision. Mettre à jour faits et position de lecture dans une seule transaction. Une correction tardive invalide les agrégats, séries et périodes affectés, sans effacer les succès acquis.

## Exemple de calcul sans relecture générale du datalake

Pour vérifier une victoire sans dégâts, partir de la victoire personnelle D02 et de la présence D01. D14 donne les combats attendus pour ce héros. Pour chacun, vérifier les comptes C10 et la continuité des effets C08. Contrôler aussi les effets d’exploration D11. Utiliser les pertes réelles de PV, même si un soin les a immédiatement compensées. Si une source est incomplète, conserver la règle en attente. Après réception tardive, réévaluer le run et les agrégats affectés, puis inscrire L06 une seule fois.

Ce fonctionnement nécessite les tables détaillées proposées. Il réduit les relectures du brut aux reprises, aux corrections de décodage et aux nouveaux besoins portant sur des données non projetées. Il ne rend pas disponibles les faits qui n’ont jamais été enregistrés.

## Vérification de la couverture

| Lot cible | Nº des statistiques du catalogue |
| --- | --- |
| A | 2–11, 27–54, 56–74, 76–79, 90–105, 107, 110–117, 120–121, 301–314 |
| B | 1, 12–26, 75, 80–89, 106, 108–109, 118, 123–140, 143, 147–159, 323–330 |
| C | 141–142, 144–146, 160–165, 167–225, 227–248, 252–267, 269–274, 276–287 |
| D | 55, 119, 122, 166, 249, 268, 275, 288–293 |
| F | 226, 250–251, 294–300, 315–322 |

Les onglets **Statistiques** et **Succès** donnent le détail des clés et de leurs dépendances. Les critères de recette sont proposés pour les futures livraisons. Aucun changement de service, contrat, déploiement ou ticket Azure ne fait partie de ce plan.

Références distantes vérifiées le 23 décembre 2026. Neuf dépôts sur dev et platform-gitops sur main, faute de branche dev. combat-backend 4680b90, dotnet-backend-template d64ddf7, dungeon-backend d31cb53, frontend-game ef6c422, frontend-public 695cc06, frontend-template 381f52e, leaderboard-backend 01b1828, platform-gitops d22c992, player-backend 2fce6b0, reward-backend 017d6ef. Azure Boards relu. Trafic et déploiement non vérifiés.
