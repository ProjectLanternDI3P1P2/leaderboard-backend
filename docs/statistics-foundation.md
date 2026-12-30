# Lot A · Exploitation des faits de classement

Cette fiche décrit les faits et la reprise introduits par le lot A en projection v8.
La version courante est la v9 : voir la [configuration actuelle](deployment-configuration.md)
et les [règles de preuve fiabilisées](statistics-reliability.md). Les décomptes de ce
lot constituent un sous-ensemble des 312 mesures de l'[explorateur](statistics-explorer.md).

## Mise en service

Appliquer la migration EF `StatisticsFoundation` avant la nouvelle application. La lecture des
crédits utilise `Reward.Contracts` à la version épinglée dans [contracts.json](../contracts.json).
Les anciens messages restent lisibles. Le champ
`LevelUp.curve_version` est facultatif pour le passé. Les nouvelles écritures utilisent la courbe
de `HeroProgress`. Voir le [circuit de progression](collection/progression.md).

Le passage à la projection **v8** déclenche une reprise complète des reçus MongoDB encore
disponibles. Planifier ce premier passage hors pic et prévoir la place pour les générations
précédente et en construction. Ne pas lancer un deuxième recalcul manuel en parallèle.
Les lecteurs continuent à voir la génération publiée. Une fois la v8 active, les incréments
déposent leurs faits privés et leur point de reprise dans la même transaction. La publication
les rattache à la génération d'historique et bascule les compteurs en une transaction.
Un changement de poids seul réutilise les compteurs. Une nouvelle agrégation couverte par les
faits peut être ajoutée en SQL. Un nouveau décodage ou une reprise manuelle intégrale peut
toujours nécessiter MongoDB.

Pour revenir à la version applicative précédente, conserver la migration additive. Avant
toute descente de schéma, arrêter les écrivains et sauvegarder les nouvelles tables, y compris
les décisions d’XP qui ne sont pas dans le journal commun. La descente supprime ces preuves.

## Sources et politiques

- Chaque ligne de `warehouse_action_facts` identifie une contribution de héros par message
  et génération. Le lot et son curseur sont dans `warehouse_rebuilds`. La transaction métier
  peut porter plusieurs messages légitimes. Pour les agrégats de compte, compter une fois
  par message, joueur et type. L’unité et la politique d’inclusion v1 sont conservées.
  Les événements invalides restent dans le journal brut. Une suppression n’est pas une action.
- Les vues sont internes. Elles ne servent aucune liste publique de propriétaires. Les identifiants
  restent des données privées. Les faits ne contiennent ni nom, ni pseudonyme, ni courriel.
  La vue active masque le propriétaire d’un héros exclu et garde la taille initiale du groupe.
  Relire les profils actifs de Player avant toute restitution de compte ou de coéquipiers.
- La politique v1 des résultats associe session et run. Le groupe de départ reste fixe, même après
  un départ individuel. À la clôture, un abandon collectif prime. Lors d’une victoire collective,
  seuls les héros du résultat gagnent. Les autres subissent une défaite sans motif individuel déduit.
  Le classement historique continue à traiter les messages terminaux distincts selon les règles
  existantes. Les nouvelles vues de vérification isolent les conflits au lieu d’en tirer un record.
- Un débit, un KO, une sortie ou une absence de dégât ne sont pas déductibles d'un zéro d'XP.
  Le registre est l’autorité pour les montants nets. Les reçus dédiés ne sont jamais additionnés
  à leurs crédits ni aux événements de progression. Une valeur de zéro dans les agrégats de run
  représente les crédits observés à la lecture. Les crédits tardifs actualisent ces vues.
- `warehouse_observed_streams.first_observed_at` est une borne d'observation par héros, source
  et version. Elle ne prouve aucune couverture antérieure ou continue. Pour les flux v1,
  aucune série d'actions complète n'est attestée. Les succès exigeant une absence restent bloqués.

## Lecture des 102 indicateurs cibles

Les numéros correspondent au catalogue Lantern. Les vues permettent les calculs internes.
Le profil générique conserve ses six compteurs existants. L’exposition de toutes les mesures,
les périodes et les attributions de succès sont des travaux distincts.

