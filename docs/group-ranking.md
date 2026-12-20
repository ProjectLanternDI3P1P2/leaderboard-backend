# Classement et groupes (ADR-GLOB-015)

Le classement reste **par héros** et le groupe ne donne **aucun bonus** : le score se calcule comme
avant. Un groupe se voit, il ne se récompense pas.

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

**Pas couvert : les boss tués.** `bosses_killed` et `secondary_bosses_killed` viennent de
`CombatCompleted`, que **aucun service ne publie encore** ; le contrat n'indique pas non plus quel
héros est tombé dans le combat. Le jour où un producteur existera, il faudra ajouter ce fait au
contrat (additif) et ne créditer que les héros debout.

## Rejeu

`HeroCounterDefinition.CurrentVersion` passe à **7**. Le planificateur voit qu'une génération active
a été construite avec une version plus ancienne et lance un **recalcul complet** depuis MongoDB
(ADR-0038) ; l'ancienne génération reste servie pendant le calcul. Le premier recalcul peut être
long : le prévoir hors pic. Les compteurs `runs_in_party` et `runs_solo` valent 0 tant qu'il n'est pas
terminé.

## Hors périmètre ici

`ParticipantLeft` n'est pas utilisé pour retirer un `games_completed` : le roster est verrouillé au
démarrage, personne ne quitte un run en cours (ADR-GLOB-011), donc un départ de lobby n'a pas fait
démarrer de run à ce héros.
