# Passation Leaderboard et Progression

État du code local vérifié le **30 décembre 2026**, sur `dev` à `55f6bc96`.
Cette fiche décrit les sources examinées. Elle ne certifie pas l'état du cluster,
des paquets distants ou des données de production.

Le rangement est effectué : les anciens documents et artefacts sont dans une
[archive datée et indexée](../archives/2026-12-30-racine/README.md). Le
[bilan des déplacements et corrections](audit-racine-2026-12-30.md) trace le traitement
des 20 fichiers initiaux. La racine englobante ne contient plus de fichiers épars.
Les guides ci-dessous ont été réconciliés avec le code ; le comportement applicatif
n'a pas été modifié par ce rangement.

## Ce que l'équipe reprend

| Sujet | État vérifié dans le code | Référence à maintenir |
| --- | --- | --- |
| Catalogue des statistiques | **312 clés distinctes**, dans 17 familles : 292 de héros, 14 de compte et 6 de portefeuille. Les 18 autres clés du plan initial de 330 restent hors du catalogue exposé. | [Catalogue embarqué](../../Leaderboard.Infrastructure/Statistics/Catalogue.json), [lectures SQL](../../Leaderboard.Infrastructure/Statistics/Queries), [guide de consultation](../statistics-explorer.md). |
| Succès | **100 règles actives** : 36 communes aux héros, 8 pour chacune des trois classes, 40 de compte. Un héros de classe connue voit 44 objectifs personnels ; les 40 de compte sont partagés. Les 36 exemples des anciens fichiers ne sont plus le catalogue actif. | [Règles de héros](../../Leaderboard.Infrastructure/Migrations/Hybrid/HeroCatalogue.sql), [règles de compte](../../Leaderboard.Infrastructure/Migrations/Hybrid/PlayerCatalogue.sql), [tests de définition](../../Leaderboard.Test/Integration/HeroRanking/HybridVictoryTests.cs). |
| Classement | Score par défaut : XP + 50 × donjons gagnés + 5 × boss + 2 × mini-boss. Les coefficients publiés et la couverture font partie du résultat. La présence d'une mesure dans l'explorateur ne la rend pas automatiquement pondérable. | [Barème](../../Leaderboard.Domain/ValueObjects/RankingCatalogue.cs), [score et périodes](../statistics-ranking.md), [fiabilisation](../statistics-reliability.md). |
| Périodes | Cumul, semaine commençant le lundi UTC et trimestre civil UTC. Les clôtures et révisions sont implémentées ; une période sans données reste vide. | [SQL des périodes](../../Leaderboard.Infrastructure/Migrations/Ranking/Periods.sql). |
| Projection | Version courante **9**. Une génération est publiée atomiquement. Les faits SQL servent aux calculs ; le brut MongoDB reste nécessaire pour certains nouveaux décodages et les reprises d'anciennes projections. | [Versions](../../Leaderboard.Domain/ValueObjects/HeroCounterDefinition.cs), [ordonnancement](../../Leaderboard.Infrastructure/Warehouse/WarehouseRebuildScheduler.cs), [fondations](../statistics-foundation.md). |
| XP | Reward décide du montant ; Progression, dans Leaderboard, inscrit le crédit individuel et les événements de sortie. L'unicité métier est `(combat_id, hero_id)`. La clôture d'un donjon ne crée pas de bonus d'XP. | [Circuit XP](../collection/progression.md), [registre](../../Leaderboard.Infrastructure/Persistence/CombatXpLedger.cs), [courbe](../../Leaderboard.Domain/ValueObjects/HeroProgress.cs). |
| Contrats | Les producteurs émettent les variantes typées 40 et 41 de l'enveloppe ; 38 et 39 restent lisibles pour les archives. | [Protobuf officiel](../../Leaderboard.Contracts/Protos/collection_events_v1.proto), [fiches producteurs](../collection/README.md). |
| Interfaces | Le site contient l'explorateur et les journaux de succès. Le jeu actuel renvoie vers le site pour ces écrans et conserve la lecture d'XP en direct. Son classement et son journal intégrés ont été retirés au commit `aa9e4bb` du 25 décembre. | Dans `frontend-public` : `app/features/leaderboard/`. Dans `frontend-game` : `app/shared/ui/UiTopNavigation.vue`, `UiAccountMenu.vue` et `app/features/player/api/heroProgressApi.ts`. |

