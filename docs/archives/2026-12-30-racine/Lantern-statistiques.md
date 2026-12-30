# Lantern · Statistiques de classement et succès

> **Archive historique — ne pas utiliser comme état actuel.**
> Origine : `Lantern-statistiques.md`. Document conservé lors du rangement du 30 décembre 2026.
> Les statuts, versions et travaux annoncés sont ceux du relevé initial.
> Lire la [passation actuelle](../../passation/README.md) pour reprendre le service.

**330 indicateurs répartis en 18 familles, dont 36 exemples d’utilisation pour des succès.** Le classement reste centré sur le héros. Les indicateurs couvrent aussi son historique, les profils de compte, les portefeuilles et une future vue de clan. Un indicateur peut être un compteur, un ratio, un record ou une information de contexte. Les variantes par classe, période ou type d’objet ne sont pas comptées séparément.

[Ouvrir le classeur filtrable](Lantern-statistiques.xlsx) · [Inventaire de collecte](Lantern-inventaire-collecte.md) · [Revue des branches](Lantern-revue-dev.md) · [Liste complète](#catalogue) · [Exemples de succès](#succes) · [Sources](#sources)

## Par quoi commencer

1. **Rendre les statistiques du profil cohérentes.** Afficher les six compteurs du héros, les victoires, les défaites, les abandons, les séries et le détail solo/groupe. Utiliser un catalogue commun pour le site et le jeu. Afficher zéro pour une mesure alimentée sans occurrence et « indisponible » si la source manque.
2. **Rendre le score vérifiable.** Expliquer les points de chaque héros. La formule par défaut est **XP + 50 × donjons gagnés + 5 × boss vaincus + 2 × mini-boss vaincus**. Tant que les boss ne sont pas alimentés, signaler les deux composantes indisponibles. Conserver les coefficients existants et l’XP brute séparée. Donner accès aux six tris actuels.
3. **Proposer des classements de performance.** Ajouter d’abord les meilleures séries, victoires solo, victoires en groupe et records d’XP sur une partie. Puis la plus grande difficulté vaincue, les boss et les meilleurs temps, à difficulté et effectif comparables. L’XP dépend d’un tirage, de la difficulté et du nombre de parties. La série et le temps de victoire répondent à d’autres questions.
4. **Publier de vraies périodes.** Calculer semaine et saison sur les dates de jeu, conserver les rangs aux clôtures et afficher la progression entre deux publications comparables.
5. **Préparer les succès dès maintenant.** Commencer par les seuils simples et les séries. Collecter dès que possible le résultat individuel de chaque combat et le résumé de chaque run. Les défis sans dégâts, sans soin ou sans objet nécessitent un historique complet.

### Douze ajouts calculables sans nouveau producteur

| Question du joueur | Statistiques à ajouter |
|---|---|
| Comment finissent mes parties ? | Défaites personnelles, abandons, taux d’abandon |
| Est-ce que je progresse ? | Série actuelle, meilleure série, taux de victoire des dix dernières parties |
| Suis-je meilleur à plusieurs ? | Victoires solo, victoires en groupe, taux de victoire solo, taux de victoire en groupe |
| Quels sont mes records ? | Meilleur gain d’XP en une partie, victoires en groupe sans perte |

Ces calculs supposent que les départs, résultats et crédits nécessaires ont bien été conservés. Une partie sans départ connu ne permet pas de trancher entre solo et groupe.

## Ce que permettent les versions examinées

| Point vérifié | Observation et conséquence |
|---|---|
| Statistiques du héros | La version 7 de la projection expose `lobbies_joined`, `dungeons_started`, `games_completed`, `dungeons_completed`, `runs_solo` et `runs_in_party`. Le catalogue statique du site prévoit 15 clés. Quatre correspondent. Le site ignore les deux compteurs de groupe. Les onze clés restantes du site ne sortent pas de cette projection réelle. |
| Parties jouées | `games_played` figure dans les catalogues mais sa définition est ambiguë. Je propose de le traiter comme un alias d’affichage de `dungeons_started`. Il ne constitue pas un 331e indicateur. `games_completed` désigne tous les résultats terminaux et `dungeons_completed` les victoires personnelles. |
| Taux de victoire | Le calcul actuel inclut les abandons au dénominateur. Exemple avec 7 victoires, 2 défaites et 1 abandon sur 10 parties terminées, le taux affiché est de 70 %. Pour un tri compétitif, je propose un minimum de 10 parties par période, à valider. Afficher le taux et l’effectif sur le profil dès la première partie. |
| Tri et classement | Six tris existent, score, XP, niveau, taux de victoire, dernière activité et donjons gagnés. À égalité, départage par score puis identifiant de héros. Le filtre de classe recalcule les rangs. La recherche les conserve. Un héros actif sans XP ni score positif reste visible sur son profil sans rang. |
| Périodes et tendances | La projection réelle ne sert que le cumul historique. Les données de démonstration peuvent fournir semaine, saison et variation de rang. En production, une période sans données dédiées reste vide. Prévoir des fenêtres UTC début inclus et fin exclue. Dater l’XP au crédit, la victoire à la clôture du donjon et le boss à la fin du combat accepté. |
| Boss | Les tests de score injectent des faits. Le projecteur lit les monstres de `CombatCompleted`, dont aucun producteur actif n’a été identifié dans les sources examinées. `CombatEnded` ne doit pas compter aussi. Ajouter l’état du héros et appliquer l’éligibilité au moment du combat. Une victoire de donjon seule ne prouve aucun nombre de boss. |
| Combat | Le flux direct `Dungeon → Reward` contient déjà `CombatResolved` avec combat, run, étage, difficulté, issue, taille initiale et KO. Ce flux est distinct du journal brut de Leaderboard. L’exploiter pour les résultats individuels après raccordement. Le monstre, son rang et les actions détaillées nécessitent d’autres faits. |
| Groupe et sorties | La taille au lancement fait foi pour le classement solo/groupe et la réduction d’XP de 15 % déjà appliquée. Un membre hors combat peut quitter la partie. La participation initiale subsiste dans le classement actuel. Un unique vainqueur ne prouve plus que tous ses alliés ont été mis KO. La dernière section de la documentation de groupe doit être révisée. |
| Admissibilité | Reward exclut les KO du gain de combat. Leaderboard filtre les départs antérieurs à la fin du combat. Un fantôme autorisé à observer le combat suivant ne compte pas comme combattant. |
| Consommables | Le remplissage de fioles à l’entrée du donjon, les attributions et les débits sont distincts. Un zéro exige la preuve des usages en exploration et au combat. |
| Site et jeu | Le site lit le profil connecté via GET /api/leaderboard/v1/players/me/profile. L’interface de classement examinée ne reprend pas encore les filtres de groupe et coéquipiers de l’historique. Dans le jeu, un renvoi vers le site et l’affichage d’XP ont été repérés. Les demandes Azure 375 à 377 restent ouvertes. |
| Niveaux | Distinguer niveau d’XP du héros, niveau de donjon individuel, difficulté figée du run, étage interne au run et NG+ du compte. Le champ `NgTier` du détail est calculé par division du niveau par 30. Il ne prouve aucune difficulté vaincue. |
| Dates et compte | La dernière activité du classement vient des événements de création et de progression pris en compte. Ajouter la dernière partie terminée pour les défaites sans XP. Le nombre de sessions du compte dans Player retient le statut Completed. Les actions agrégées du joueur mélangent plusieurs types d’événements. Elles ne mesurent pas ses commandes de combat. |

## Règles à préserver

- **Attribution.** Conserver les identifiants du héros, du joueur, de la session, du run, du combat et du fait métier pertinent. Distinguer coup de grâce, assistance et victoire d’équipe. Les profils publics suivent les héros actifs et les coéquipiers identifiables publiquement. Les informations de portefeuille et les expirations de tour restent privées.
- **Historique.** Dédupliquer les livraisons par `message_id`. Des faits différents peuvent partager un `transaction_id`. Pour les nouveaux flux, garantir aussi l’unicité métier, par exemple un crédit par combat et héros, une ouverture par run, étage et coffre. Conserver les horodatages métier et réordonner les séries lors de faits tardifs.
- **Données manquantes.** Une valeur zéro, une mesure indisponible, une absence de classement et un ratio sans dénominateur ont des sens différents. Ne jamais valider un succès d’absence sur un journal incomplet. Garder la date de début de couverture de chaque mesure.
- **Comparabilité.** Ventiler par héros, classe, période, taille initiale, niveau de donjon, étage, version du jeu ou du générateur selon le cas. Donner le contexte des records et conserver le run justificatif. Un tri thématique n’ajoute aucun point au score principal. Les récompenses aléatoires, mouvements répétables, échanges et entrées de lobby restent hors score.
- **Fraîcheur.** Les tickets 358 et 361 visent l’affichage sous cinq minutes après la fin de partie. Pendant un calcul, garder la dernière publication complète. La barre d’XP du jeu peut être en avance grâce au registre de crédits.
- **Collecte minimale pour les défis.** À chaque combat, conserver par héros les PV de départ, minimum et fin, le KO, les dégâts perdus et infligés, les soins, les consommations, les tours, les ennemis et le statut de complétude. À la clôture, regrouper les preuves de combat et d’exploration. Pour une réussite en une action, conserver l’identifiant d’action et son résumé. Une somme de carrière ne permet pas de retrouver ces records.

<a id="catalogue"></a>
## Catalogue

Les priorités et les nouveaux tris proposés sont des recommandations. **P0** couvre le classement et les fondations à fiabiliser, **P1** le profil et les succès, **P2** les enrichissements ou fonctionnalités futures. Les identifiants existants du catalogue sont conservés. Les autres clés sont des propositions de travail.

| État | Nombre | Interprétation |
| --- | --- | --- |
| Existant | 31 | Déjà calculé ou retourné dans le code examiné, parfois sur un autre écran ou service. Aucune garantie de déploiement. |
| Calculable | 79 | Les faits nécessaires existent déjà côté Leaderboard ou dans ses lectures de profil. Agrégation à créer sur l’historique disponible. |
| Contrat prévu | 37 | Le contrat de collecte décrit le fait. Publication réelle ou éligibilité à compléter et projection héros à vérifier. |
| À raccorder | 120 | Données présentes ou reconstituables dans un service du jeu. Raccordement, enrichissement ou conservation à prévoir. |
| À collecter | 45 | Nouvelle observation, preuve ou série de relevés nécessaire. |
| Futur | 18 | Dépend d’une fonctionnalité ou de règles de jeu encore à confirmer. |

[Classement (26)](#fam1) · [Donjons (29)](#fam2) · [Progression (24)](#fam3) · [Difficulté (10)](#fam4) · [Coopération (23)](#fam5) · [Lobbies (12)](#fam6) · [Combat (22)](#fam7) · [Bestiaire (20)](#fam8) · [Actions et compétences (20)](#fam9) · [Dégâts et survie (26)](#fam10) · [Soins et soutien (14)](#fam11) · [Exploration (25)](#fam12) · [Butin et collection (17)](#fam13) · [Équipement et objets (19)](#fam14) · [Économie (13)](#fam15) · [Compte (14)](#fam16) · [Clans (8)](#fam17) · [Succès (8)](#fam18)

Les flèches indiquent le sens du tri, ↓ du plus grand au plus petit et ↑ du temps le plus court au plus long. Les classements proposés sont à valider.

<a id="fam1"></a>
### 1. Classement

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Score publié | `score` | P0 | Existant | Par défaut, XP + 50 × victoires + 5 × boss + 2 × mini-boss. Lire les coefficients de la publication. | Actuel ↓ |
| XP cumulée | `total-xp` | P0 | Existant | Plus grand cumul persisté après crédit. Ne jamais additionner les cumuls. | Actuel ↓ |
| Niveau du héros | `level` | P0 | Existant | Calculé sur l’XP cumulée. Le niveau 1 démarre à zéro XP. | Actuel ↓ |
| Taux de victoire | `win-rate` | P0 | Existant | Donjons gagnés / parties terminées, abandons inclus. API à 0 si aucune partie. Afficher aussi le nombre de parties. | Actuel ↓ |
| Dernière activité projetée | `last-activity` | P0 | Existant | Maximum des dates de HeroCreated, XpAwarded et LevelUp reçus. Une défaite sans gain peut ne rien changer. | Actuel ↓ |
| Rang général | `rank` | P0 | Existant | Position par score décroissant, puis identifiant de héros croissant. Sans XP ni score positif, héros non classé. | — |
| Rang dans la classe | `class_rank` | P0 | Existant | Recalcul sur les seuls héros de la classe avant pagination. La recherche par nom conserve le rang. | — |
| Population classée | `ranked_heroes` | P0 | Existant | Nombre de héros admissibles dans le périmètre avant recherche. Utile à côté du rang personnel. | — |
| Part des héros dépassés | `share_outranked` | P0 | Calculable | 100 × (effectif − rang) / (effectif − 1). Indisponible pour moins de deux héros. | — |
| Points pour dépasser le précédent | `points_to_next` | P1 | Calculable | Score du précédent − score du héros + 1. Classement par score uniquement, vide au premier rang. | — |
| Points pour entrer dans le top 50 | `points_to_top_50` | P1 | Calculable | Hors top, score du 50e − score personnel + 1 pour garantir le dépassement. Zéro si déjà dedans. | — |
| Points par composante | `score_breakdown` | P1 | Calculable | Pour chaque composante, valeur brute × coefficient publié. Vérifier la somme et signaler les sources absentes. | — |
| Score moyen par partie terminée | `score_per_run` | P1 | Calculable | Somme des points rattachés aux parties closes / nombre de ces parties, même barème partout. | — |
| Score de la semaine ou saison | `period_score` | P0 | Calculable | Rejouer les composantes de la période selon leur date métier et le barème retenu. Ne pas soustraire des scores de versions différentes. | Proposé ↓ |
| XP de la semaine ou saison | `period_xp` | P0 | Calculable | Somme des montants crédités dans la fenêtre, sans l’XP détenue avant son début. | Proposé ↓ |
| Victoires de la semaine ou saison | `period_wins` | P0 | Calculable | Victoires personnelles dont la clôture tombe dans la fenêtre. | Proposé ↓ |
| Parties de la semaine ou saison | `period_runs` | P0 | Calculable | Nombre de parties terminées dans la fenêtre, même règle que games_completed. | — |
| Taux de victoire de la période | `period_win_rate` | P1 | Calculable | Victoires de la période / parties terminées de la période. Afficher l’effectif. | Proposé ↓ |
| Variation de rang | `rank_delta` | P1 | À collecter | Rang précédent − rang actuel à périmètre et tri identiques. Conserver les publications de référence, distinguer les nouveaux entrants. | — |
| Meilleur rang atteint | `best_rank` | P1 | À collecter | Minimum du rang sur les publications éligibles, avec date et population. Séparer chaque classe et période. | — |
| Meilleur rang de classe | `best_class_rank` | P1 | À collecter | Minimum du rang dans sa classe sur les publications de référence. | — |
| Fins de saison dans le top 50 | `top_50_finishes` | P1 | À collecter | Nombre de saisons distinctes terminées aux rangs 1 à 50. Exiger une clôture officielle. | — |
| Podiums de fin de saison | `podium_finishes` | P1 | À collecter | Nombre de clôtures aux rangs 1 à 3, avec un seuil de population à fixer. | — |
| Saisons remportées | `seasons_won` | P2 | À collecter | Nombre de saisons terminées en première position du classement officiel. | — |
| Jours dans le top 50 | `top_50_days` | P2 | À collecter | Un relevé par jour UTC, sans dépendre de la fréquence de consolidation. | — |
| Meilleure remontée sur une semaine | `best_rank_gain` | P2 | À collecter | Maximum du gain de places entre deux relevés hebdomadaires comparables. | — |

<a id="fam2"></a>
### 2. Donjons

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Donjons démarrés | `dungeons_started` | P0 | Existant | Une participation au départ, même si le run reste ouvert. Utiliser cette clé pour les parties lancées. | — |
| Parties terminées | `games_completed` | P0 | Existant | Chaque héros au départ compte à la clôture, même après un départ individuel. Défaites et abandons inclus dans la projection actuelle. | — |
| Donjons gagnés | `dungeons_completed` | P0 | Existant | Victoire du donjon et héros dans la liste des vainqueurs. La clé historique signifie gagné. | Actuel ↓ |
| Défaites personnelles | `runs_lost` | P0 | Calculable | Héros initial sans victoire personnelle, hors abandon collectif. Inclut actuellement les sortants et les KO. Préserver séparément le motif. | — |
| Donjons abandonnés | `runs_abandoned` | P0 | Calculable | Clôtures du donjon avec abandoned. Un départ individuel, une sortie de lobby ou une déconnexion ne suffit pas. | — |
| Dernier étage du groupe | `final_floor` | P0 | Existant | Numéro final à la clôture dans l’historique, à partir de 1. Peut dépasser l’étage atteint vivant. | — |
| Étage final maximal du groupe | `deepest_floor` | P0 | Existant | Maximum des étages finaux sur les parties terminées du héros. | — |
| Date de fin de partie | `run_ended_at` | P0 | Existant | Heure métier du résultat terminal affiché dans l’historique. | — |
| Dernière partie terminée | `last_run_at` | P0 | Calculable | Dernière clôture du héros, même sans XP. À distinguer du tri last-activity. | — |
| Taux de défaite | `loss_rate` | P0 | Calculable | Défaites personnelles / parties terminées. | — |
| Taux d’abandon | `abandonment_rate` | P0 | Calculable | Abandons / parties terminées. À conserver sur le profil personnel. | — |
| Taux de victoire hors abandons | `decided_win_rate` | P1 | Calculable | Victoires / (victoires + défaites). Indicateur complémentaire, sensible aux abandons volontaires. | — |
| Départs sans clôture observée | `runs_awaiting_result` | P1 | Calculable | Départs sans résultat apparié. Peut révéler un message retardé, ne prouve pas une partie en cours. | — |
| Première entrée en donjon | `first_run_at` | P1 | Calculable | Premier départ confirmé du héros. Peut être postérieur à sa création. | — |
| Dernière victoire | `last_win_at` | P1 | Calculable | Date de la dernière victoire personnelle en donjon. | — |
| Date de première victoire | `first_win_at` | P1 | Calculable | Première date de victoire personnelle connue. | — |
| Essais avant la première victoire incluse | `attempts_to_first_win` | P1 | Calculable | Nombre de parties closes jusqu’à la première victoire incluse. Vide tant qu’elle manque. | — |
| Série de victoires en cours | `current_win_streak` | P1 | Calculable | Victoires consécutives depuis la dernière défaite ou le dernier abandon. Ordonner par fin, puis identifiant stable. | — |
| Record de victoires consécutives | `best_win_streak` | P0 | Calculable | Plus longue suite de victoires personnelles. Une défaite ou un abandon interrompt la série. | Proposé ↓ |
| Victoires après une défaite | `recovery_wins` | P1 | Calculable | Nombre de paires consécutives défaite puis victoire, sans intercaler un abandon. | — |
| Forme sur dix parties | `last_ten_win_rate` | P1 | Calculable | Victoires parmi les dix dernières parties closes / nombre réellement observé, plafonné à dix. | — |
| Record de victoires en un jour | `wins_per_day_best` | P1 | Calculable | Maximum de victoires par jour UTC. | — |
| Étage final moyen | `avg_final_floor` | P1 | Calculable | Moyenne des étages finaux des parties closes, à ventiler par issue. | — |
| Durée écoulée du donjon | `run_duration` | P1 | Calculable | Heure de fin − heure de départ serveur du même run et de la même session. Écarter les durées négatives ou incomplètes. | — |
| Temps cumulé en donjon | `total_run_time` | P1 | Calculable | Somme des durées valides. Inclut les pauses, ce n’est pas du temps actif. | — |
| Durée médiane des victoires | `median_win_time` | P1 | Calculable | Médiane des durées des donjons gagnés avec début et fin connus. | — |
| Victoire la plus rapide | `fastest_win` | P1 | Calculable | Durée minimale valide d’une victoire. Comparer à difficulté, taille de groupe et version de génération identiques une fois ces données disponibles. | Proposé ↑ |
| Partie la plus longue | `longest_run` | P1 | Calculable | Durée maximale valide sur une partie close. Usage personnel uniquement. | — |
| Temps de jeu actif | `active_run_time` | P2 | À collecter | Temps serveur en activité, hors pauses et attente selon une règle à fixer. Ne pas l’inférer de la simple durée. | — |

<a id="fam3"></a>
### 3. Progression

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| XP acquise dans le niveau | `xp_into_level` | P0 | Existant | Cumul moins seuil d’entrée dans le niveau courant. | — |
| Coût du niveau suivant | `xp_for_next_level` | P0 | Existant | 100 × niveau × (niveau + 9). Coût entier du passage, distinct du reste à gagner. | — |
| XP manquante | `xp_remaining` | P0 | Calculable | Coût du passage moins XP acquise dans le niveau. | — |
| Progression vers le prochain niveau | `level_progress` | P1 | Calculable | XP dans le niveau / coût du passage. | — |
| Dernier gain de combat | `last_combat_xp` | P0 | Existant | Montant du dernier crédit de combat au registre. Vide sans crédit. | — |
| XP par donjon | `run_xp` | P0 | Existant | Somme des crédits de combat pour le héros, la session et le run, quelle que soit l’issue. | — |
| Record d’XP en une partie | `best_run_xp` | P0 | Calculable | Maximum des gains sur une partie terminée. Exiger un historique complet pour les records compétitifs. | Proposé ↓ |
| XP moyenne par partie | `avg_run_xp` | P1 | Calculable | XP des parties terminées / nombre de ces parties. Inclure les zéros connus. | — |
| Plus gros gain en un combat | `best_combat_xp` | P1 | Calculable | Maximum des montants individuels crédités pour un combat. | — |
| XP moyenne par combat crédité | `avg_combat_xp` | P1 | Calculable | Montants de combat / nombre de crédits de combat distincts. | — |
| Combats avec crédit d’XP | `rewarded_combats` | P1 | Calculable | Nombre de combat_id distincts avec gain pour ce héros. Ce compteur exclut les combats non récompensés. | — |
| XP conservée après défaite | `xp_on_losses` | P1 | Calculable | Somme des crédits des runs terminés par une défaite personnelle. | — |
| XP conservée après abandon | `xp_on_abandonment` | P1 | Calculable | Somme des crédits acquis dans les runs abandonnés. | — |
| XP par heure écoulée en donjon | `xp_per_hour` | P1 | Calculable | XP des runs clos avec durée valide / total de leurs heures. Écarter les durées nulles. | — |
| Record d’XP sur un jour | `best_day_xp` | P1 | Calculable | Plus grande somme de crédits par jour UTC. | — |
| Niveaux gagnés | `levels_gained` | P1 | Calculable | Somme de nouveau niveau − ancien niveau sur les passages uniques, même si un crédit franchit plusieurs paliers. | — |
| Niveaux gagnés en un crédit | `max_levels_per_award` | P1 | Calculable | Maximum du saut de niveaux pour un xp_award_id. | — |
| Niveaux gagnés en une partie | `max_levels_per_run` | P1 | Calculable | Maximum par run de la somme des sauts de niveaux du héros. | — |
| Date d’atteinte d’un niveau | `level_reached_at` | P1 | Calculable | Premier crédit atteignant ou dépassant le niveau cible, y compris les niveaux sautés. | — |
| Date réelle de création du héros | `hero_created_at` | P1 | À raccorder | Date CreatedAt de Player. Le premier événement vu dans Leaderboard est seulement une approximation. | — |
| Temps écoulé avant la première victoire | `time_to_first_win` | P1 | Calculable | Première victoire moins premier départ. Inclut les jours sans jeu. | — |
| Jours de jeu distincts | `active_days` | P1 | Calculable | Jours UTC avec au moins un départ, résultat ou crédit de combat. Ignorer les simples connexions. | — |
| Jours consécutifs de jeu | `active_day_streak` | P1 | Calculable | Longueur de la suite la plus récente de jours actifs, jusqu’à aujourd’hui ou hier. | — |
| Record de jours consécutifs | `best_active_day_streak` | P1 | Calculable | Plus longue séquence de dates actives sans trou. | — |

<a id="fam4"></a>
### 4. Difficulté

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Niveau de donjon personnel | `dungeon_level` | P0 | À raccorder | Progression persistée du héros dans Player, indépendante du niveau d’XP et du NG+ du compte. | — |
| Difficulté jouée | `run_difficulty` | P0 | À raccorder | Niveau figé pour le groupe au départ. Le transmettre avec le départ, y compris pour un run sans aucun combat. | — |
| Plus grande difficulté vaincue | `highest_difficulty_won` | P0 | À raccorder | Maximum de la difficulté jouée sur les victoires personnelles. Conserver le run justificatif. | Proposé ↓ |
| Plus grande difficulté tentée | `highest_difficulty_played` | P1 | À raccorder | Maximum du niveau figé des runs démarrés. | — |
| Victoires par difficulté | `difficulty_wins` | P1 | À raccorder | Compter les victoires personnelles à chaque niveau de donjon joué. | — |
| Réussite par difficulté | `difficulty_win_rate` | P1 | À raccorder | Victoires / parties terminées au même niveau de donjon joué. | — |
| Victoires en difficulté supérieure | `above_level_wins` | P1 | À raccorder | Victoires où la difficulté jouée dépasse le niveau personnel au départ. | — |
| Plus grand écart surmonté | `max_difficulty_gap_won` | P1 | À raccorder | Maximum positif de difficulté jouée − niveau personnel au départ sur les victoires. | — |
| Difficultés vaincues au premier essai | `first_try_difficulties` | P1 | À raccorder | Nombre de difficultés distinctes dont le premier résultat personnel est une victoire. | — |
| Niveaux de donjon gagnés | `difficulty_levels_gained` | P1 | À raccorder | Somme des hausses personnelles enregistrées par Player à la clôture, une par victoire éligible. | — |

<a id="fam5"></a>
### 5. Coopération

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Départs en solo | `runs_solo` | P0 | Existant | Un seul héros au départ. Hors score. | — |
| Départs en groupe | `runs_in_party` | P0 | Existant | Au moins deux héros au départ, même si un seul termine. Hors score. | — |
| Taille initiale du groupe | `party_size` | P0 | Existant | Nombre de héros au départ du run. Marquer les anciens départs manquants comme inconnus pour les comparaisons. | — |
| Parties solo terminées | `solo_completed` | P0 | Calculable | Clôtures associées à un départ solo connu. | — |
| Parties de groupe terminées | `party_completed` | P0 | Calculable | Clôtures associées à un départ en groupe connu. | — |
| Victoires solo | `solo_wins` | P0 | Calculable | Victoires personnelles après un départ en solo. | Proposé ↓ |
| Victoires en groupe | `party_wins` | P0 | Calculable | Victoires personnelles après un départ en groupe. | Proposé ↓ |
| Taux de victoire solo | `solo_win_rate` | P0 | Calculable | Victoires solo / parties solo terminées, abandon compris. | — |
| Taux de victoire en groupe | `party_win_rate` | P0 | Calculable | Victoires en groupe / parties de groupe terminées, abandon compris. | — |
| Victoires par taille de groupe | `wins_by_party_size` | P1 | Calculable | Ventiler les victoires par effectif au départ, notamment duo, trio et quatuor. | — |
| XP en solo | `solo_xp` | P1 | Calculable | Crédits réels rattachés à un départ solo. | — |
| XP en groupe | `party_xp` | P1 | Calculable | Crédits finaux rattachés à un départ en groupe. La réduction de groupe est déjà appliquée. | — |
| Coéquipiers différents | `distinct_teammates` | P1 | Calculable | Autres hero_id distincts rencontrés dans le groupe initial. Aucun nom privé dans le résultat. | — |
| Coéquipiers différents avec une victoire | `winning_teammates` | P1 | Calculable | Autres héros ayant gagné le même run que le héros, dédupliqués sur toute la période. | — |
| Victoires avec un même allié | `wins_with_same_teammate` | P1 | Calculable | Maximum de victoires communes par paire de héros distincts. | — |
| Victoires sans perte dans le groupe | `full_party_wins` | P1 | Calculable | Victoire à deux ou plus avec égalité exacte entre groupe initial et vainqueurs. | — |
| Victoires en dernier survivant | `last_survivor_wins` | P1 | À raccorder | Groupe initial de deux héros ou plus. Seul vainqueur, tous les autres confirmés KO à la fin, sans départ individuel. Suspendre si la preuve est incomplète. | — |
| Victoires du groupe sans le héros | `team_won_without_hero` | P1 | Calculable | Groupe victorieux mais héros initial absent des vainqueurs. Inclut KO et sorties individuelles, sans déduire le motif. | — |
| Victoires avec les trois classes | `mixed_class_wins` | P1 | À raccorder | Guerrier, mage et chaman identifiés dans le groupe au départ. Figer les classes dans l’historique. | — |
| Victoires avec une classe unique | `same_class_wins` | P2 | À raccorder | Groupe d’au moins deux héros de la même classe au départ, avec victoire personnelle. | — |
| Record de victoires solo consécutives | `best_solo_streak` | P1 | Calculable | Même règle que la série générale sur la seule suite des résultats solo. | — |
| Record de victoires de groupe consécutives | `best_party_streak` | P1 | Calculable | Même règle sur les parties commencées à plusieurs, selon l’issue personnelle. | — |
| Victoires comme créateur du lobby | `hosted_wins` | P1 | Calculable | Même héros à la création du lobby et à la victoire. Un transfert de propriété ou un changement de héros ne transfère pas ce crédit. | — |

<a id="fam6"></a>
### 6. Lobbies

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Entrées en lobby | `lobbies_joined` | P0 | Existant | Compter les entrées confirmées, y compris celle du créateur et les nouvelles entrées légitimes. | — |
| Lobbies créés | `lobbies_created` | P1 | Calculable | Entrées dont is_creator vaut vrai. | — |
| Entrées comme invité | `lobbies_as_guest` | P1 | Calculable | Entrées dont is_creator vaut faux. | — |
| Lobbies différents | `distinct_lobbies` | P1 | Calculable | Nombre de game_session_id distincts rejoints. | — |
| Retours dans un lobby | `lobby_rejoins` | P2 | Calculable | Retour confirmé du même héros dans la même session après une sortie, avant le démarrage du donjon. Ignorer les doublons. | — |
| Sorties de lobby | `lobby_departures` | P2 | À raccorder | Sortie confirmée en phase lobby par motif. ParticipantLeft couvre aussi des départs en partie. Exclure les phases inconnues et suivre leur nombre. | — |
| Lobbies ayant mené à une partie | `lobby_start_rate` | P2 | À collecter | Sessions distinctes démarrées avec ce héros / sessions rejointes, sur une cohorte de sessions closes. | — |
| Temps en lobby avant départ | `lobby_wait_time` | P2 | Calculable | Début du run moins dernière entrée valide du joueur dans la session. Attribuer la durée au héros au départ, même après un changement. | — |
| Position relative pour le matchmaking | `matchmaking_percentile` | P1 | Existant | Player arrondit 100 × (rang − 1) / (effectif − 1). Premier ou seul classé à 0, dernier ou non classé à 100. Usage interne. | — |
| Attente en recherche de groupe | `matchmaking_wait` | P2 | À raccorder | Durée entre mise en file et formation du groupe. Suivre séparément les recherches expirées. | — |
| Parties issues du matchmaking | `matchmaking_runs` | P2 | À raccorder | Départs avec une session formée automatiquement, sur indication de Player. | — |
| Victoires issues du matchmaking | `matchmaking_wins` | P2 | À raccorder | Victoires personnelles dans les sessions formées automatiquement. | — |

<a id="fam7"></a>
### 7. Combat

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Combats disputés | `combats_fought` | P0 | À raccorder | Combats résolus distincts avec le héros parmi les combattants. Compter aussi ceux où il tombe. | — |
| Combats gagnés | `combats_won` | P0 | À raccorder | Victoire acceptée avec héros combattant encore debout et éligible. Un crédit d’XP n’est pas une preuve exhaustive. | Proposé ↓ |
| Combats perdus personnellement | `combats_lost` | P0 | À raccorder | Défaite collective ou héros mis KO dans un combat gagné par le groupe. Compter le combat une seule fois. | — |
| Taux de victoire en combat | `combat_win_rate` | P0 | À raccorder | Combats gagnés personnellement / combats disputés et résolus. | — |
| Mises KO subies | `knockouts` | P0 | À raccorder | Combats où le héros passe à KO. Ignorer les présences ultérieures comme fantôme et les états historiques inconnus. | — |
| Étage du KO | `knockout_floor` | P1 | À raccorder | Étage du combat où le héros est tombé, distinct du dernier étage atteint par le groupe. | — |
| Fréquence des KO | `knockout_rate` | P1 | À raccorder | Combats avec KO / combats résolus avec état final connu. | — |
| Combats gagnés par étage | `combat_wins_by_floor` | P1 | À raccorder | Victoires ventilées par étage de rencontre, en numérotation publique à partir de 1. | — |
| Record de combats en une partie | `max_combats_in_run` | P1 | À raccorder | Maximum des combats distincts disputés par le héros dans un run clos. | — |
| Record de combats gagnés de suite | `best_combat_streak` | P1 | À raccorder | Plus longue suite de combats gagnés, interrompue par une défaite personnelle, y compris un KO. | — |
| Victoires de combat après son KO | `combat_team_only_wins` | P1 | À raccorder | Combats gagnés par le groupe durant lesquels le héros tombe. Hors score. | — |
| Temps passé en combat | `combat_time` | P1 | Contrat prévu | Somme des durées de combat valides, de started_at à ended_at. Utiliser une seule confirmation par combat. | — |
| Durée moyenne d’un combat | `avg_combat_time` | P1 | Contrat prévu | Durée totale / nombre de combats avec début et fin valides. | — |
| Tours de combat cumulés | `combat_turns` | P1 | Contrat prévu | Somme de turn_count par combat disputé. Ne mesure pas les tours personnels. | — |
| Tours moyens pour gagner | `avg_turns_to_win` | P1 | Contrat prévu | Somme des tours des combats gagnés / nombre de victoires avec compteur connu. | — |
| Victoire en un minimum de tours | `fewest_turns_win` | P1 | Contrat prévu | Minimum des tours sur les victoires acceptées, par type de rencontre. Un zéro confirmé peut être valide. | — |
| Combats gagnés sans perte de PV | `flawless_combat_wins` | P1 | À raccorder | Victoire personnelle avec zéro PV perdus pendant tout le combat. Une barre pleine à la fin ne suffit pas. | — |
| Victoires à très peu de PV | `low_hp_wins` | P1 | À raccorder | Victoires terminées vivant à 10 % des PV maximum ou moins. Seuil proposé. | — |
| Victoires à 1 PV | `one_hp_wins` | P1 | À raccorder | PV finaux exactement égaux à 1 lors d’une victoire personnelle. | — |
| Combats gagnés sans objet | `no_item_combat_wins` | P1 | À raccorder | Victoire et journal complet sans utilisation d’objet par le héros. | — |
| Combats gagnés sans compétence | `no_skill_combat_wins` | P1 | À raccorder | Victoire sans compétence utilisée avec au moins une attaque de base du héros. | — |
| Combats gagnés sans expiration de tour | `no_timeout_wins` | P1 | À raccorder | Au moins un tour personnel joué et aucun délai expiré pour le héros dans le combat gagné. | — |

<a id="fam8"></a>
### 8. Bestiaire

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Boss vaincus | `bosses_killed` | P0 | Contrat prévu | Instances de rang Boss vaincues dans le résultat confirmé, crédit collectif aux héros éligibles. Ajouter leur état final avant activation. | Proposé ↓ |
| Mini-boss vaincus | `secondary_bosses_killed` | P0 | Contrat prévu | Même règle sur le rang MiniBoss. Confirmer la correspondance avec SubBoss dans Combat. | Proposé ↓ |
| Monstres vaincus en équipe | `monsters_defeated` | P0 | Contrat prévu | Tous rangs, une instance vaincue par combat et héros éligible. Inclut les deux compteurs de boss. | Proposé ↓ |
| Monstres ordinaires vaincus | `normal_monsters_defeated` | P1 | Contrat prévu | Instances de rang normal uniquement, sur résultat confirmé. | — |
| Espèces différentes vaincues | `monster_types_defeated` | P1 | Contrat prévu | Nombre de monster_type_id distincts vaincus. | — |
| Victoires par espèce | `monster_kills_by_type` | P1 | Contrat prévu | Instances vaincues par type stable de monstre. | — |
| Plus haut niveau de monstre vaincu | `highest_monster_level` | P1 | Contrat prévu | Maximum du niveau instantané des monstres vaincus. | — |
| Plus grand groupe d’ennemis vaincu | `largest_pack_defeated` | P1 | Contrat prévu | Maximum d’instances vaincues dans un même combat gagné. | — |
| Combats contre un boss | `boss_fights` | P1 | Contrat prévu | Combats confirmés comportant au moins un boss, quelle que soit l’issue. | — |
| Réussite contre les boss | `boss_win_rate` | P1 | Contrat prévu | Combats de boss gagnés personnellement / combats de boss disputés. Compter des combats, jamais des instances. | — |
| Boss différents vaincus | `distinct_bosses` | P1 | Contrat prévu | Types distincts de boss vaincus, indépendamment des niveaux et des instances. | — |
| Boss vaincu le plus vite | `fastest_boss` | P1 | Contrat prévu | Durée minimale d’un combat de boss gagné, comparée par type, difficulté et taille de groupe. Tri croissant. | Proposé ↑ |
| Record de boss en un donjon | `max_bosses_per_run` | P1 | Contrat prévu | Maximum des instances de boss vaincues par le héros dans une même partie. | — |
| Boss final vaincu | `final_boss_wins` | P1 | À raccorder | État final du héros et identité du gardien du dernier étage confirmés par Dungeon et Combat. | — |
| Gardiens d’étage vaincus | `floor_guardians_defeated` | P1 | À raccorder | Rencontres de gardien gagnées par étage, indépendamment du rang technique de chaque monstre. | — |
| Coups de grâce | `killing_blows` | P1 | À raccorder | Événements de KO sur monstre dont le héros est l’auteur, un seul par instance. Distinct du crédit d’équipe. | — |
| Coups de grâce contre un boss | `boss_killing_blows` | P1 | À raccorder | Coups de grâce où la cible a le rang Boss. | — |
| Assistances offensives | `assists` | P1 | À raccorder | Monstres vaincus auxquels le héros a infligé des dégâts sans donner le dernier coup. Une assistance par cible. | — |
| Record de cibles éliminées en une action | `max_kills_one_action` | P1 | À raccorder | Nombre maximal de monstres mis KO par le même héros sur une action résolue. | — |
| Complétion du bestiaire | `bestiary_completion` | P2 | À collecter | Types vaincus / types accessibles dans une version publiée du bestiaire. Préserver les versions. | — |

<a id="fam9"></a>
### 9. Actions et compétences

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Actions réalisées | `actions_performed` | P1 | À raccorder | Une commande légale exécutée, y compris passe volontaire. Exclure les refus, effets secondaires et expirations automatiques. | — |
| Tours personnels | `hero_turns` | P1 | À raccorder | Débuts de tour du héros, même en cas d’expiration. | — |
| Attaques de base | `basic_attacks` | P1 | À raccorder | Commandes Attack exécutées, y compris quand la cible esquive. | — |
| Actions de défense | `defend_actions` | P1 | À raccorder | Commandes Defend explicites. Une compétence défensive reste une compétence. | — |
| Tours passés volontairement | `passes` | P1 | À raccorder | Actions Pass volontaires. Ne pas additionner une passe générée par expiration. | — |
| Tours expirés | `timed_out_turns` | P1 | À raccorder | Tours clôturés par dépassement du délai serveur. Usage privé. | — |
| Taux d’expiration | `timeout_rate` | P1 | À raccorder | Tours expirés / tours personnels arrivés à leur terme. | — |
| Compétences lancées | `skills_used` | P1 | Contrat prévu | Une exécution par combat et commande, quel que soit le nombre de cibles. | — |
| Utilisations par compétence | `skill_uses_by_id` | P1 | Contrat prévu | Compter les exécutions par skill_id, y compris les compétences gratuites. | — |
| Compétences différentes utilisées | `distinct_skills_used` | P1 | Contrat prévu | Nombre de skill_id distincts exécutés. | — |
| Mana dépensé | `mana_spent` | P1 | Contrat prévu | Somme des coûts effectivement payés, y compris en cas d’esquive. | — |
| Record de mana dépensé | `max_mana_per_combat` | P1 | Contrat prévu | Maximum du mana consommé durant un combat. | — |
| Cibles affectées par une compétence | `skill_targets_applied` | P1 | Contrat prévu | Résolutions Applied par cible. Les soins et effets personnels peuvent être inclus. | — |
| Cibles ayant esquivé une compétence | `skill_targets_dodged` | P1 | Contrat prévu | Résolutions Dodged par cible et commande. | — |
| Record de cibles affectées à la fois | `max_skill_targets` | P1 | Contrat prévu | Cibles distinctes touchées par une même exécution de compétence. | — |
| Compétences offensives utilisées | `offensive_skills` | P1 | À raccorder | Exécutions offensives selon la définition de compétence au moment du combat. | — |
| Compétences de soutien utilisées | `support_skills` | P1 | À raccorder | Exécutions de soin ou de protection, séparées des consommables. | — |
| Attaques de zone lancées | `aoe_casts` | P1 | À raccorder | Actions visant tous les ennemis, même si un seul était présent. | — |
| Compétences différentes en un run | `max_distinct_skills_run` | P1 | À raccorder | Maximum de compétences distinctes exécutées par le héros dans une même partie. | — |
| Temps de décision médian | `turn_response_time` | P2 | À collecter | Médiane entre le début d’un tour jouable et la commande reçue, hors tours automatiques. Exige deux horodatages serveur. | — |

<a id="fam10"></a>
### 10. Dégâts et survie

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Dégâts infligés | `damage_dealt` | P1 | À raccorder | PV réellement retirés aux ennemis par le héros, après défense et plafonnement aux PV restants. | Proposé ↓ |
| Dégâts reçus | `damage_taken` | P1 | À raccorder | PV réellement perdus par le héros, sans soustraire les soins. | — |
| Plus gros coup | `max_hit` | P1 | À raccorder | Maximum de dégâts effectifs sur une seule cible et une résolution. | Proposé ↓ |
| Dégâts maximum en une action | `max_action_damage` | P1 | À raccorder | Somme des dégâts sur toutes les cibles d’une action, puis maximum. | — |
| Record de dégâts en un combat | `max_combat_damage` | P1 | À raccorder | Maximum des dégâts cumulés par le héros dans un même combat. | — |
| Record de dégâts en une partie | `max_run_damage` | P1 | À raccorder | Maximum des dégâts cumulés en un donjon terminé. | — |
| Dégâts par tour personnel | `damage_per_turn` | P1 | À raccorder | Dégâts infligés / tours personnels résolus, tours passés inclus. | — |
| Dégâts moyens par combat | `damage_per_combat` | P1 | À raccorder | Dégâts infligés / combats disputés avec journal complet. | — |
| Dégâts contre les boss | `boss_damage` | P1 | À raccorder | Dégâts effectifs sur cibles de rang Boss, hors escortes. | — |
| Dégâts des attaques de base | `basic_attack_damage` | P1 | À raccorder | Dégâts rattachés aux actions Attack. | — |
| Dégâts des compétences | `skill_damage` | P1 | À raccorder | Dégâts effectifs par compétence offensive. | — |
| Dégâts par point de mana offensif | `damage_per_mana` | P1 | À raccorder | Dégâts des compétences offensives payantes / mana de ces compétences. | — |
| Tentatives de frappe | `hit_attempts` | P1 | À raccorder | Résolutions offensives contre des cibles ennemies, une par frappe et cible. | — |
| Frappes réussies | `hits_landed` | P1 | À raccorder | Résolutions offensives touchant la cible, indépendamment des cibles supplémentaires. | — |
| Précision offensive | `accuracy` | P1 | À raccorder | Frappes réussies / tentatives de frappe. Exclure soins et effets automatiques. | — |
| Coups critiques | `critical_hits` | P1 | À raccorder | Frappes infligeant des dégâts marquées IsCritical. | — |
| Dégâts critiques cumulés | `critical_damage` | P1 | À raccorder | Somme des dégâts effectivement infligés par les frappes critiques. | — |
| Fréquence de critiques | `critical_rate` | P1 | À raccorder | Coups critiques / frappes réussies pouvant être critiques. | — |
| Record de critiques consécutifs | `best_critical_streak` | P1 | À raccorder | Plus longue suite sur frappes admissibles, interrompue par un échec ou un coup normal. | — |
| Esquives réalisées | `dodges` | P1 | À raccorder | Résolutions Missed avec le héros pour cible. | — |
| Taux d’esquive | `dodge_rate` | P1 | À raccorder | Esquives du héros / frappes esquivables le ciblant. | — |
| Record d’esquives consécutives | `best_dodge_streak` | P1 | À raccorder | Plus longue suite d’esquives sur les attaques visant le héros pendant un combat. | — |
| Coups encaissés en défense | `defended_hits` | P1 | À raccorder | Frappes reçues pendant l’état de défense. | — |
| Dégâts évités grâce à la défense | `damage_prevented` | P2 | À collecter | Écart entre dégâts avant et après défense à contexte égal. Publier les deux montants, sans simuler un nouveau tirage. | — |
| Plus gros coup survécu | `max_survived_hit` | P1 | À raccorder | Dégâts reçus en une frappe laissant au moins 1 PV. | — |
| Plus bas pourcentage de PV en victoire | `min_hp_win_ratio` | P1 | À raccorder | Minimum de PV / PV max strictement positif pendant un combat gagné par le héros. | — |

<a id="fam11"></a>
### 11. Soins et soutien

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Soins effectifs prodigués | `healing_done` | P1 | À raccorder | PV réellement restaurés par le héros, sur lui-même et sur ses alliés. Distinguer compétence et objet. | — |
| Soins aux alliés | `ally_healing` | P1 | À raccorder | PV restaurés à un autre héros par le lanceur. Exclure les soins personnels. | Proposé ↓ |
| Soins personnels | `self_healing` | P1 | À raccorder | PV récupérés grâce à ses propres actions ou effets attribués. | — |
| Soins reçus | `healing_received` | P1 | À raccorder | PV récupérés par le héros toutes sources confondues. | — |
| Plus grand soin | `max_heal` | P1 | À raccorder | Maximum de PV rendus à une cible en une résolution. | — |
| Record de soins aux alliés en combat | `max_ally_healing_combat` | P1 | À raccorder | Maximum de PV rendus à d’autres héros dans un seul combat. | — |
| Alliés différents soignés | `allies_healed` | P1 | À raccorder | Nombre d’autres héros distincts ayant reçu au moins un soin positif. | — |
| Soins d’urgence | `emergency_heals` | P1 | À raccorder | Soins positifs à un allié à 20 % de PV ou moins avant le soin. Seuil proposé. | — |
| Mana restauré | `mana_restored` | P1 | À raccorder | Points de mana réellement récupérés, plafonnés au manque. | — |
| Rendement du mana de soin | `healing_per_mana` | P1 | À raccorder | Soins effectifs des compétences payantes / coût en mana associé. | — |
| Victoires de soutien | `support_wins` | P1 | À raccorder | Combats de groupe gagnés avec au moins un soin positif sur un allié. | — |
| Soins excédentaires | `overhealing` | P2 | À collecter | Potentiel du soin moins PV réellement restaurés. Nécessite le montant théorique de chaque soin. | — |
| Bonus temporaires appliqués | `buffs_applied` | P2 | À raccorder | Effets positifs effectivement activés par type et bénéficiaire, hors simples tentatives. | — |
| Malus appliqués | `debuffs_applied` | P2 | Futur | À activer pour les effets négatifs attribuables au héros, par cible et par type. | — |

<a id="fam12"></a>
### 12. Exploration

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Changements d’étage | `floor_transitions` | P1 | Contrat prévu | Transitions validées identifiées par transition_id. Un retour légitime compte de nouveau. | — |
| Étages explorés vivant | `floors_visited` | P1 | À collecter | Couples run et étage atteints vivant, étage initial inclus. Ajouter le statut individuel. | — |
| Étage personnel le plus profond | `deepest_floor_alive` | P1 | À collecter | Plus grand numéro d’étage atteint avant le KO, départ inclus. | — |
| Salles découvertes | `rooms_explored` | P1 | À collecter | Première entrée physique du héros vivant dans chaque salle par run et étage. La carte partagée ne suffit pas. | — |
| Salles découvertes par type | `rooms_by_type` | P1 | À collecter | Ventiler les premières entrées entre départ, combat, trésor, vide, boss et secrète. | — |
| Salles au trésor trouvées | `treasure_rooms` | P1 | À collecter | Premières visites individuelles du type Treasure. | — |
| Salles secrètes trouvées | `secret_rooms` | P1 | À collecter | Premières visites de salles Secret générées. Une salle seulement révélée sur la carte ne compte pas. | — |
| Variantes secrètes découvertes | `secret_variants` | P2 | À collecter | Modèles de salles secrètes distincts effectivement visités. Utiliser un identifiant de modèle stable. | — |
| Record de salles découvertes | `max_rooms_run` | P1 | À collecter | Maximum de salles distinctes visitées au cours d’un même donjon. | — |
| Part des salles explorées | `exploration_rate` | P1 | À collecter | Salles distinctes visitées / salles accessibles générées dans le même périmètre. Préciser le traitement des salles secrètes. | — |
| Étages entièrement explorés | `full_floors` | P1 | À collecter | Étages où le héros a visité toutes les salles accessibles ordinaires avant de partir. | — |
| Victoires après exploration complète | `full_exploration_wins` | P1 | À collecter | Victoires où chaque étage a été entièrement exploré par ce héros. | — |
| Cases parcourues | `steps` | P1 | À collecter | Mouvements validés case par case, hors déplacements de fantôme, téléportations et commandes refusées. | — |
| Cases différentes parcourues | `unique_tiles` | P1 | À collecter | Cases distinctes par run et étage foulées par le héros vivant. | — |
| Part de retours sur ses pas | `backtrack_rate` | P2 | À collecter | Pas vers une case déjà visitée par ce héros / pas éligibles. | — |
| Victoire en un minimum de pas | `fewest_steps_win` | P1 | À collecter | Minimum de pas validés en solo par configuration comparable du donjon. Réserver aux cartes de taille comparable. | — |
| Rencontres déclenchées | `encounters_triggered` | P1 | À collecter | Rencontres dont ce héros est l’initiateur enregistré, même en présence d’autres combattants. | — |
| Rencontres par silhouette | `mob_encounters_by_kind` | P2 | À collecter | Contacts distincts avec zombie, mage, gobelin ou chauve-souris sur la carte. Ne pas les confondre avec les monstres du combat. | — |
| Coffres ouverts | `chests_opened` | P1 | À collecter | Ouvertures acceptées attribuées à l’ouvreur, une par run, étage et coffre. Le butin est compté séparément. | — |
| Record de coffres en une partie | `max_chests_run` | P1 | À collecter | Maximum des ouvertures personnelles sur une partie. | — |
| Victoires avec tous les coffres | `all_chests_wins` | P1 | À collecter | Victoires solo avec au moins un coffre généré et tous les coffres accessibles ouverts. | — |
| Victoires sans ouvrir de coffre | `chests_skipped_wins` | P1 | À collecter | Victoires solo avec coffre accessible et zéro ouverture prouvée. | — |
| Arrivées en tête à la porte | `gate_first` | P2 | À collecter | Premier héros vivant à la porte d’un étage en groupe. Une fois par transition. | — |
| Pièges déclenchés | `trap_hits` | P2 | Futur | À compter lorsque le jeu résoudra les effets des pièges avec auteur, case et occurrence. | — |
| Victoires sans déclencher de piège | `trapless_wins` | P2 | Futur | Au moins un piège actif et zéro déclenchement documenté sur tout le donjon gagné. | — |

<a id="fam13"></a>
### 13. Butin et collection

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Récompenses reçues | `rewards_earned` | P1 | Contrat prévu | Nombre de reward_id distincts attribués au héros. Ne pas compter chaque ligne du lot comme une récompense. | — |
| Objets obtenus | `items_received` | P1 | Contrat prévu | Somme des quantités créditées par ligne unique. Une pile passant de 5 à 8 apporte 3. Exclure les recharges de fioles. | — |
| Objets différents obtenus | `distinct_items` | P1 | Contrat prévu | Nombre de définitions d’objet distinctes reçues, même après consommation. | — |
| Récompenses par origine | `rewards_by_source` | P1 | Contrat prévu | Récompenses distinctes ventilées par origine contractuelle. Enrichir le contexte pour distinguer boss et ennemis ordinaires. | — |
| Coffres récupérés | `chest_claims` | P1 | À raccorder | Coffres dont le contenu a été effectivement réclamé par le héros. Distinguer une tentative sans place. | — |
| Butins de boss attribués | `boss_loot` | P1 | À raccorder | Lots issus d’un boss effectivement attribués au bénéficiaire, hors simple génération. | — |
| Butins d’ennemis ordinaires | `monster_loot` | P1 | À raccorder | Lots attribués de source Monster, hors boss et coffres. | — |
| Récompenses uniques de groupe | `unique_party_loot` | P1 | À raccorder | Lots de groupe à bénéficiaire unique effectivement reçus par ce héros. | — |
| Objets reçus par rareté | `loot_by_rarity` | P1 | À raccorder | Quantités par rareté au moment du gain, commune, peu commune, rare, épique, légendaire. | — |
| Objets rares ou mieux | `rare_or_better` | P1 | À raccorder | Somme des quantités rares, épiques et légendaires. | — |
| Objets épiques ou mieux | `epic_or_better` | P1 | À raccorder | Somme des quantités épiques et légendaires. | — |
| Objets légendaires reçus | `legendary_items` | P1 | À raccorder | Nombre d’unités légendaires attribuées via le jeu, hors transferts entre joueurs. | — |
| Légendaires différents obtenus | `distinct_legendaries` | P1 | À raccorder | Définitions distinctes d’objets légendaires reçus, même si plusieurs instances d’un type existent. | — |
| Objets obtenus par catégorie | `items_by_category` | P1 | À raccorder | Quantités par catégorie du catalogue, notamment armes, armures, anneaux, amulettes et potions. | — |
| Record d’objets en un donjon | `best_loot_run` | P1 | À raccorder | Maximum des unités de butin par run avec attribution complète. | — |
| Butins en attente faute de place | `loot_pending_capacity` | P2 | À raccorder | Lots persistés en attente de récupération pour capacité insuffisante. Usage privé. | — |
| Complétion de la collection | `item_collection_rate` | P2 | À collecter | Définitions obtenues / définitions accessibles à la classe sur une version du catalogue. | — |

<a id="fam14"></a>
### 14. Équipement et objets

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Objets équipés | `equipment_changes` | P1 | Contrat prévu | Équipements persistés incluant remplacement. Exclure les répétitions identiques et compter les retraits séparément. | — |
| Remplacements d’équipement | `equipment_replacements` | P1 | Contrat prévu | Changements sur un emplacement auparavant occupé par une autre instance. | — |
| Emplacements déjà utilisés | `slots_used` | P1 | Contrat prévu | Nombre d’emplacements distincts sur lesquels un équipement a été confirmé. | — |
| Objets déséquipés | `items_unequipped` | P1 | À raccorder | Retraits explicites persistés, hors remplacement déjà compté. | — |
| Équipements différents portés | `distinct_equipped_items` | P1 | À raccorder | Définitions d’équipement distinctes ayant réellement été portées. | — |
| Emplacements remplis simultanément | `full_loadout` | P1 | À raccorder | Maximum d’emplacements valides occupés au même instant selon la classe et les règles à deux mains. | — |
| Meilleure rareté équipée | `best_gear_rarity` | P1 | À raccorder | Rareté maximale réellement portée, ordonnée selon le catalogue. | — |
| Victoires par arme | `wins_by_weapon` | P1 | À raccorder | Victoires selon l’arme du héros figée au départ du run. | — |
| Victoires sans arme | `unarmed_wins` | P1 | À raccorder | Victoires sans arme sur toute la partie, uniquement si le jeu autorise cette configuration. | — |
| Consommables utilisés en combat | `consumables_used` | P1 | Contrat prévu | Somme des quantités effectivement appliquées en combat, dédupliquées par commande. | — |
| Objets consommés au total | `items_consumed` | P1 | À raccorder | Débits pour utilisation en combat ou exploration, charges de fiole incluses. Une unité par usage confirmé, hors recharge et répétition. | — |
| Consommables hors combat | `exploration_consumables` | P1 | À raccorder | Quantités consommées pendant l’exploration, hors inventaire de combat. | — |
| Potions de soin utilisées | `healing_potions` | P1 | À raccorder | Unités consommées ayant un effet RestoreHp ou RegenHp, une par unité même si plusieurs effets. | — |
| Potions de mana utilisées | `mana_potions` | P1 | À raccorder | Unités consommées restaurant le mana. | — |
| Potions de renforcement utilisées | `buff_potions` | P1 | À raccorder | Unités consommées augmentant attaque ou défense. | — |
| Consommation par objet | `consumables_by_item` | P1 | À raccorder | Quantité consommée par définition et contexte de jeu. | — |
| Donjons gagnés sans consommable | `no_consumable_wins` | P1 | À raccorder | Victoire avec couverture complète des deux contextes et zéro usage personnel, charges de fiole incluses. Une recharge seule est permise. | — |
| Donjons gagnés sans soin reçu | `no_heal_wins` | P1 | À raccorder | Aucun PV récupéré par le héros sur toutes les phases du run gagné. Inclure les alliés et la régénération. | — |
| Donjons gagnés sans dégât | `no_damage_wins` | P1 | À raccorder | Zéro PV perdus en combat et en exploration, du départ à la victoire, avec couverture complète. | — |

<a id="fam15"></a>
### 15. Économie

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Or gagné | `gold_earned` | P1 | Contrat prévu | Somme des crédits de jeu validés par gold_transaction_id et propriétaire du portefeuille. Exclure les transferts internes. | — |
| Or par origine | `gold_by_source` | P1 | Contrat prévu | Crédits de jeu ventilés par source, en distinguant compte et héros. | — |
| Solde disponible | `gold_balance` | P1 | À raccorder | Solde du portefeuille moins réservations actives si elles ne sont pas déjà déduites. Privé. | — |
| Or dépensé | `gold_spent` | P2 | À raccorder | Somme des débits définitifs de consommation ou d’achat, hors réservations annulées. | — |
| Plus gros gain d’or | `largest_gold_gain` | P2 | À raccorder | Maximum d’un crédit individuel d’origine ludique. | — |
| Record de richesse | `peak_gold_balance` | P2 | À raccorder | Maximum du solde après transaction, dans l’ordre du registre. | — |
| Achats finalisés | `purchases_made` | P2 | Futur | Transactions d’achat réglées avec transfert confirmé, hors annulations et réservations. | — |
| Ventes finalisées | `sales_completed` | P2 | Futur | Transactions du vendeur avec transfert et règlement définitifs. | — |
| Revenu des ventes | `sale_revenue` | P2 | Futur | Somme des crédits de vente nets des frais et remboursements effectifs. | — |
| Quantité d’objets vendus | `items_sold` | P2 | Futur | Unités transférées par ventes achevées. | — |
| Échanges finalisés | `trades_completed` | P2 | Futur | Échanges distincts intégralement exécutés, hors propositions et refus. | — |
| Partenaires d’échange distincts | `trading_partners` | P2 | Futur | Autres comptes impliqués dans au moins un échange finalisé. Compteur privé. | — |
| Frais du marché | `market_fees` | P2 | Futur | Somme des frais effectivement prélevés lorsque cette règle existe. | — |

<a id="fam16"></a>
### 16. Compte

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Sessions terminées du compte | `account_sessions` | P0 | Existant | Player compte uniquement les sessions au statut Completed du compte. games_completed inclut aussi défaites et abandons. | — |
| NG+ du compte | `account_ng_plus` | P0 | Existant | Valeur NewGamePlusLevel de Player. Ne pas la remplacer par un niveau de héros divisé par 30. | — |
| Événements du joueur | `account_actions` | P1 | Existant | Total des actions collectées au niveau joueur, une contribution par message, joueur et type. Usage de diagnostic. | — |
| Dernière action du joueur | `account_last_action` | P1 | Existant | Maximum des dates métier d’actions du compte, tous héros confondus. | — |
| Événements par type | `account_actions_by_type` | P1 | Existant | Nombre d’actions dédupliquées du joueur par type. Ne pas en faire un score de maîtrise. | — |
| Valeur cumulée par type | `account_value_by_type` | P1 | Existant | Somme par type de message, par exemple XP, mana ou quantités. Ne jamais additionner des unités différentes. | — |
| Niveau maximal du compte | `account_max_level` | P1 | Existant | Niveau le plus élevé des héros actifs dans le profil Player. Zéro si le compte n’a aucun héros. | — |
| Héros actifs du compte | `active_heroes` | P1 | Existant | Nombre de héros visibles dans la liste active de Player. | — |
| Classes jouées | `classes_played` | P1 | Calculable | Classes distinctes des héros actifs ayant démarré au moins une partie. | — |
| Classes victorieuses | `classes_with_win` | P1 | Calculable | Classes distinctes des héros actifs ayant gagné au moins un donjon. Pour un succès permanent, figer le fait à l’obtention. | — |
| Meilleur rang actuel du compte | `account_best_rank` | P1 | Calculable | Meilleur rang général parmi les héros actifs classés. | — |
| XP cumulée des héros actifs | `account_total_xp` | P1 | Calculable | Somme des totaux personnels des héros actifs. Peut diminuer après suppression. | — |
| Donjons gagnés par le compte | `account_won_runs` | P1 | Calculable | Runs distincts avec au moins un héros vainqueur de ce compte. | — |
| Joueurs différents rencontrés | `account_teammates` | P2 | Calculable | Comptes distincts coéquipiers dans les départs de groupe, en excluant son propre compte. Agrégat privé. | — |

<a id="fam17"></a>
### 17. Clans

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Héros actifs du clan | `clan_active_heroes` | P2 | Futur | Héros distincts ayant joué pour le clan dans la période. | — |
| Joueurs actifs du clan | `clan_active_players` | P2 | Futur | Comptes distincts ayant joué dans le clan, indépendamment du nombre de héros. | — |
| XP gagnée pour le clan | `clan_xp` | P2 | Futur | Crédits au moment de l’appartenance au clan, sans transférer l’historique à chaque changement. | — |
| Victoires de clan | `clan_wins` | P2 | Futur | Runs distincts gagnés avec au moins un vainqueur membre du clan à la clôture. Règle proposée. | — |
| Victoires en groupe de clan | `clan_full_party_wins` | P2 | Futur | Victoires en groupe dont tous les héros du départ appartiennent au clan. Compter une fois par run. | — |
| Boss vaincus par le clan | `clan_bosses` | P2 | Futur | Instances de boss distinctes avec au moins un membre crédité, une fois par clan. | — |
| XP par joueur actif du clan | `clan_xp_per_player` | P2 | Futur | XP de la période / comptes actifs de la période, avec seuil d’effectif à décider. | — |
| Rang du clan | `clan_rank` | P2 | Futur | Position dans un tableau indépendant, par XP de période ou autre barème à valider. | — |

<a id="fam18"></a>
### 18. Succès

| Indicateur | Clé | Lot | État | Définition | Tri |
| --- | --- | --- | --- | --- | --- |
| Succès débloqués | `achievements_unlocked` | P1 | À collecter | Identifiants de succès distincts définitivement obtenus, y compris les règles retirées. | — |
| Avancement vers un succès | `achievement_progress` | P1 | À collecter | Valeur observée et cible par succès. Pour un seuil croissant, afficher le rapport plafonné à 100 %. | — |
| Date de déblocage | `achievement_unlocked_at` | P1 | À collecter | Première attribution persistée par héros et succès, inchangée lors des recalculs. | — |
| Complétion des succès actifs | `achievement_completion` | P1 | À collecter | Succès actifs obtenus / succès actifs accessibles, anciens succès conservés à part. | — |
| Succès restant à obtenir | `achievements_remaining` | P1 | À collecter | Nombre de règles actives accessibles encore verrouillées. | — |
| Dernier succès obtenu | `latest_achievement` | P1 | À collecter | Dernière attribution et date, avec une clé stable pour les égalités. | — |
| Succès le plus rare obtenu | `rarest_achievement` | P2 | À collecter | Plus petite part de détenteurs parmi les héros éligibles d’une population explicitement définie. | — |
| Fréquence de déblocage | `achievement_unlock_rate` | P2 | À collecter | Héros éligibles détenteurs / héros éligibles sur la même version de règle. Usage d’équilibrage. | — |

<a id="succes"></a>
## 36 exemples de succès

Les tickets 363 à 366 prévoient des règles configurables par héros, évaluées à la fin de partie. Enregistrer une seule attribution par couple héros et succès, avec première date, version de règle, condition, libellé et preuve. Un changement de seuil ou le retrait de la règle préserve les succès acquis. Afficher la progression des objectifs verrouillés. Les seuils ci-dessous sont illustratifs, y compris les 10 000 XP de l’exemple Azure. La rétroactivité des nouvelles règles reste à décider.

| Succès proposé | Statistique | Seuil | Condition |
| --- | --- | --- | --- |
| Premiers pas | `dungeons_started` | ≥ 1 | Évaluer sur le premier départ confirmé. |
| Retour victorieux | `dungeons_completed` | ≥ 1 | Le héros doit être parmi les vainqueurs. |
| Vétéran | `games_completed` | ≥ 100 | Abandons inclus selon la définition actuelle. Préférer un objectif de victoires pour éviter les abus. |
| Expérience acquise | `total-xp` | ≥ 10 000 | Exemple Azure 364. Le passage de 9 800 à 10 100 suffit. |
| En pleine ascension | `level` | ≥ 10 | Accepter un gain qui saute directement au niveau 11. |
| Double progression | `max_levels_per_award` | ≥ 2 | Un seul crédit provoque le franchissement de deux niveaux. |
| Moisson d’XP | `best_run_xp` | ≥ 1 000 | Attendre la clôture et la consolidation des crédits du run. |
| Sur sa lancée | `best_win_streak` | ≥ 5 | Un abandon ou une défaite casse la série. Garder la meilleure série acquise. |
| Rebond | `recovery_wins` | ≥ 1 | Une victoire immédiatement après une défaite. |
| Solitaire | `solo_wins` | ≥ 10 | Taille initiale égale à un. |
| Ensemble | `party_wins` | ≥ 10 | Victoire personnelle dans un groupe de départ de deux héros ou plus. |
| Tout le monde rentre | `full_party_wins` | ≥ 1 | Tous les membres du groupe initial figurent parmi les vainqueurs. |
| Dernier debout | `last_survivor_wins` | ≥ 1 | Groupe initial de deux ou plus. Seul vainqueur, tous les autres KO confirmés, aucun départ. |
| Camarades de route | `winning_teammates` | ≥ 10 | Dix héros différents ont gagné avec le héros concerné. |
| Fidèles alliés | `wins_with_same_teammate` | ≥ 5 | Même paire de héros sur cinq victoires communes. |
| Chef d’expédition | `hosted_wins` | ≥ 3 | Le héros est créateur du lobby et vainqueur. |
| Haut niveau | `highest_difficulty_won` | ≥ 5 | Retenir la difficulté jouée et figée, même si le niveau personnel a changé. |
| Au-delà de ses limites | `above_level_wins` | ≥ 1 | Comparer les deux difficultés au démarrage. |
| Chasseur de boss | `bosses_killed` | ≥ 10 | Attendre le résultat accepté et l’éligibilité individuelle. |
| Chasseur de mini-boss | `secondary_bosses_killed` | ≥ 25 | Aucune déduction à partir des étages parcourus. |
| Bestiaire vivant | `monster_types_defeated` | ≥ 5 | Vérifier le nombre de types accessibles avant de fixer le seuil. |
| Dans un souffle | `one_hp_wins` | ≥ 1 | Le héros termine un combat victorieux à exactement 1 PV. |
| Intouchable | `flawless_combat_wins` | ≥ 1 | Journal complet du combat et aucune perte de PV. |
| Sans une égratignure | `no_damage_wins` | ≥ 1 | Le suivi couvre le donjon entier, y compris les phases hors combat. |
| Sans provision | `no_consumable_wins` | ≥ 1 | Victoire sans usage personnel, fioles comprises. Vérifier combat et exploration. Exclure les recharges. |
| Maître de zone | `max_kills_one_action` | ≥ 3 | Trois KO de monstres attribués à une seule action. |
| Œil de lynx | `critical_hits` | ≥ 100 | Compter uniquement les frappes critiques effectives. |
| Insaisissable | `best_dodge_streak` | ≥ 3 | Trois esquives du héros dans un même combat sans frappe reçue entre elles. |
| Secouriste | `emergency_heals` | ≥ 5 | Soigner un allié à 20 % de ses PV ou moins. |
| Guérisseur | `ally_healing` | ≥ 1 000 | Les soins personnels et les PV excédentaires sont exclus. |
| Curiosité récompensée | `secret_rooms` | ≥ 1 | Le héros visite lui-même la salle secrète. |
| Cartographe | `full_floors` | ≥ 1 | Toutes les salles ordinaires accessibles d’un même étage. |
| Chasseur de trésors | `chests_opened` | ≥ 50 | Ouvertures personnelles uniquement, sans double compte en groupe. |
| Trouvaille légendaire | `legendary_items` | ≥ 1 | Butin définitivement remis, sans achat ni transfert. |
| Collectionneur | `distinct_items` | ≥ 20 | Définitions distinctes, pas les exemplaires empilés. |
| Au sommet | `podium_finishes` | ≥ 1 | Évaluer sur une saison clôturée avec un effectif minimal à fixer. |

<a id="sources"></a>
## Sources et limites

Références distantes vérifiées le 23 décembre 2026. Neuf dépôts sur dev et platform-gitops sur main, faute de branche dev. combat-backend 4680b90, dotnet-backend-template d64ddf7, dungeon-backend d31cb53, frontend-game ef6c422, frontend-public 695cc06, frontend-template 381f52e, leaderboard-backend 01b1828, platform-gitops d22c992, player-backend 2fce6b0, reward-backend 017d6ef. Azure Boards relu. Trafic et déploiement non vérifiés.

### Azure Boards

- [#354 · Catalogue des événements bruts](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/354)
- [#358 · Consolidation sous cinq minutes et déduplication](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/358)
- [#359 · Reconstruction des statistiques](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/359)
- [#361 · Cumuls du héros et valeurs initiales](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/361)
- [#363 · Règles de succès par héros](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/363)
- [#364 · Franchissement des paliers et attribution unique](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/364)
- [#365 · Progression et dates des succès](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/365)
- [#366 · Permanence des succès acquis](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/366)
- [#368 · Classement public et rangs](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/368)
- [#369 · Tris et coefficients du score](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/369)
- [#370 · Filtre de classe](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/370)
- [#371 · Rang personnel hors top 50](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/371)
- [#373 · Suppression des héros](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/373)
- [#375 · Classement dans le jeu](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/375)
- [#376 · Position du joueur dans le jeu](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/376)
- [#377 · Tri et filtre dans le jeu](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/377)
- [#650 · Clan à la date de chaque action](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/650)
- [#1314 · Profil et héros actifs](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1314)
- [#1319 · Historique des parties et XP](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1319)
- [#607 · Butin de boss](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/607)
- [#609 · Récompense unique en groupe](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/609)
- [#1030 · Ouverture de coffre en groupe](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1030)
- [#398 · Achat au marché](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/398)
- [#392 · Finalisation des échanges](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/392)

### Code et documentation du projet

- [Catalogue du classement](../../../Leaderboard.Domain/ValueObjects/RankingCatalogue.cs)
- [Compteurs du héros](../../../Leaderboard.Domain/ValueObjects/HeroCounterDefinition.cs)
- [Calcul des niveaux](../../../Leaderboard.Domain/ValueObjects/HeroProgress.cs)
- [Calcul des points et participations](../../../Leaderboard.Infrastructure/Persistence/Warehouse/PostgresWarehouseStore.cs)
- [Classement, périodes et tris](../../../Leaderboard.Infrastructure/Persistence/Repositories/HeroRankingQueries.cs)
- [Historique et résultats](../../../Leaderboard.Infrastructure/Persistence/Repositories/HeroRankingQueries.Profiles.cs)
- [Contrats de collecte](../../../Leaderboard.Contracts/Protos/collection_events_v1.proto)
- [Projection et boss](../../../Leaderboard.Infrastructure/Warehouse/GameEventPlayerActionDecoder.cs)
- [Activité du héros](../../../Leaderboard.Infrastructure/Warehouse/GameEventHeroRankingDecoder.cs)
- [Groupes et KO](../../group-ranking.md)
- [Scénarios de score](../../recette-us-369.md)
- [Consolidation réelle](../../recette-us-358.md)
- [Rang interne](../../rank-grpc.md)
- [Catalogue du site](https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/37a3509a47d7f6b09f549cabb13b7e469932d6bb/app/features/leaderboard/statisticsCatalogue.ts)
- [Visibilité des compteurs](https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/695cc0663b046a86ce5767573823b46ae0d302fb/app/features/leaderboard/components/HeroStatisticsView.vue)
- [Événement direct du combat](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Contracts/Protos/combat_resolved_v1.proto)
- [Salles et secrets](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Enums/RoomType.cs)
- [Actions et dégâts](https://github.com/ProjectLanternDI3P1P2/combat-backend/blob/e87871837a97521744dc7b263357c2f9deff5fd9/Combat.Domain/Entities/CombatInstance.cs)
- [Filtre des KO](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Infrastructure/Messaging/CombatResolutionDecoder.cs)
- [XP de groupe](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Services/CombatXpFormula.cs)
- [Rang relatif du matchmaking](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/MatchmakingUseCase/HeroRankProvider.cs)
- [Sessions du compte](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Infrastructure/Persistence/Repositories/PlayerRepository.cs)
- [Départ individuel](https://github.com/ProjectLanternDI3P1P2/player-backend/blob/6bcaf74739f8654a08c479e597b0719ceeaa36f8/Player.Application/Features/GameSessionUseCase/LeaveRun/LeaveRunCommand.cs)
- [Sortie du donjon](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Features/DungeonRunUseCase/LeaveDungeonRun/LeaveDungeonRunCommand.cs)
- [Groupe courant et fantômes](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Domain/Entities/DungeonRun.cs)
- [Combattants et spectateurs](https://github.com/ProjectLanternDI3P1P2/dungeon-backend/blob/61a80bed785fafdad59efc4cd0f0f18099db259e/Dungeon.Application/Services/EncounterCombatStarter.cs)
- [Présence et crédits](../../../Leaderboard.Infrastructure/Persistence/CombatXpLedger.cs)
- [Recharges](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Flasks.cs)
- [Gestion des piles](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Inventory.cs)
- [Attributions](https://github.com/ProjectLanternDI3P1P2/reward-backend/blob/18fbf6d45caf1cc90217f8cd5c68f25f0635ba56/Reward.Domain/Entities/Reward.cs)
- [Profil du site](https://github.com/ProjectLanternDI3P1P2/frontend-public/blob/37a3509a47d7f6b09f549cabb13b7e469932d6bb/app/features/leaderboard/api/leaderboardApi.ts)
