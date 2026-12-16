# Player.Contracts

Versioned Protocol Buffers contract and generated C# gRPC client/server types for
the Player service.

## Installation

Configure the organisation's GitHub Packages NuGet source, then pin a released
version of the package:

```xml
<PackageReference Include="Player.Contracts" Version="8.0.0" />
```

For a C# gRPC consumer, also reference `Grpc.Net.Client`, create a channel for the
Player service's internal endpoint, then construct
`Player.Contracts.V1.PlayerHeroService.PlayerHeroServiceClient`.

The original `.proto` source is included in this package under `proto/`.

## Services

| RPC | Consumer | Purpose |
| --- | --- | --- |
| `PlayerHeroService.GetHeroAppearance` | Dungeon, frontend via services | Cosmetic codes chosen in the hero editor. |
| `PlayerHeroService.GetCombatantSnapshot` | Combat | Immutable combat snapshot of a hero: class, statistics, abilities (`mana_cost`, `power`) and appearance. Formulas: `docs/player/combatant_snapshot.en.md`. Deleted hero: `NOT_FOUND`. |
| `PlayerIdentityService.ResolvePlayerId` | Dungeon | Resolves the external identity supplied by the Gateway to the internal Player ID, without creating an account. Unknown identity: `NOT_FOUND`. Deploy the Player service with this RPC before deploying consumers. |
