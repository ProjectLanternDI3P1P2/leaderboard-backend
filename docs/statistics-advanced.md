# Lot C · Combat, exploration et inventaire

Le lot C a ajouté 126 mesures SQL et 13 règles de succès, portant alors le catalogue
de 23 à 36. Le [catalogue actif](statistics-explorer.md) comprend désormais 100 règles.
Les règles utilisent le service du [lot B](statistics-ranking.md) et les contrôles
de la [fiabilisation E](statistics-reliability.md). Les pondérations du classement
public restent inchangées. Les mesures sont maintenant consultables par leur
propriétaire via l'explorateur ; les preuves et détails opérationnels restent internes.

## Ordre de mise en service

1. Préparer les liaisons RabbitMQ et les permissions du lot C dans GitOps. Vérifier la file brute pour les trois routes ci-dessous et la nouvelle file `reward.dungeon-run-ended` sur `dungeon.dungeon-run-ended.v1`, avec sa file de rejet.
2. Appliquer la migration EF `AdvancedEvidence` puis mettre à jour tous les collecteurs et workers Leaderboard avant de démarrer la publication des détails. Conserver les abonnements D04 et C05 du lot B.
3. Migrer Reward, Combat et Dungeon. Préparer Reward avec `RabbitMq__PublishInventoryFacts` et `RabbitMq__ConsumeRunClosures`, puis Combat avec `RabbitMq__PublishEvidence` et `RabbitMq__ConsumeCombatProofs`. Déployer Dungeon avec les références stables des appels d’inventaire et les clés de salle. Vérifier les versions de RPC avant d’activer les parcours.
4. Suivre une partie complète puis vérifier les files de rejet, les clôtures et les résultats des requêtes de contrôle. Tester une livraison tardive à la publication suivante. Les anciens combats et les parties déjà en cours sans journal initial peuvent rester incomplets.

Pour revenir à la version précédente, suspendre les nouveaux producteurs avant de revenir aux anciens lecteurs. Conserver la base et les files. Une descente de schéma supprimerait les détails normalisés et les règles C. Les clés étrangères bloquent cette opération dès qu’une évaluation ou un succès publié dépend des règles.

## Données conservées

Depuis le lot E, le [contrat Protobuf](../Leaderboard.Contracts/Protos/collection_events_v1.proto) utilise `GameEventEnvelope.typed_evidence` au champ 40. Un lot porte une partie, un couple héros et joueur de référence et, pour Combat, le combat. R06 accepte un changement hors partie. Chaque élément de `records` possède une variante Protobuf typée. Le lecteur accepte encore le champ 38 des archives. Les actions de groupe sont attribuées à leur auteur et à leur destinataire. Un lot ne donne aucun point et ne compte comme aucune action.

Voir [Fiabilisation du lot E](statistics-reliability.md) pour les prérequis, les règles de preuve et les nouvelles vues de contrôle.

| Échange et clé | Portée des séquences | Contenu |
| --- | --- | --- |
| `combat.events` · `combat.evidence-batch.v1` | Combat et type de fait | C01 effectif initial, C07 commande appliquée, C02 compétence, C04 usage, C09 tour, C08 effet sur une cible, C10 clôture |
| `dungeon.events` · `dungeon.evidence-batch.v1` | Partie et type de fait, puis héros pour chaque pas | D03 changement d’étage, D05 ouverture, D06 plan, D07 entrée physique, D08 déplacements, D09 rencontre, D11 effet hors combat, D14 bilan |
| `rewards.events` · `rewards.evidence-batch.v1` | Partie et héros, avec compteurs distincts pour crédits, débits et équipement | R08 état initial, R15 recharge, R06 changement, R07 débit, R03 génération, R04 réclamation, R02 ligne créditée, R13 bilan révisable |