**Disponibilité dans le code et couverture réelle sont deux choses distinctes.**
Les 312 clés ne prouvent pas que chaque mesure reçoit des faits complets en production.
Préserver les états `notRequested`, `unavailable`, `partial`, `available`, les valeurs
inconnues et la borne `asOf`. Une preuve absente ne vaut pas zéro.
Pour un succès, `complete` renseigne la mesure ; seul `grantedAt` confirme l'attribution.

## Circuit métier à comprendre avant de modifier les calculs

1. Dungeon accepte le résultat du combat et publie D04 sur `dungeon.progression`.
   Reward, Combat et Leaderboard possèdent chacun leur file pour cette preuve.
2. Reward conserve son tirage et les confirmations. Dans la formule 2, les héros KO
   sont exclus et le montant d'un run démarré en groupe subit une réduction de 15 %.
   Le montant est déjà réduit dans le message XP ; Leaderboard ne le réduit pas à nouveau.
3. Leaderboard vérifie les départs auprès de Player. Un départ strictement antérieur
   à la fin du combat exclut le héros ; l'égalité ne l'exclut pas. La première décision
   validée est conservée. Une rediffusion ne recalcule pas l'éligibilité à partir du
   profil courant.
4. Le registre XP et son outbox sont transactionnels. C05 sert notamment aux monstres
   confirmés et au score ; il ne remplace pas le message Reward comme source du montant XP.
5. Le collecteur archive le corps AMQP dans MongoDB avant l'ACK. Les consolidations
   publient ensuite les statistiques, les périodes et les progrès vérifiables en SQL.

Les anciennes données de formule 1 n'attestent pas le même état KO. Ne pas leur appliquer
rétroactivement une règle actuelle sans décision et sans preuve conservée.
La formule de niveau est distincte du niveau personnel de donjon : le coût du niveau N
au suivant est `100 × N × (N + 9)` XP. Les 25 000 XP fixes relèvent de la démonstration.

## Travaux à traiter en priorité

Les identifiants ci-dessous sont des repères de passation, pas des tickets existants.

| Priorité | Travail | Responsable | Critère de fin |
| --- | --- | --- | --- |
| P0-1 | Terminer ou confirmer l'activation coordonnée de D01 vers Reward. Le manifeste RabbitMQ consulté monte encore `leaderboard-legacy.json` ; aucune baseline d'activation n'est présente à cet emplacement. | Plateforme avec les cinq backends | Contrôle des cinq images par empreinte, migrations et lecteurs compatibles, baseline enregistrée, liaison explicitement promue, puis vérification R08/R13 sur une vraie partie. Suivre le guide GitOps, pas une simple modification de binding. |
| P0-2 | Constituer une recette intégrée du classement avec les services actuels. La CI E2E du jeu exclut explicitement le service Leaderboard. | Leaderboard, squads productrices et site | Attendus comparés aux preuves, registre XP, score, statistiques et succès sur solo, groupe, KO, départ, défaite, simulation, doublon et livraison tardive. Mesurer le délai de publication sur cet environnement. |
| P0-3 | Vérifier les migrations réellement appliquées, les répliques et les attributions antérieures à la fiabilisation. | OPS et Leaderboard | Relevé daté des images et migrations, sauvegardes restaurables, couverture et `asOf` contrôlés, examen de `warehouse_grants_for_review`. Ne pas déduire une panne actuelle de Combat d'une notification du 25 décembre. |
| P1-1 | Qualifier les recalculs sur un volume représentatif. Le recalcul des preuves reste global en présence de faits nouveaux. | Leaderboard et OPS | Temps de migration, mémoire, durée de publication, retard et capacité de rattrapage mesurés. Le banc de collecte k6 ne mesure pas toute cette chaîne. Décider ensuite des optimisations et de la rétention. |
| P1-2 | Formaliser les conventions qui restent structurantes : départ, issue individuelle, périodes, changement de règle et quatrième classe éventuelle. | Produit et squads | Règles versionnées et cas d'acceptation. Les faits historiques incomplets gardent leur indisponibilité ; pas de révocation implicite des premières attributions. |
| P1-3 | Suivre les évolutions des contrats avec les versions et sources réellement choisies. | Squads consommatrices | Compatibilité, manifeste `contracts.json`, projets, Docker et CI cohérents. Reward est en 15.0.0 côté producteur et Player ; Leaderboard, Combat et Dungeon épinglent encore 14.0.0 dans les sources examinées. Cet écart ne suffit pas à démontrer une incompatibilité. |
| P2 | Livrer les 18 mesures réservées ci-dessous par mécanique. | Squads concernées | Contrat producteur, fait conservé, calcul, couverture, API et scénario intégré validés pour chaque nouvelle clé. |

