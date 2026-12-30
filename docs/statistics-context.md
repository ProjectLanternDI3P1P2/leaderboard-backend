# Lot D · Sessions, collections et économie

Le lot D a ajouté les 13 mesures SQL décrites ici. Les pondérations publiques
restent inchangées ; les [succès actifs](statistics-explorer.md) comprennent
désormais les règles hybrides de héros et de compte. Les mesures de portefeuille
sont privées et les statistiques sont accessibles dans l'explorateur du site.
Un historique incomplet ne permet pas de déduire les mouvements antérieurs à sa date de début.

## Contrats de collecte

Depuis le lot E les six routes portent un message typé dans `GameEventEnvelope.typed_context` au champ Protobuf 41. Le champ 39 reste lisible pour les archives. L'enveloppe reste en version 1. Chaque message identifie la transaction, la corrélation, la date UTC et le producteur. Les identifiants sont des UUID au format canonique. Les fixtures et les clés AMQP figurent dans le [manifeste](fixtures/us-collecte-01/manifest.json).

| Événement | Clé AMQP | Données utilisées |
| --- | --- | --- |
| P08 | `player.lobby-closed.v1` | Session, séquence, heure de clôture, issue, composition finale et identifiant de partie au lancement |
| P11 | `player.matchmaking-entry-resolved.v1` | Ticket, joueur, héros, percentile de rapprochement, disponibilité du rang, entrée, résolution, issue et, en cas de succès, groupe et session |
| P15 | `player.lobby-hero-changed.v1` | Session, joueur, héros précédent, héros sélectionné, séquence et heure du changement |
| C11 | `combat.bestiary-published.v1` | Version datée, types de monstres, rangs et conditions d'accès |
| R09 | `rewards.item-catalog-published.v1` | Version datée, objets, classes, rareté et ordre, catégorie, effets et accessibilité |
| R11 | `rewards.wallet-entry-posted.v1` | Portefeuille, propriétaire, séquence, transaction, type, source comptable, origine métier et liens au parcours si connus, devise, échelle, variation et soldes brut et réservé après écriture |

Les octets bruts restent dans MongoDB. PostgreSQL conserve les objets dans `warehouse_context_records`, séparés des actions du classement. La vue `warehouse_context_events` sélectionne la génération publiée. Les réceptions en double suivent le dédoublonnage par message. Les nouvelles métriques peuvent exploiter les champs conservés sans relire le lac de données.

Dungeon réutilise `dungeon.evidence-batch.v1` au champ 40. D10 donne l'ordre d'arrivée de chaque héros vivant à la porte pour une transition D03. D13 décrit les intervalles individuels et la version de la règle de temps actif. D14 certifie les deux flux séparément. Un ancien bilan sans ces flux laisse les mesures inconnues.

## Index des 13 mesures

| Nº | Mesure | Vue SQL | Règle |
| --- | --- | --- | --- |
| 55 | `active_run_time` | `warehouse_activity_runs` | Durée active par partie et héros, hors attente, pause et état de fantôme |
| 119 | `lobby_start_rate` | `warehouse_lobby_start_rates` | Lancements avec le héros sélectionné divisés par les sessions closes qu'il a rejointes |
| 122 | `matchmaking_wait` | `warehouse_matchmaking_statistics` | Attente moyenne des tickets aboutis. Expirations et annulations sont comptées séparément |
| 166 | `bestiary_completion` | `warehouse_bestiary_collection` | Types accessibles vaincus au moins une fois sur les types accessibles de la version |
| 249 | `gate_first` | `warehouse_gate_statistics` | Premières arrivées en groupe par héros, une par transition confirmée |
| 268 | `item_collection_rate` | `warehouse_item_collection` | Définitions obtenues sur les définitions accessibles à la classe pour la version |
| 275 | `best_gear_rarity` | `warehouse_gear_rarity` | Rareté la plus haute effectivement portée, selon la version associée à R08 ou R06 |
| 288 | `gold_earned` | `warehouse_wallet_statistics` | Total des crédits de jeu validés hors annulations |
| 289 | `gold_by_source` | `warehouse_wallet_sources` | Crédits comptables `gameplay` ventilés par origine métier `origin_kind` et propriétaire ; origine historique inconnue dans `unclassified` |
| 290 | `gold_balance` | `warehouse_wallet_statistics` | Dernier solde brut moins les réservations actives |
| 291 | `gold_spent` | `warehouse_wallet_statistics` | Débits définitifs pour achat ou consommation hors annulations |
| 292 | `largest_gold_gain` | `warehouse_wallet_statistics` | Plus gros crédit de jeu non annulé |
| 293 | `peak_gold_balance` | `warehouse_wallet_statistics` | Maximum du solde brut observé depuis l'ouverture du journal |

