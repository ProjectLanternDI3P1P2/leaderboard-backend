# Recette US 358 · Fin de partie et profil du héros

Le 16 décembre 2026, les trois profils ouverts dans Chromium ont affiché le résultat en **27,946 s au maximum**. Le seuil demandé est de 300 s. Les heures de ce document sont en UTC.

## Périmètre

- Player `6bccace`, Dungeon `f4900a0`, [frontend-public #40](https://github.com/ProjectLanternDI3P1P2/frontend-public/pull/40) et Leaderboard avec la migration `ConsolidateHeroMatches`. Services locaux, RabbitMQ avec la topologie du projet, MongoDB en replica set et PostgreSQL.
- Héros créés dans Player. Le premier scénario passe par la création gRPC de la partie dans Dungeon. Le deuxième passe aussi par le lobby SignalR de Player.
- Le pilote prépare les combats de boss avec les méthodes du domaine Dungeon puis appelle `ReportCombatResult` à chaque étage en lieu et place de Combat. Dungeon produit et publie le départ et le résultat. Des événements XP de contrôle permettent d'observer un classement non vide, indépendamment des compteurs mesurés.
- Le navigateur utilise une session de test et reproduit les en-têtes de la passerelle. Les appels HTTP à Player et Leaderboard, la vérification de propriété et le rendu Nuxt sont réels. Cette recette locale ne couvre ni Keycloak ni un déploiement.
- Contrôle périodique réglé sur une heure et lots du recalcul limités à un reçu. Le délai mesuré part de `occurred_at` dans le message terminal et se termine au premier rendu complet des valeurs attendues dans la page déjà ouverte. Le journal de fin d'insertion de la demande SQL donne une borne supérieure pour la confirmation MongoDB, qui la précède. Le journal de fin du worker confirme le retour de la transaction de publication.

## Trois héros, dont un éliminé

Partie `ed8de81f-9176-4b5e-b76e-ba2e8cc780c1`. Message terminal `be173fc3-8a76-43c2-99a7-773edf56c42f`. Recalcul `027a0539-97da-407a-916b-0d8f3fa4f128`.

| Étape | Heure UTC |
| --- | --- |
| Fin de partie | 14:16:08.586 |
| Réception par le collecteur | 14:16:09.903 |
| Écriture MongoDB confirmée et demande SQL enregistrée | 14:16:10.414 |
| Début du calcul | 14:16:10.438 |
| Lecture des trois profils et du classement pendant le calcul | 14:16:10.531 |
| Publication confirmée | 14:16:13.744 |
| Dernier profil actualisé sans rechargement | 14:16:36.532 |

Pour reproduire la lecture concurrente, publier une génération de référence après le départ, puis tenir brièvement un verrou PostgreSQL `SHARE` sur `warehouse_run_participants` pendant la fin. Pendant le statut `Running`, les trois lectures propriétaires et le classement public ont répondu HTTP 200 avec la même date de consolidation, 14:16:04.827. Les profils ont conservé leurs valeurs avec `isConsolidating=true`. Le classement complet est resté identique. Après publication, la date est passée à 14:16:13.737. Le premier héros classé est passé de zéro partie à une partie avec 100 % de victoires, à XP constants.

Pour le calcul indépendant, décoder les enveloppes Protobuf valides de MongoDB dans l'ordre des réceptions, garder le premier exemplaire de chaque `message_id`, puis rapprocher les listes de héros par donjon et session. Compter une partie par message terminal pour chaque héros des deux listes réunies. Compter une victoire uniquement pour les héros du résultat gagné. Comparer les quatre valeurs par identifiant de héros avec l'API personnelle puis le DOM. Les trois sources concordent.

| Héros (début de l'UUID) | Lobbies | Donjons commencés | Parties terminées | Victoires | Délai du profil |
| --- | ---: | ---: | ---: | ---: | ---: |
| `95b1f770` | 0 | 1 | 1 | 1 | 27,946 s |
| `c57d755c` | 0 | 1 | 1 | 1 | 27,916 s |
| `8a70693a` (éliminé) | 0 | 1 | 1 | 0 | 27,884 s |

La republication à l'identique du message terminal a donné deux reçus MongoDB de même empreinte SHA-256. Les trois profils sont restés identiques, la file SQL a été vidée et le nombre de recalculs est resté à 13.

## Écriture tardive

Message terminal `63a0516f-6995-48ac-8635-157988b4246f`. Pour provoquer le décalage, porter la fenêtre de collecte à 20 s et demander un recalcul entre la réception et l'écriture du lot.

| Étape | Heure UTC |
| --- | --- |
| Fin de partie solo | 14:15:20.381 |
| Réception | 14:15:21.833 |
| Borne du premier calcul | 14:15:23.441 |
| Première publication, résultat encore absent | 14:15:25.235 |
| Écriture confirmée et demande enregistrée | 14:15:41.881 |
| Début du rattrapage automatique | 14:15:41.906 |
| Publication confirmée | 14:15:41.992 |
| Profil actualisé | 14:15:47.637 |

Le profil affiche un lobby, un départ, une partie terminée et une victoire en 27,256 s. L'identifiant absent de la génération active déclenche le rattrapage malgré la date de réception antérieure à la borne.

## Régressions automatisées

[MatchEndTriggerTests](../Leaderboard.Test/Integration/Warehouse/MatchEndTriggerTests.cs) vérifie le réveil sans minuterie, la redélivrance, les pannes de stockage et la concurrence. [HeroMatchTests](../Leaderboard.Test/Integration/HeroRanking/HeroMatchTests.cs) compare le calcul par héros à des faits dédupliqués, avec deux héros du même joueur, plusieurs messages dans une transaction, une défaite, un abandon, une arrivée dans le désordre et une reprise après interruption.
