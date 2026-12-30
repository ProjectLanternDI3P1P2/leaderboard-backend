# Recette de capacité du collecteur avec k6

[US 1046](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1046) · [Banc 1184](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1184) · [Exécution 1185](https://dev.azure.com/DI3-2027-P1-P2/Lantern%20Project/_workitems/edit/1185)

La recette envoie 50 événements v1 par seconde pendant 600 secondes. Elle mesure la collecte jusqu’à la confirmation durable de MongoDB. Le calcul du classement et la capacité des producteurs sont hors périmètre.

[Rapport du 16 décembre 2026](results/AB1046-k6-2026-12-16.md) · [Données JSON](results/AB1046-k6-2026-12-16.json)

## Reproduire la recette

Utiliser une machine de test avec .NET 10, les accès NuGet du [dépôt](../../README.md), Docker Compose et `k6` dans le PATH. La recette de référence utilise Grafana k6 2.4.0 sans extension. Prévoir les ports locaux 5433, 5672, 15672 et 27017 libres. Depuis la racine du dépôt, ces commandes Bash démarrent les trois services dans un projet Compose dédié.

```bash
docker compose -p leaderboard-capacity up -d --wait postgres rabbitmq mongo
k6 version
dotnet build Leaderboard.Presentation.slnx -c Release
```

Le test utilise les connexions locales des tests d’intégration. Pour une pile de test existante, configurer au besoin `LEADERBOARD_TEST_DATABASE_CONNECTION`, `LEADERBOARD_TEST_MONGO_CONNECTION`, `LEADERBOARD_TEST_MONGO_USER`, `LEADERBOARD_TEST_MONGO_SECRET`, `LEADERBOARD_TEST_RABBITMQ_USER`, `LEADERBOARD_TEST_RABBITMQ_PASSWORD` et `LEADERBOARD_TEST_RABBITMQ_MANAGEMENT_URL`. RabbitMQ écoute sur localhost:5672, vhost `/`. Activer ses statistiques de gestion. MongoDB doit disposer d’un replica set. Le test crée ses propres bases, files et échanges, puis les retire à la fin.

```bash
run_collector_capacity() {
  local output
  output=$(mktemp -d) || return 1
  printf 'Rapport de recette dans %s/report.json\n' "$output"
  LEADERBOARD_CAPACITY_MODE="$1" LEADERBOARD_CAPACITY_OUTPUT="$output" \
    dotnet test --project Leaderboard.Test -c Release --no-build \
    --filter-class Leaderboard.Test.Collection.CapacityTests
}

# Connectivité et réconciliation sur 250 messages en cinq secondes.
run_collector_capacity smoke

# Uniquement sur demande explicite de recette prolongée.
run_collector_capacity acceptance
```

En fin de recette, `docker compose -p leaderboard-capacity down` arrête les conteneurs dédiés. Les tests ordinaires ignorent la charge quand la variable de mode est absente.

## Ce que k6 pilote

1. [k6](collector.k6.js) planifie un départ toutes les 20 ms avec `constant-arrival-rate`. Chaque itération demande une seule publication au processus de test via une adresse HTTP éphémère sur la boucle locale. Il n’y a aucune route de charge dans l’API déployée.
2. Le [producteur de test](../../Leaderboard.Test/Collection/Capacity/CapacityProbe.cs) parcourt les 16 routes du catalogue. Il renouvelle les identifiants de message et de transaction, valide chaque enveloppe et publie le Protobuf persistant sur un échange topic isolé. Le code HTTP 204 signale la confirmation RabbitMQ d’une publication obligatoire.
3. Le consommateur enregistré par `AddMessaging` lit la file quorum. La configuration par défaut regroupe jusqu’à 100 messages pendant au plus 500 ms. Le banc observe le retour du vrai `MongoRawEventStore.AppendAsync` après écriture majoritaire avec journalisation. La notification des fins de partie vers PostgreSQL reste active.
4. Le banc relève les messages prêts et ceux livrés en attente d’acquittement toutes les dix secondes. Les compteurs de gestion RabbitMQ sont rafraîchis périodiquement et peuvent décaler les observations. Après la charge, le banc attend les acquittements, arrête le consommateur et contrôle la file et les rejets. Il relit ensuite les documents MongoDB et rapproche les identifiants, les octets et les confirmations d’écriture.

## Lire le résultat

Chaque essai exige un répertoire neuf ou vide. `report.json` contient initialement `INCOMPLETE` et conserve les derniers relevés jusqu’au remplacement atomique par le bilan. `k6.json` donne les compteurs du générateur. En cas d’arrêt prématuré, d’absence du bilan final ou de fichier illisible, classer la recette **INCOMPLETE**. Un essai court peut réussir comme test de connectivité et reste **INCOMPLETE** pour la capacité.

Une recette complète passe uniquement si les conditions suivantes sont réunies.

- k6 termine les 600 secondes avec 30 000 demandes et confirmations, aucun départ abandonné et aucun seuil k6 en échec. Le retard maximal entre l’horaire k6 et le début de publication AMQP doit rester au plus égal à 200 ms, garde-fou de cadence du banc.
- Les 30 000 identifiants distincts sont tous retrouvés avec un reçu valide, le même identifiant AMQP, un corps strictement identique et une écriture confirmée. Tout manque, ajout, doublon ou écart échoue. La file et la file de rejet doivent être vides après arrêt.
- Les dix fenêtres suivent l’ordre des départs planifiés, par groupes de 3 000. Le p95 est la valeur de rang 2 850 dans chaque série triée. `ReceiptP95Ms` mesure la réception par le consommateur avant constitution du lot. `InsertP95Ms` mesure par horloge monotone la durée entre publication AMQP et insertion MongoDB confirmée. Selon le [protocole historique](../../docs/historique-implementation/US-COLLECTE-01-plan.md), le dernier p95 d’insertion doit être inférieur ou égal au premier et la pente des dix p95 par moindres carrés doit être nulle ou négative.

Un essai complet qui enfreint une condition reçoit **FAIL**. Conserver les rapports avec la révision du banc et la description de l’environnement. Le [rapport historique](results/6fdb38fc-d57e-44d9-b857-7033395375bd.json) précède l’intégration des PR #10 et #14 et documente un échec de cadence.
