# Recette US 358 · Consolidation incrémentale après cinq millions de reçus

Le 16 décembre 2026, sur la version avec recherche indexée, les trois profils de la partie de groupe se sont actualisés en **27,880 s au maximum**. Le profil solo a affiché le résultat en **28,085 s**, avec un retard volontaire de 20 s à la collecte. Le seuil demandé est de 300 s. Toutes les heures sont en UTC.

## Conditions du test

- Player `6bccace`, Dungeon `f4900a0`, [frontend-public #40](https://github.com/ProjectLanternDI3P1P2/frontend-public/pull/40) et Leaderboard avec la migration `IncrementalWarehouse`. Services locaux, RabbitMQ avec la topologie du projet, MongoDB en replica set, PostgreSQL et Chromium.
- Les héros sont créés dans Player. Le groupe démarre via gRPC dans Dungeon. Le scénario solo passe aussi par le lobby SignalR de Player.
- Le pilote prépare les combats de boss avec les méthodes du domaine puis fournit les résultats de Combat à Dungeon via `ReportCombatResult`. Dungeon publie le départ et le résultat. Des messages XP témoins permettent de vérifier un classement non vide.
- Une session de test reproduit les en-têtes de la passerelle. Les appels à Player et Leaderboard, la vérification de propriété et le rendu Nuxt sont réels. Cette recette locale ne couvre ni Keycloak ni un déploiement.
- Le délai part de `occurred_at` dans le message terminal et se termine au premier rendu complet des valeurs attendues dans la page déjà ouverte. Le journal de fin d'insertion de la demande SQL donne une borne supérieure pour la confirmation MongoDB, qui la précède. Le journal de fin du worker confirme le retour de la transaction de publication.

## Initialisation et contrôles de volume

1. Sur une base vide, générer les événements Protobuf avec les mêmes trois types d'actions, la graine 5 et la répartition sur 100 000 joueurs que [le test de charge](../Leaderboard.Test/Integration/Warehouse/WarehouseRebuildPerformanceTests.cs). Écrire les cinq millions de reçus en lots dans MongoDB. Un reçu sur cent reprend un identifiant antérieur.
2. Demander le premier calcul intégral via `POST /api/leaderboard/v1/warehouse/rebuilds`. La demande `ee56812c-1ec0-405d-bebd-961f344fcdac` a lu 5 000 000 de reçus et appliqué 4 950 000 messages distincts. Le rapport donne **478,540 s** entre la demande et la fin. Cette initialisation reste nécessaire sur un entrepôt vide ou antérieur à la version 4. Le délai par partie est mesuré une fois cette génération disponible.
3. Démarrer les parties, publier un gain d'XP témoin et réémettre le gain d'or historique `913c95c2-0358-4100-8991-990640236102`. Vérifier que le premier incrément traite quatre contributions inédites et ignore le gain d'or déjà compté. Lors du second passage, trois autres reçus se trouvent dans la minute de recouvrement, soit quatre doublons sur huit reçus.
4. Garder les profils ouverts et terminer les parties dans une autre génération. Vérifier `base_generation_id`, les compteurs d'exécution et le maintien de la même valeur de `warehouse_state.history_generation_id` après chaque publication.

Les deux passages sur la même base ont laissé 5 000 018 reçus bruts et 4 950 014 identifiants distincts. Les 100 000 joueurs historiques conservent leurs 1 648 260 usages de compétences, 1 650 087 consommables et 1 651 653 gains d'or. La page affiche les cumuls. Les compteurs de chaque calcul décrivent seulement sa fenêtre de travail.

## Trois héros, dont un éliminé

Partie `3edbbcdd-9503-45f7-ad80-0774dc8475e8`. Message terminal `24f9892b-a2e6-4917-9817-ab1c5506867d`. Incrément `d693633e-ee78-4f88-b29a-c1d0cca34bc3`.

Pour isoler le déclenchement par la fin de partie, régler le contrôle périodique sur une heure et le réveil de secours sur 15 minutes. Tenir un verrou PostgreSQL `SHARE` pendant 10 secondes sur `warehouse_run_participants` juste avant le dernier combat pour pouvoir lire les deux API pendant le calcul.

| Étape | Heure UTC |
| --- | --- |
| Fin de partie | 15:03:59.649 |
| Réception | 15:04:00.719 |
| Écriture MongoDB confirmée et demande SQL enregistrée | 15:04:01.326 |
| Début du calcul | 15:04:01.468 |
| Lecture des trois profils et du classement pendant le calcul | 15:04:01.580 |
| Publication confirmée | 15:04:07.817 |
| Dernier profil actualisé sans rechargement | 15:04:27.529 |

L'incrément a lu **6 reçus et appliqué 1 message**. Les cinq autres identifiants étaient déjà connus. La recherche d'une notification dans le registre a pris 2 ms avec la clé composée de l'historique et du message.

Pendant le statut `Running`, les profils et le classement ont répondu HTTP 200 avec la date de consolidation précédente, 15:03:33.665. Les profils ont conservé leurs valeurs avec `isConsolidating=true`. Le classement complet est resté identique. Après publication, la date est passée à 15:04:07.750. Le héros témoin est passé de zéro partie à une partie avec 100 % de victoires, à XP constants.

Pour le calcul indépendant, décoder les enveloppes Protobuf valides de MongoDB, garder le premier exemplaire de chaque `message_id`, puis rapprocher les listes de héros par donjon et session. Compter une partie par message terminal pour chaque héros des deux listes réunies. Compter une victoire uniquement pour les héros du résultat gagné. Comparer les quatre valeurs par identifiant de héros avec l'API personnelle puis le DOM. Les trois sources concordent.

| Héros (début de l'UUID) | Lobbies | Donjons commencés | Parties terminées | Victoires | Délai du profil |
| --- | ---: | ---: | ---: | ---: | ---: |
| `249075b4` | 0 | 1 | 1 | 1 | 27,880 s |
| `44cbb482` | 0 | 1 | 1 | 1 | 27,832 s |
| `39fbf3ac` (éliminé) | 0 | 1 | 1 | 0 | 27,880 s |

La republication à l'identique du message terminal a donné deux reçus MongoDB de même empreinte SHA-256. Les trois profils sont restés identiques, la file SQL a été vidée et le nombre de calculs est resté à 7.

## Écriture tardive

Message terminal `66ecd1f0-2caa-4c2c-af20-9c17c1071591`. Régler la fenêtre de collecte sur 20 s et le contrôle périodique sur 12 s. Un message XP en attente provoque une première publication entre la réception de la fin de partie et son archivage.

| Étape | Heure UTC |
| --- | --- |
| Fin de partie solo | 15:04:42.320 |
| Réception | 15:04:42.779 |
| Borne du premier calcul | 15:04:51.918 |
| Première publication, résultat encore absent | 15:04:53.581 |
| Écriture confirmée et demande enregistrée | 15:05:02.819 |
| Début du rattrapage automatique | 15:05:02.838 |
| Publication confirmée | 15:05:04.274 |
| Profil actualisé | 15:05:10.405 |

L'incrément de rattrapage a lu quatre reçus, reconnu trois doublons et appliqué la fin manquante. Le profil affiche un lobby, un départ, une partie terminée et une victoire. Lors du premier passage avec un retard de 25 secondes, le navigateur avait attendu le rafraîchissement suivant et affiché le résultat en 58,086 s.

## Régressions automatisées

[IncrementalWarehouseTests](../Leaderboard.Test/Integration/Warehouse/IncrementalWarehouseTests.cs) vérifie l'équivalence avec le rejeu intégral, les deux ordres d'arrivée du départ et du résultat, la réception hors fenêtre, les interruptions et le refus d'une reprise obsolète. [MatchEndTriggerTests](../Leaderboard.Test/Integration/Warehouse/MatchEndTriggerTests.cs) et [HeroMatchTests](../Leaderboard.Test/Integration/HeroRanking/HeroMatchTests.cs) couvrent aussi les pannes de stockage, la concurrence, les héros d'un même joueur et la déduplication.