Pour P0-1, la procédure et les outils sont dans le dépôt `platform-gitops`, à
`observability/statistics/README.md` et `verify_images.py`.
Le fichier à promouvoir est `platform/rabbitmq/kustomization.yaml`.
La procédure prévoit des contrôles sur les tags et les images, puis les répliques réelles.
Le contenu GitOps seul ne prouve pas l'état vivant du broker.

### Les 18 mesures du lot F

La comparaison des clés du plan JSON initial avec le catalogue embarqué donne exactement
les absences suivantes. Le manque porte sur leur chaîne analytique ; une mécanique telle
que la marketplace peut déjà posséder du code métier.

| Numéros du catalogue initial | Clés | Travail de collecte à coordonner |
| --- | --- | --- |
| 226 | `debuffs_applied` | Combat : qualifier et conserver les applications de malus, leurs cibles et leur version de règle. |
| 250–251 | `trap_hits`, `trapless_wins` | Dungeon : événements de pièges et preuve complète nécessaire à une victoire « sans piège ». |
| 294–297, 300 | `purchases_made`, `sales_completed`, `sale_revenue`, `items_sold`, `market_fees` | Reward : règlements de marché confirmés et dédupliqués, avec rôles, quantités, montants, frais et annulations. |
| 298–299 | `trades_completed`, `trading_partners` | Reward : échanges effectivement conclus et partenaires, sans inférer un échange d'un mouvement de portefeuille. |
| 315–322 | `clan_active_heroes`, `clan_active_players`, `clan_xp`, `clan_wins`, `clan_full_party_wins`, `clan_bosses`, `clan_xp_per_player`, `clan_rank` | Player et Leaderboard : appartenance au clan à l'instant du fait, population, règles d'activité et de classement. |

## Documentation de référence