Les octets originaux restent archivés dans MongoDB. PostgreSQL conserve les enregistrements JSON dans `warehouse_action_facts.evidence`. Un déclencheur les indexe à l’insertion dans `warehouse_detail_records`. Le changement de génération, les contraintes de suppression et le dédoublonnage par message suivent le fait source. La vue `warehouse_details` ne lit que l’historique publié. Une nouvelle mesure sur un champ conservé peut ainsi être calculée en SQL. Un champ jamais émis, ou émis avant l’installation d’un lecteur compatible, ne peut pas être déduit de ces vues.

## Calcul et vérification

- La plus haute révision de chaque bilan fait foi. Deux bilans de même révision, un trou, une identité dupliquée ou des bornes incohérentes ne certifient pas le flux concerné. Les séquences commencent à 1. Un bilan vide indique zéro à la borne finale. R15 se vérifie par nombre d’opérations et identifiants de recharge.
- Les effets de combat sont joints à C01 et C07. Le combat exige l’accord de D04 et C05. Une compétence de zone a un coût unique. Un soin différé reste attribué à sa commande. Les dégâts et soins utilisent les variations de PV par effet et par cible.
- Une victoire sans dégâts ou soins exige D01, D02, D14, D11 et les effets complets de tous les combats attendus pour le héros. La victoire sans consommable vérifie aussi les usages de combat et R13 avec R07. Une recharge seule est permise. Un défaut de D05 ne suspend aucune de ces règles.
- L’exploration ordinaire se mesure sur les salles accessibles des étages atteints en vie. Les salles secrètes sont comptées séparément. La visite est personnelle. Un pas sur une porte compte pour le déplacement d’une case. L’apparition à l’étage suivant et le déplacement d’un fantôme ne comptent pas.
- L’inventaire distingue génération, refus, débit, transfert, équipement et recharge. Une pile crédite uniquement le delta R02. Le contexte des effets ne multiplie jamais les unités R07. Le maximum de butin par partie attend la clôture du flux de gains.
- `warehouse_refresh_evidence()` recalcule les contrôles et les 13 mesures utilisées par les succès dans la transaction de publication. Les valeurs inconnues restent nulles pour les règles en attente. Un cumul positif peut progresser à partir des parties vérifiées. Les attributions déjà accordées sont conservées lors des réévaluations.

### Contrôles en lecture seule

```sql
SELECT run_id, scope_id, event, revision, expected, actual, first_seq, last_seq
FROM warehouse_detail_checks WHERE NOT complete ORDER BY run_id, event;

SELECT run_id, hero_id, damage, healing, consumed
FROM warehouse_run_proofs WHERE damage IS NULL OR consumed IS NULL;

SELECT achievement_id, coverage_status, count(*) AS heroes
FROM warehouse_ranking_evaluations
WHERE superseded_by IS NULL GROUP BY achievement_id, coverage_status;
```

La première requête porte sur les flux déclarés. Pour repérer un bilan totalement absent, comparer les identifiants de `warehouse_details` et `warehouse_detail_closures` avec les parties et combats connus. La durée du recalcul dépend de l’historique PostgreSQL conservé. Mesurer cette durée en préproduction avec un volume représentatif de parcours complets.

La migration exécute `ANALYZE warehouse_state` pour indiquer à PostgreSQL que la table ne contient qu’une ligne. Sur une base de test PostgreSQL 17 neuve, la fonction de recalcul a pris 2,6 secondes pour 250 copies d’un combat avec identifiants distincts, soit 17 250 faits. Ce chronométrage local exclut l’ingestion et la publication du classement. Il ne garantit aucun délai en production.

## Index des 126 mesures

Chaque vue ci-dessous expose `hero_id`. Les ventilations conservent leurs dimensions, par exemple la compétence, le type de salle ou l’objet et son contexte. Les ratios sont exprimés entre 0 et 1 quand le dénominateur est connu et non nul.

