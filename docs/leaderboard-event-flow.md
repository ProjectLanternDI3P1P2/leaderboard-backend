# Du jeu aux statistiques et au classement

Circuit actuel vérifié dans les sources le 30 décembre 2026. La [passation](passation/README.md)
donne les versions examinées et les points restant à valider en environnement.
Les [anciens relevés](archives/2026-12-30-racine/README.md) décrivent des étapes antérieures.

## Trois traitements distincts

| Traitement | Entrée et autorité | Résultat |
| --- | --- | --- |
| Collecte brute | Enveloppes Protobuf des cinq échanges `*.events` | Corps AMQP conservé dans MongoDB avant ACK, avec métadonnées et statut de lecture. |
| Crédit d'XP | Montant net décidé et persisté par Reward, départs vérifiés auprès de Player | Registre SQL individuel, puis événements XP/niveau publiés par outbox. |
| Consolidation | Faits reçus, preuves de combat, profils actifs et règles versionnées | Génération PostgreSQL publiée atomiquement, scores, périodes, statistiques et succès. |

Le collecteur ne décide aucun gain. Rejouer les faits pour reconstruire une projection
ne doit pas relancer un tirage Reward ni recréditer le registre XP.

## Combat et récompenses

```mermaid
flowchart TD
    D[Dungeon accepte le résultat] -->|D04 : dungeon.progression| R[Reward : règlement et montant XP]
    D -->|D04 : file dédiée| C[Combat : vérification des confirmations]
    D -->|D04 : file dédiée| A[Leaderboard : acceptation et présence]
    R -->|R18 : rewards.progression| C
    R -->|CombatXp : rewards.progression| X[Leaderboard : registre XP]
    X -->|XpAwarded / LevelUp : progression.events| B[Collecteur brut MongoDB]
    C -->|C05 : combat.events| B
    B --> F[Faits SQL et contrôles de preuve]
    A --> F
    F --> G[Génération publiée : scores, statistiques, succès]
```

Chaque consommateur de D04 possède sa propre file. Combat reçoit les confirmations
Dungeon et, pour une victoire, Reward avant de publier C05. Une défaite ne produit
pas de gain XP. Une simulation explicite ne distribue pas de récompense compétitive.
C05 prouve notamment les monstres vaincus ; le montant XP vient du message Reward.

Avec la formule 2, Reward exclut les héros KO et réduit de 15 % le montant d'un run
démarré en groupe. Le message porte le montant déjà réduit. Leaderboard exclut aussi
un départ strictement antérieur à la fin effective du combat. La première décision
acceptée et le tirage sont conservés au rejeu. Les anciens messages de formule 1
ne permettent pas de déduire le même statut KO.

Le registre est unique par `(combat_id, hero_id)`. Les crédits précédents restent
acquis après un KO, un départ ou une défaite ultérieurs. Le dernier boss fournit son
crédit de combat ; la clôture du donjon n'ajoute pas de bonus d'XP.

Références : [progression](collection/progression.md),
[preuves de classement](statistics-ranking.md), [fiabilisation](statistics-reliability.md).

## Faits, publication et lectures

Player publie les transitions de lobby et les profils nécessaires à l'identité ;
Dungeon fournit le départ, les résultats et les bilans de partie ; Combat et Reward
fournissent les preuves détaillées et les contextes métier. Les variantes Protobuf
typées 40 et 41 sont émises actuellement ; les anciennes variantes 38 et 39 restent lisibles.

La projection v9 conserve les faits SQL et applique les incréments. Une ancienne
projection antérieure à la v8, ou un nouveau décodage du brut, peut nécessiter un
rejeu MongoDB. Les lecteurs conservent la génération précédente jusqu'à la transaction
de publication. Le worker traite les signaux de fin de partie et effectue aussi un
contrôle périodique des faits, profils et règles.

| Lecture | Source |
| --- | --- |
| Barre XP du jeu, `/heroes/progress` | Registre XP, sans attendre la génération de classement. |
| Classement public ou personnel | Génération publiée et métadonnées de période/couverture. |
| Explorateur du site | 312 clés, valeurs d'une famille par requête et borne `asOf`. |
| Succès du site | 44 objectifs personnels pour une classe connue, 40 objectifs de compte partagés ; première attribution persistée. |

Le site héberge les écrans de classement, statistiques et succès. Le jeu y renvoie
et conserve l'XP live. La passerelle authentifie les routes privées ; Leaderboard
résout le compte et vérifie l'appartenance du héros via Player.

Les semaines commencent le lundi à 00 h UTC et les saisons sont des trimestres UTC.
Une arrivée tardive peut produire une révision. Une preuve absente reste inconnue :
ni zéro d'XP observé, ni file vide, ni catalogue de 312 clés ne certifient la couverture.

## Vérifier la chaîne

1. Vérifier les migrations, les versions compatibles, les files et les options de
   consommation dans le [guide OPS](ops/README.md).
2. Jouer un scénario connu et rapprocher D04, les décisions et crédits XP, les preuves
   C05 et les résultats affichés après une publication.
3. Vérifier le rejeu, un fait manquant et une livraison tardive sans second gain ni
   seconde attribution. Pour un succès d'absence, exiger tous les bilans requis.
4. Mesurer le retard jusqu'à l'affichage. Le banc k6 mesure la collecte, pas la chaîne
   complète ; la CI E2E actuelle du jeu ne démarre pas Leaderboard.

Les familles, statuts et routes sont détaillés dans le
[guide de consultation](statistics-explorer.md). Les captures et scripts de recette
historiques restent des preuves de leurs révisions, pas une homologation du code courant.