| Besoin | Lecture |
| --- | --- |
| Comprendre les API et les valeurs inconnues | [statistics-explorer.md](../statistics-explorer.md) et les contrôleurs dans `Leaderboard.Presentation/Controllers`. |
| Comprendre la collecte et l'XP | [collection/README.md](../collection/README.md), [contrat commun](../collection/contrat-commun.md), [progression](../collection/progression.md). |
| Comprendre les calculs et les preuves | [Fondations A](../statistics-foundation.md), [classement B](../statistics-ranking.md), [preuves C](../statistics-advanced.md), [contexte D](../statistics-context.md), [fiabilisation E](../statistics-reliability.md). Ces fiches précisent les évolutions de projection ; les versions exactes sont dans les manifestes, sans réinstaller les préversions historiques. |
| Modifier ou publier un contrat | [contract-lifecycle.md](../contract-lifecycle.md), `contracts.json`, sources `.Contracts` et scripts `.github/actions/contracts`. |
| Exploiter le service | [ops/README.md](../ops/README.md), [deployment-configuration.md](../deployment-configuration.md), procédures du dépôt GitOps. Démarrage autonome dans [demarrage-local.md](../demarrage-local.md). |
| Expliquer un choix | [ADR](../adr), [historique d'implémentation](../historique-implementation). Conserver le statut et la date d'une décision historique. |
| Prévenir les régressions | [Tests](../../Leaderboard.Test), fixtures de collecte, [banc et rapports k6](../../scripts/collection/README.md). |

Conserver aussi les migrations, le brut nécessaire aux reprises, les registres XP,
les décisions de présence, les attributions et les marqueurs d'effacement.
Leur ancienneté ou leur absence de référence directe dans un écran ne justifie pas leur suppression.

Le [catalogue métier initial](../archives/2026-12-30-racine/Lantern-statistiques.md),
les JSON, classeurs et anciens comptes rendus sont conservés comme références
historiques. Lire les avertissements d'archive : les travaux déjà livrés et les
anciens statuts de PR ne sont pas un nouveau backlog.

## Vérifications réalisées et limites

- Lors de l'audit, les 20 fichiers ordinaires à la racine ont été inventoriés : 12 Markdown,
  2 JSON, 4 classeurs XLSX, un CSV et un ZIP. Les classeurs et les paquets ont été
  ouverts ; les feuilles, les tables structurées, les versions et les empreintes
  ont été inspectées. Les relations ont été comparées aux sources utiles des services.
- Catalogue : 312 clés uniques ; aucune clé supplémentaire par rapport au plan initial ;
  les 18 absences sont toutes affectées à F dans ce plan. Les nombres de portées ont
  été recomptés depuis le JSON embarqué.
- Compilation Release réussie après restauration forcée depuis le cache NuGet local
  et reconstruction, avec **zéro avertissement et zéro erreur**. Les premiers artefacts
  locaux mélangeaient des dépendances Reward 13 et 14 ; la restauration et la reconstruction
  ont aligné les dépendances transitives sur 14 avant le résultat retenu.
- **443 tests .NET sans infrastructure ont réussi**. Le filtrage exclut l'espace de noms
  `Leaderboard.Test.Integration*`, `CollectionIntegrationTests`, `CapacityTests` et
  `HeroRankingPagingEndpointTests`. Cette dernière classe, bien que rangée ailleurs,
  initialise PostgreSQL ; ses cinq cas n'ont pas pu s'exécuter ici à cause de l'accès socket refusé.
- Automatisation des contrats : **128 cas Python, 127 réussis et un ignoré**.
  Son test de génération vérifie aussi la cohérence des cinq dépôts voisins et des
  contextes Compose lorsqu'ils sont présents.
- Santé des files : **10 tests Python réussis**. Les suites GitOps de topologie,
  d'images et de migrations n'ont pas pu être validées : `kubectl` est absent.
- Docker est inaccessible dans cet environnement. Aucune recette intégrée, aucun
  test de charge et aucune inspection du cluster ou des données de production n'ont
  été réalisés. Les statuts GitHub, Azure Boards et Argo CD historiques n'ont pas été réinterrogés.

La commande de tests locaux complets reste celle du dépôt, avec PostgreSQL, MongoDB
en replica set et RabbitMQ disponibles :

```bash
dotnet test --solution Leaderboard.Presentation.slnx --parallel none
```

Le rangement documentaire a ensuite contrôlé les empreintes des 26 fichiers
archivés, l'équivalence des six membres du ZIP supprimé et les liens locaux de la
documentation. Les tests applicatifs ci-dessus sont ceux de l'audit du code,
réalisé avant les seules modifications documentaires.

Les résultats historiques des anciens fichiers racine restent des preuves datées
de leurs révisions respectives ; ils ne sont pas les résultats de cette analyse.
