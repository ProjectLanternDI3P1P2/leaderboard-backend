# US 370 — Filtrer le classement des héros par classe

Recette locale du 16 décembre 2026 pour les tâches 1167 et 1168, avec la
résolution d'identité de la tâche 1172. Les deux versions lisent la même
génération publiée dans PostgreSQL. Les connexions passent par Keycloak et
la Gateway Traefik. Le frontend Nuxt utilise son build de production.

## Données

- 1 001 événements reçus, 1 000 appliqués et un doublon ignoré.
- 110 héros, dont 55 mages et 55 guerriers. Aucun chaman.
- Quatre comptes de test. Deux ont un sujet Keycloak différent de l'identifiant
  interne Player. Le troisième n'a pas de héros. Le dernier utilise le même
  UUID dans les deux services.
- Score calculé indépendamment sur les données du test avec l'XP, 50 points
  par donjon terminé, 5 par boss et 2 par boss secondaire.

## Reproduction sur dev

Avec Leaderboard 5101dda, frontend-public d73d163 et Player 2f2ebab, les
pages publiques étaient correctes. Pour les deux comptes dont les identifiants
différaient, `GET /api/leaderboard/v1/heroes` renvoyait une liste `me` vide.
Sur cinq liens filtrés ouverts sans JavaScript, le sélecteur affichait
« All classes » alors que les lignes étaient déjà filtrées.

## Contrôles sur les correctifs

| Action | Résultat observé |
| --- | --- |
| Ouvrir le classement sans filtre | 110 héros répartis sur trois pages de 50, 50 et 10 lignes, sans doublon |
| Choisir Mage ou Warrior depuis une autre page | Retour en page 1, uniquement la classe choisie, rangs 1 à 55 sur deux pages |
| Choisir Shaman | HTTP 200, zéro ligne et état vide. Réinitialiser restaure les 110 héros |
| Ouvrir un lien partagé, avec et sans JavaScript | Classe correcte dès le HTML initial, confirmée après hydratation |
| Se connecter avec le compte des deux mages | Rangs 12 et 110 au général puis 6 et 55 chez les mages. Le rang 55 reste visible en page 1 |
| Afficher les guerriers avec ce compte | Aucun rang personnel. Un autre compte voit son propre guerrier passer de 11 à 6 |
| Vérifier les deux autres comptes | Aucun rang pour le compte sans héros. Le guerrier du dernier compte passe de 109 à 55 |
| Trier les mages du premier compte par XP, puis par donjons terminés | Rangs 2 et 33 puis 41 et 55 |
| Demander une classe inconnue ou la route connectée sans session | HTTP 400 pour la classe inconnue, HTTP 401 sans session sur la route protégée |

Les 63 lectures de classement correspondent à l'ordre et aux rangs attendus.
Les 27 contrôles anonymes et 17 contrôles connectés passent sous Chromium,
avec des parcours sur ordinateur et mobile. Les tests du client gRPC couvrent
aussi l'absence de profil, une réponse invalide, une panne, le délai et
l'annulation de la requête.

## Vérifications complémentaires

En retirant temporairement le lien entre le compte du guerrier classé 55e et
son profil dans la base de test, la liste personnelle est vide et la lecture
ne crée aucun profil. Une fois le lien rétabli, le rang 55 réapparaît.
Avec un service Player indisponible, puis sans adresse gRPC configurée,
le classement public renvoie toujours les 55 mages (HTTP 200) et la route
connectée signale l'indisponibilité (HTTP 503).
