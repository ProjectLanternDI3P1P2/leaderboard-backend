# Classement et groupes (ADR-GLOB-015)

Le classement reste **par héros**. Le score utilise le montant XP net attribué par
Reward : avec la formule 2, un run démarré à plusieurs héros subit une réduction
de 15 % sur l'XP de combat. Les composantes de victoire et de boss gardent leurs
poids publiés. Voir le [circuit de progression](collection/progression.md).

## Ce que le groupe ajoute

| Où | Quoi |
|---|---|
| Compteurs du héros | `runs_in_party` (runs démarrés à **2 héros ou plus**) et `runs_solo` (démarrés à un seul). Affichés sur le profil, **hors score**. Ils comptent la taille au départ, pas ceux qui finissent. |
| Historique d'un joueur (`GET …/players/{id}/profile`, `…/public/players/{ref}`) | Chaque run porte `partySize` et `teammates[]` : les autres héros du run dont le joueur a un **handle public** (`heroId`, `heroName`, `publicHandle`). Un équipier sans handle public n'est pas nommé : `partySize` reste exact. |
| Filtre | Paramètre `party=solo` ou `party=group` sur l'historique ; autre valeur : `400`. Le classement lui-même n'a pas de filtre de groupe : les compteurs sont des totaux par héros, un score ne se coupe pas entre solo et groupe. |

La taille d'un run vient de `dungeon.dungeon-run-started` (nombre de participants). Elle ne dépend
d'aucun autre événement.

## Score gelé à la mort

Un héros tombé dans un run ne gagne plus rien de ce que son groupe fait ensuite. Rien de plus à
calculer ici, parce que les faits arrivent déjà filtrés :

- **XP** : Reward n'envoie dans `rewards.combat-xp.v1` que les héros **debout** à la fin du combat. Un
  héros tombé n'a plus de ligne dans `hero_xp_awards` pour la suite du run.
- **Donjon gagné** : `dungeon.dungeon-run-ended.v1` d'une victoire ne liste que les héros debout ;
  `dungeons_completed` ne compte donc pas un héros tombé, même si son groupe gagne. Il garde
  `games_completed`, comme tout héros présent au départ.
- Ce qu'il a gagné **avant** de tomber lui reste acquis.

**Boss et preuves.** Combat publie C05 `CombatCompleted` après acceptation Dungeon
et confirmation Reward pour une victoire. Leaderboard rapproche D04 et C05 avec
les identités, le résultat et l'éligibilité du héros. Un KO, un départ antérieur
ou une preuve incomplète excluent ces points. D14 permet aussi de vérifier les
combats attendus. Une victoire de donjon seule ne prouve pas un boss tué.
Voir le [classement](statistics-ranking.md) et la [fiabilisation](statistics-reliability.md).

## Rejeu et départs

La projection v7 a introduit la taille du groupe. La [projection v8](statistics-foundation.md)
ajoute la date, le propriétaire et les contrôles de rapprochement ; la version courante est la v9.

Un membre peut quitter un run en cours. Player utilise aussi `ParticipantLeft` pour une sortie
de lobby. Le contrat courant contient la phase, le run et la date effective ; les
anciens messages peuvent en être dépourvus. La politique de résultats conserve les participants
initiaux dans `games_completed` à la clôture. Un héros absent des vainqueurs ne reçoit aucune
victoire individuelle. Une absence ne prouve jamais un KO. Toute modification du dénominateur
proposé dans l’ADR-GLOB-015 doit être versionnée.