| Vue SQL | Colonnes du lot C |
| --- | --- |
| `warehouse_action_statistics` | `low_hp_wins`, `no_item_combat_wins`, `no_skill_combat_wins`, `no_timeout_wins`, `actions_performed`, `hero_turns`, `basic_attacks`, `defend_actions`, `passes`, `timed_out_turns`, `timeout_rate`, `mana_spent`, `max_mana_per_combat` |
| `warehouse_turn_response` | `turn_response_time` |
| `warehouse_skill_breakdown` | `skill_uses_by_id` |
| `warehouse_skill_statistics` | `skills_used`, `distinct_skills_used`, `skill_targets_applied`, `skill_targets_dodged`, `max_skill_targets`, `offensive_skills`, `support_skills`, `aoe_casts`, `max_distinct_skills_run`, `damage_per_mana`, `healing_per_mana` |
| `warehouse_offense` | `killing_blows`, `boss_killing_blows`, `assists`, `max_kills_one_action`, `damage_dealt`, `max_hit`, `max_action_damage`, `max_combat_damage`, `max_run_damage`, `boss_damage`, `basic_attack_damage`, `skill_damage`, `hit_attempts`, `hits_landed`, `accuracy`, `critical_hits`, `critical_damage`, `critical_rate`, `best_critical_streak`, `healing_done`, `ally_healing`, `self_healing`, `max_heal`, `max_ally_healing_combat`, `allies_healed`, `emergency_heals`, `support_wins`, `overhealing`, `buffs_applied` |
| `warehouse_defense` | `flawless_combat_wins`, `damage_taken`, `dodges`, `dodge_rate`, `best_dodge_streak`, `defended_hits`, `damage_prevented`, `max_survived_hit`, `min_hp_win_ratio`, `healing_received`, `mana_restored` |
| `warehouse_damage_ratios` | `damage_per_turn`, `damage_per_combat` |
| `warehouse_floor_statistics` | `floor_transitions`, `floors_visited`, `deepest_floor_alive` |
| `warehouse_room_breakdown` | `rooms_by_type` |
| `warehouse_exploration` | `rooms_explored`, `treasure_rooms`, `secret_rooms`, `secret_variants`, `max_rooms_run`, `exploration_rate`, `full_floors`, `full_exploration_wins` |
| `warehouse_movement_runs` | `steps` |
| `warehouse_movement_statistics` | `unique_tiles`, `backtrack_rate` |
| `warehouse_step_records` | `fewest_steps_win` |
| `warehouse_mob_breakdown` | `mob_encounters_by_kind` |
| `warehouse_encounter_statistics` | `final_boss_wins`, `floor_guardians_defeated`, `encounters_triggered` |
| `warehouse_chest_statistics` | `chests_opened`, `max_chests_run`, `all_chests_wins`, `chests_skipped_wins` |
| `warehouse_loot_statistics` | `rewards_earned`, `items_received`, `distinct_items`, `boss_loot`, `monster_loot`, `unique_party_loot`, `rare_or_better`, `epic_or_better`, `legendary_items`, `distinct_legendaries`, `best_loot_run` |
| `warehouse_loot_breakdown` | `rewards_by_source`, `loot_by_rarity`, `items_by_category` |
| `warehouse_claim_statistics` | `chest_claims`, `loot_pending_capacity` |
| `warehouse_use_statistics` | `items_consumed`, `exploration_consumables`, `healing_potions`, `mana_potions`, `buff_potions` |
| `warehouse_consumable_breakdown` | `consumables_by_item` |
| `warehouse_applied_items` | `consumables_used` |
| `warehouse_gear_statistics` | `equipment_changes`, `equipment_replacements`, `slots_used`, `items_unequipped`, `distinct_equipped_items`, `full_loadout` |
| `warehouse_weapon_wins` | `wins_by_weapon` |
| `warehouse_unarmed` | `unarmed_wins` |
| `warehouse_clean_runs` | `no_consumable_wins`, `no_heal_wins`, `no_damage_wins` |