- Une sélection P15 conserve l'adhésion initiale P01. Une session compte une seule fois par héros. L'issue `expired` est prévue pour les lobbies si Player déclenche leur expiration. La visibilité des héros reste gérée par l'API Player.
- Les règles D13 exigent une version homogène par héros et partie. La version 2 utilise le démarrage effectif du combat. La version 1 reste identifiée pour les anciens relevés. La validation exige des intervalles contigus de D01 au départ individuel indiqué par D02 ou à la fin de partie. Les bornes tolèrent une microseconde d'arrondi. Une déconnexion seule ne prouve aucune pause. Le jeu ne fournit pas encore de commande explicite de pause.
- Les collections conservent les découvertes acquises avant la fin de chaque version. La version suivante ferme la précédente. Les définitions jamais obtenues contribuent au dénominateur. Un catalogue vide ou une classe inconnue pour R09 ne produit aucun ratio.
- R10 se déduit des crédits R11 validés. Une livraison historique de `rewards.gold-earned` ne double pas les gains. Le solde initial ne constitue pas un gain. Un trou de séquence ou une incohérence de solde suspend le portefeuille concerné jusqu'à réconciliation. Une annulation vérifiée par Reward peut concerner un mouvement antérieur à l'ouverture.

## Consultation privée

`GET /api/leaderboard/v1/players/me/wallet-statistics` renvoie les agrégats des portefeuilles du compte connecté. Le point d'entrée doit rester derrière le middleware JWT qui remplace `X-User-Id` par le sujet authentifié. Player résout ce sujet en identifiant interne. Aucun paramètre ne permet de choisir le propriétaire. Le cache HTTP est désactivé.

Les montants sont des chaînes en unités mineures. Pour `gold` à l'échelle 2, la valeur `"1234"` représente 12,34. La réponse précise le début de couverture et la dernière séquence. Le détail des transactions et la ventilation par source restent internes. Une liste vide signifie qu'aucun portefeuille de compte vérifié n'est disponible.

## Mise en service

1. Vérifier les liaisons RabbitMQ et la protection JWT du chemin privé sur les deux domaines. Appliquer la migration EF `ContextAndEconomy` après `AdvancedEvidence`. Déployer les collecteurs et workers Leaderboard avant les producteurs.
2. Appliquer `RecordEncounterActivity` sur Dungeon, `PublishBestiary` sur Combat et `RewardContext` sur Reward. Mettre à jour Player. Conserver les abonnements des lots précédents.
3. Activer `RabbitMq__PublishBestiary` et `RabbitMq__PublishContextFacts` dans les services concernés. Vérifier les confirmations de livraison et les files de rejet. Contrôler les versions initiales des catalogues et la couverture des nouvelles parties après la publication suivante.

```sql
SELECT event, count(*) FROM warehouse_context_events GROUP BY event;
SELECT event, version, valid_from, valid_to FROM warehouse_catalogues ORDER BY event, valid_from;
SELECT run_id, event, expected, actual FROM warehouse_context_streams WHERE NOT complete;
SELECT count(DISTINCT b->>'wallet_id') AS received,
       (SELECT count(*) FROM warehouse_wallet_statistics) AS reconciled
FROM warehouse_context_events WHERE event='R11' AND b->>'currency'='gold';
```

En cas de retour arrière, suspendre les nouveaux producteurs avant de restaurer les lecteurs. Conserver les données et les files. La descente de migration supprime les vues et les objets de contexte normalisés.
