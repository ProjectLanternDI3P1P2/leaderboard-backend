# Contrat de collecte pour les squads productrices

Ce dépôt définit le format commun d'ingestion `leaderboard.collection.v1.GameEventEnvelope` ;
namespace C# généré : `Leaderboard.Contracts.Collection.V1`. Il est distinct du
contrat `leaderboard.events.v1`. Leaderboard maintient ce format et sa validation
dans `Leaderboard.Contracts`. Les cinq services .NET 10 examinés le référencent ;
les versions et limites de vérification sont dans la [passation](../passation/README.md).
Leur présence dans les projets ne certifie pas l'émission ni la couverture en production.

## Guides

- [Package NuGet partagé](package-nuget.md) : installation, exemple producteur, validation et publication.
- [Dungeon](dungeon.md), [Combat](combat.md), [Player](player.md), [Rewards](rewards.md), [Progression](progression.md) : déclencheurs, champs et fixtures.
- [Contrat commun](contrat-commun.md): enveloppe, structures, champs et transport.
- [Validation US-COLLECTE-01](validation-us-collecte-01.md): preuves techniques et acceptation.
- [Schéma Proto](../../Leaderboard.Contracts/Protos/collection_events_v1.proto) et [manifeste des fixtures](../fixtures/us-collecte-01/manifest.json).

La collecte comporte 27 routes, dont 4 pour Dungeon, 7 pour Combat, 8 pour Player,
6 pour Rewards et 2 pour Progression. Les producteurs envoient les octets Protobuf
sur `<squad>.events` avec la clé `<event-type>.v1`. Les fichiers JSON décrivent les fixtures.
Les trois routes [du lot C](../statistics-advanced.md) utilisent maintenant
`typed_evidence` au champ 40 ; les six routes [du lot D](../statistics-context.md)
utilisent `typed_context` au champ 41. Les anciens formats JSON des champs 38 et 39
restent lisibles pour les archives. Les arrivées et durées de Dungeon réutilisent
son lot de détails. Ces routes de collecte sont distinctes des circuits dédiés
de preuve et d'XP sur les échanges `*.progression`.

Répartition des responsabilités et raccordement des PR : [décisions d’intégration](integration-pr-10-14.md).