| Numéros | Source ou calcul |
|---|---|
| 2–11 | Classement publié, `warehouse_rank_statistics`, taux de victoire du service sur les résultats rapprochés. |
| 27–54 | `warehouse_hero_runs`, `warehouse_run_starts`, `warehouse_run_statistics`. Durées en intervalles PostgreSQL, ratios entre zéro et un. Les abandons interrompent les séries. |
| 56–74 | `warehouse_hero_progress` pour la courbe v1, `warehouse_xp_statistics`, `warehouse_level_dates`, `warehouse_hero_runs` et `warehouse_run_statistics`. |
| 76–79 | `warehouse_run_starts` et `warehouse_activity_statistics`, jours UTC. |
| 90–105, 107, 110–112 | Vues des parties, `warehouse_wins_by_party_size`, `warehouse_teammate_pairs`, `warehouse_teammate_statistics` et `warehouse_host_statistics`. |
| 113–117, 120 | `warehouse_lobby_entries`, `warehouse_lobby_statistics` et `warehouse_lobby_runs`. Une attente est attribuée au héros du départ par joueur et session. Les retours ambigus ne comptent pas. |
| 121 | Rang et population publiés lus par Player pour le percentile de matchmaking. |
| 301–314 | Profil actif de Player pour le nombre de sessions terminées, le NG+, le nombre de héros et leur niveau maximal. Agrégats joueur existants pour 303–306. `warehouse_account_statistics` pour la partie observée dans la génération active. |

Les vues de séries, de participation et de compte parcourent l’historique SQL. Pour une
analyse globale, les exécuter hors du chemin des requêtes HTTP. Un héros sans classement
n'a pas de rang. Une moyenne sans échantillon ou une durée inconnue reste indéfinie.
Les dates de niveau proviennent des transitions enregistrées. Les gains historiques sans
contexte ne reçoivent pas de version de courbe ou de taille de groupe fictive.

## Contrôles de publication

La règle est identifiée par la génération et la configuration sérialisée. La source des boss
reste incomplète jusqu’à la confirmation des combats. Le catalogue indique `covered` pour
chaque entrée et les fiches indiquent `bossesCovered`. Pour le score, une composante sans
couverture et de poids positif rend la couverture partielle. Les points présents restent
explicables. La requête suivante ne doit retourner aucune ligne sur une génération v8.

```sql
SELECT h.hero_id, h.score, coalesce(sum(c.points), 0) AS recomputed
FROM warehouse_hero_rankings h
JOIN warehouse_state s ON s.active_generation_id = h.generation_id
LEFT JOIN warehouse_score_components c USING (generation_id, hero_id)
GROUP BY h.hero_id, h.score
HAVING h.score IS DISTINCT FROM coalesce(sum(c.points), 0);
```

Comparer aussi les issues par héros et les compteurs existants sur les runs complets. Examiner
les écarts de terminaux et les tailles déclarées avant de publier des comparaisons entre groupes.

```sql
SELECT status, reason, count(*) FROM warehouse_run_evidence GROUP BY status, reason;
SELECT party_size_source, party_size_mismatch, count(*)
FROM warehouse_combat_context GROUP BY party_size_source, party_size_mismatch;
```

Les journaux de consolidation distinguent `DuplicatesIgnored`, `EventsIgnored`,
`EventsApplied`, `EventsProcessed`, `CompletedAt` et `LagSeconds`. Ce dernier mesure le délai
entre borne de réception et publication. Il ne couvre ni l’attente chez le producteur ni
la durée d’attente en file. Contrôler séparément files, rejets et liaisons RabbitMQ.

## Bilans et révisions

Pour un flux doté d'un bilan autoritaire, appeler `warehouse_check_stream` avec le périmètre,
son identifiant, le héros, le flux, le numéro de révision, la version de règle, le début de
couverture, le nombre attendu, les séquences observées à partir de un et l’indicateur de clôture.
Une liste vide attestée est différente d’une liste inconnue. Les doublons sont neutralisés.
Une arrivée tardive déclenche une nouvelle évaluation du seul périmètre touché avec une révision
supérieure. La lecture de `warehouse_latest_evidence` sélectionne la révision maximale.
Seul `complete` sur chacun des flux requis autorise une preuve. Une ligne absente, `unknown`,
`pending` ou `incomplete` ne l’autorise jamais. Les lots suivants raccordent leurs bilans
D14, C10 et R13 par des contrôles spécifiques ; voir les
[preuves avancées](statistics-advanced.md). Cette fonction générique ne constitue
pas à elle seule une attestation de couverture des producteurs.
