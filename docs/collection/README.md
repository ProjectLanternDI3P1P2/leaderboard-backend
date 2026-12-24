# Contrat de collecte pour les squads productrices

Ce dépôt définit le format commun d'ingestion `leaderboard.collection.v1.GameEventEnvelope`; namespace C# généré : `Leaderboard.Contracts.Collection.V1`. Il est distinct du contrat `leaderboard.events.v1`, inchangé. Leaderboard maintient ce format et sa validation dans le package NuGet `Leaderboard.Contracts`, que les cinq services .NET 10 doivent installer pour produire leurs événements. Leur intégration effective reste à vérifier dans leurs dépôts.

## Guides

- [Package NuGet partagé](package-nuget.md) : installation, exemple producteur, validation et publication.
- [Dungeon](dungeon.md), [Combat](combat.md), [Player](player.md), [Rewards](rewards.md), [Progression](progression.md) : déclencheurs, champs et fixtures.
- [Contrat commun](contrat-commun.md): enveloppe, structures, champs et transport.
- [Validation US-COLLECTE-01](validation-us-collecte-01.md): preuves techniques et acceptation.
- [Schéma Proto](../../Leaderboard.Contracts/Protos/collection_events_v1.proto) et [manifeste des fixtures](../fixtures/us-collecte-01/manifest.json).

La collecte comporte 27 routes, dont 4 pour Dungeon, 7 pour Combat, 8 pour Player, 6 pour Rewards et 2 pour Progression. Les producteurs envoient les octets Protobuf sur `<squad>.events` avec la clé `<event-type>.v1`. Les fichiers JSON décrivent les fixtures. Les trois nouvelles routes [du lot C](../statistics-advanced.md) contiennent une liste JSON à l’intérieur de l’enveloppe Protobuf. Les six routes [du lot D](../statistics-context.md) ajoutent un objet de contexte. Les arrivées et les durées de Dungeon réutilisent son lot de détails.

Répartition des responsabilités et raccordement des PR : [décisions d’intégration](integration-pr-10-14.md).
