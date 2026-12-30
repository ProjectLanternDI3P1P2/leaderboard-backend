# Avancement de Leaderboard

État vérifié dans les sources le **30 décembre 2026**, code applicatif de référence
`bc0344b`. La documentation et les anciens comptes rendus ont été regroupés ;
le travail restant ci-dessous concerne le produit et sa mise en service.
L'état du cluster, les migrations appliquées et le trafic réel restent à contrôler.

Le [classeur des statistiques et succès](catalogue-statistiques.xlsx), actualisé au
30 décembre 2026, comprend le catalogue métier des 330 indicateurs avec l'état du
code : **312 clés exposées, 18 réservées et 100 règles de succès actives**.
Disponibilités, unités et libellés API viennent du catalogue embarqué ; seuils,
classes et conditions des succès viennent des migrations SQL. Les priorités sont
reprises de cette page et les sources portent leur empreinte de contrôle.
Les définitions métier sont conservées comme référence ; les lectures SQL font
autorité pour les calculs. La couverture de production n'est pas déduite du classeur.

## Ce que l'équipe reprend

| Sujet | État vérifié dans le code | Référence à maintenir |
| --- | --- | --- |
| Catalogue des statistiques | **312 clés distinctes**, dans 17 familles : 292 de héros, 14 de compte et 6 de portefeuille. Les 18 autres clés du plan initial de 330 restent hors du catalogue exposé. | [Catalogue embarqué](../Leaderboard.Infrastructure/Statistics/Catalogue.json), [lectures SQL](../Leaderboard.Infrastructure/Statistics/Queries), [guide de consultation](statistics-explorer.md). |
| Succès | **100 règles actives** : 36 communes aux héros, 8 pour chacune des trois classes, 40 de compte. Un héros de classe connue voit 44 objectifs personnels ; les 40 de compte sont partagés. Les objectifs de héros et de compte ont des portées distinctes. | [Règles de héros](../Leaderboard.Infrastructure/Migrations/Hybrid/HeroCatalogue.sql), [règles de compte](../Leaderboard.Infrastructure/Migrations/Hybrid/PlayerCatalogue.sql), [tests de définition](../Leaderboard.Test/Integration/HeroRanking/HybridVictoryTests.cs). |
| Classement | Score par défaut : XP + 50 × donjons gagnés + 5 × boss + 2 × mini-boss. Les coefficients publiés et la couverture font partie du résultat. La présence d'une mesure dans l'explorateur ne la rend pas automatiquement pondérable. | [Barème](../Leaderboard.Domain/ValueObjects/RankingCatalogue.cs), [règles et périodes](architecture.md#score-et-périodes). |
| Périodes | Cumul, semaine commençant le lundi UTC et trimestre civil UTC. Les clôtures et révisions sont implémentées ; une période sans données reste vide. | [SQL des périodes](../Leaderboard.Infrastructure/Migrations/Ranking/Periods.sql). |
| Projection | Version courante **9**. Une génération est publiée atomiquement. Les faits SQL servent aux calculs ; le brut MongoDB reste nécessaire pour certains nouveaux décodages et les reprises d'anciennes projections. | [Versions](../Leaderboard.Domain/ValueObjects/HeroCounterDefinition.cs), [ordonnancement](../Leaderboard.Infrastructure/Warehouse/WarehouseRebuildScheduler.cs), [fondations](architecture.md). |
| XP | Reward décide du montant ; Progression, dans Leaderboard, inscrit le crédit individuel et les événements de sortie. L'unicité métier est `(combat_id, hero_id)`. La clôture d'un donjon ne crée pas de bonus d'XP. | [Circuit XP](architecture.md), [registre](../Leaderboard.Infrastructure/Persistence/CombatXpLedger.cs), [courbe](../Leaderboard.Domain/ValueObjects/HeroProgress.cs). |
| Contrats | Les producteurs émettent les variantes typées 40 et 41 de l'enveloppe ; 38 et 39 restent lisibles pour les archives. | [Protobuf officiel](../Leaderboard.Contracts/Protos/collection_events_v1.proto), [fiches producteurs](contract-lifecycle.md). |
| Interfaces | Le site contient l'explorateur et les journaux de succès. Le jeu actuel renvoie vers le site pour ces écrans et conserve la lecture d'XP en direct. Les écrans de classement et de succès sont hébergés par le site. | Dans `frontend-public` : `app/features/leaderboard/`. Dans `frontend-game` : `app/shared/ui/UiTopNavigation.vue`, `UiAccountMenu.vue` et `app/features/player/api/heroProgressApi.ts`. |

**Disponibilité dans le code et couverture réelle sont deux choses distinctes.**
Les 312 clés ne prouvent pas que chaque mesure reçoit des faits complets en production.
Préserver les états `notRequested`, `unavailable`, `partial`, `available`, les valeurs
inconnues et la borne `asOf`. Une preuve absente ne vaut pas zéro.
Pour un succès, `complete` renseigne la mesure ; seul `grantedAt` confirme l'attribution.

## Travaux à traiter en priorité

Les identifiants ci-dessous sont des repères de passation, pas des tickets existants.

| Priorité | Travail | Responsable | Critère de fin |
| --- | --- | --- | --- |
| P0-1 | Terminer ou confirmer l'activation coordonnée de D01 vers Reward. Le manifeste RabbitMQ consulté monte encore `leaderboard-legacy.json` ; aucune baseline d'activation n'est présente à cet emplacement. | Plateforme avec les cinq backends | Contrôle des cinq images par empreinte, migrations et lecteurs compatibles, baseline enregistrée, liaison explicitement promue, puis vérification R08/R13 sur une vraie partie. Suivre le guide GitOps, pas une simple modification de binding. |
| P0-2 | Constituer une recette intégrée du classement avec les services actuels. La CI E2E du jeu exclut explicitement le service Leaderboard. | Leaderboard, squads productrices et site | Attendus comparés aux preuves, registre XP, score, statistiques et succès sur solo, groupe, KO, départ, défaite, simulation, doublon et livraison tardive. Mesurer le délai de publication sur cet environnement. |
| P0-3 | Vérifier les migrations réellement appliquées, les répliques et les attributions antérieures à la fiabilisation. | OPS et Leaderboard | Relevé daté des images et migrations, sauvegardes restaurables, couverture et `asOf` contrôlés, examen de `warehouse_grants_for_review`. L'état vivant doit être relevé indépendamment des manifestes de déploiement. |
| P1-1 | Qualifier les recalculs sur un volume représentatif. Le recalcul des preuves reste global en présence de faits nouveaux. | Leaderboard et OPS | Temps de migration, mémoire, durée de publication, retard et capacité de rattrapage mesurés. Le banc de collecte k6 ne mesure pas toute cette chaîne. Décider ensuite des optimisations et de la rétention. |
| P1-2 | Formaliser les conventions qui restent structurantes : départ, issue individuelle, périodes, changement de règle et quatrième classe éventuelle. | Produit et squads | Règles versionnées et cas d'acceptation. Les faits historiques incomplets gardent leur indisponibilité ; pas de révocation implicite des premières attributions. |
| P1-3 | Suivre les évolutions des contrats avec les versions et sources réellement choisies. | Squads consommatrices | Compatibilité, manifeste `contracts.json`, projets, Docker et CI cohérents. Reward est en 15.0.0 côté producteur, Player et Leaderboard ; Combat et Dungeon épinglent encore 14.0.0 dans les sources examinées. Cet écart ne suffit pas à démontrer une incompatibilité. |
| P2 | Livrer les 18 mesures réservées ci-dessous par mécanique. | Squads concernées | Contrat producteur, fait conservé, calcul, couverture, API et scénario intégré validés pour chaque nouvelle clé. |

Pour P0-1, la procédure et les outils sont dans le dépôt `platform-gitops`, à
`observability/statistics/README.md` et `verify_images.py`.
Le fichier à promouvoir est `platform/rabbitmq/kustomization.yaml`.
La procédure prévoit des contrôles sur les tags et les images, puis les répliques réelles.
Le contenu GitOps seul ne prouve pas l'état vivant du broker.

### Les 18 mesures du lot F

Les clés suivantes ne figurent pas dans le catalogue exposé. Le travail porte sur
leur chaîne analytique ; une mécanique telle que la marketplace peut déjà posséder
du code métier.

| Numéros du catalogue initial | Clés | Travail de collecte à coordonner |
| --- | --- | --- |
| 226 | `debuffs_applied` | Combat : qualifier et conserver les applications de malus, leurs cibles et leur version de règle. |
| 250–251 | `trap_hits`, `trapless_wins` | Dungeon : événements de pièges et preuve complète nécessaire à une victoire « sans piège ». |
| 294–297, 300 | `purchases_made`, `sales_completed`, `sale_revenue`, `items_sold`, `market_fees` | Reward : règlements de marché confirmés et dédupliqués, avec rôles, quantités, montants, frais et annulations. |
| 298–299 | `trades_completed`, `trading_partners` | Reward : échanges effectivement conclus et partenaires, sans inférer un échange d'un mouvement de portefeuille. |
| 315–322 | `clan_active_heroes`, `clan_active_players`, `clan_xp`, `clan_wins`, `clan_full_party_wins`, `clan_bosses`, `clan_xp_per_player`, `clan_rank` | Player et Leaderboard : appartenance au clan à l'instant du fait, population, règles d'activité et de classement. |

## Comment tenir cette page à jour

Pour chaque livraison, mettre à jour le comportement obtenu, le travail restant et
la vérification effectuée. Distinguer une fonction présente dans le code, une recette
réussie et une activation confirmée en production. Une ancienne CI verte ne remplace
pas une recette intégrée du classement avec les versions retenues.

La recette complète reste à exécuter avec PostgreSQL, MongoDB authentifié et
RabbitMQ ; les conditions et commandes sont dans le [démarrage](demarrage-local.md)
et les [règles de développement](GIT_RULES.md#tests).

## Actualiser le classeur

Depuis la racine du dépôt, avec Python 3, sans base ni dépendance supplémentaire :

```bash
python3 scripts/docs/update-statistics-workbook.py
python3 scripts/docs/update-statistics-workbook.py --check
```

La génération conserve les noms, définitions métier et numéros initiaux de la feuille
`Catalogue`, puis relit les états et les règles dans le code. Mettre à jour cette
page pour que la feuille `Priorités` reflète le travail restant. Le script peut
recevoir `--as-of AAAA-MM-JJ` pour dater explicitement le relevé ; `--check` vérifie
la régénération sans modifier le fichier. Les chemins `--input` et `--output`, s'ils
sont précisés, doivent désigner des fichiers `.xlsx` dans `docs/`. La CI exécute les
tests du générateur et vérifie que le classeur correspond aux sources. Les ADR et
documents existants restent conservés.
