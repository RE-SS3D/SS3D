> Code paths: Assets/Scripts/SS3D/Systems/Npc/, Assets/Scripts/SS3D/Systems/Navigation/
> Entry points: NpcSubSystem, NpcActor, NpcBrain, GridPathfinder, SpaceCarpPrefabRecipe
> Status: stub
> Verified: b8a6b3c86 — 2026-12-11

# NPCs and navigation

## Overview

Creatures the server runs ([npcs.md](../../design/npcs.md)), with the space carp as the first. It comes from admins (`spawnnpc carp [count]`, `clearnpcs`) or a map marker (map editor, **Scripts → Creatures**); there is no random event yet. Plan and decision log: [npc-foundation-carp](../../plans/npc-foundation-carp.plan.md).

**Every frame of an NPC's life is on the server.**
- `NpcSubSystem` is plain and process-wide (SystemsBootstrap). It hooks FishNet's server `TimeManager.OnTick` once a server runs.
- Each tick it steps every awake NPC (`NpcActor.ServerStep`: mover, then bite).
- Five times a second, in turns spread over the ticks, each NPC thinks (`NpcActor.ServerThink`):
  1. `NpcPerception` gathers the valid people in sight from `HumanHealthController.ServerInstances`, with `VisionLineOfSight.HasSight` as the line of sight.
  2. The plain-C# `NpcBrain` state machine (Idle, Wander, Chase, Search, Stunned, Dead) turns that into an `NpcIntent`.
  3. The mover and the bite act on the intent.
- An NPC with no living person within 24 m sleeps.
- When the round goes back to Stopped, every NPC is despawned, corpses too.

**Map markers:** `NpcMapMarkers` keeps one NPC per `SpawnPointKind.Creature` marker in `TileSubSystem.SpawnPoints` from round Ongoing to Stopped: a marker added mid-round spawns at once, a removed one despawns its NPC, and a dead or cleared NPC isn't replaced until the next round.

**Clients only see the result.** They get:
- the transform, from a server-authoritative `NetworkTransform` on a kinematic body;
- `NpcHealth`'s health band (`SyncVar<byte>`, four steps, Dead included);
- the brain's activity;
- three ObserversRpcs: the bite's lunge, the flinch when hurt and the aggro gnash.

`NpcAnimationDriver` plays these on the model's Animator: `Speed`, triggers `Bite` and `Hit`, bool `Dead`. Nothing is predicted.

**Navigation** (`Systems/Navigation/`, depends on Tile only) is a tile-grid A*:
- `GridPathfinder` is 8-connected with no corner cutting. It gives up after 3000 tiles or on a path longer than 80 tiles.
- `TileNavGrid` reads `TileQueryService.TryGetOccupancy` live, once per tile per search. It applies `NavWalkability`: walls and shut doors block, and a flyer may cross space within 12 tiles of the map.
- `NpcNavigator` shares one pathfinder and allows two searches per tick.
- The mover re-reads its next two path tiles every tick, so a door that shuts makes it re-path.

**Being hit:**
- `NpcHealth` implements `Health/ICreatureHealth`. Weapons find it through `ZoneTargetResolver.TryResolveLivingTarget`, the nearest living thing on the ray, so a carp in front of a person takes the hit.
- The blast finds it through `SceneRegistry<ICreatureHealth>`.
- `NpcStun` holds the stamina pool and the stun/immunity rules.
- On death, `NpcHealth` moves every collider to Ignore Raycast, so a corpse blocks nothing.

**Biting:** `NpcBite` calls `MeleeHitInteraction.ServerApplyLivingHit` with `MeleeWeaponProfile.CarpBite`, then sends the victim's client `TargetBitten`, which raises `NpcActor.LocalPlayerBitten`; the HUD's `BittenChip` shows it.

## Start here

- `Systems/Npc/NpcSubSystem.cs` — tick loop, think turns, sleep, spawn/clear, round-stop cleanup
- `Systems/Npc/NpcActor.cs` — one NPC: senses → brain → mover/bite; RPCs, logs
- `Systems/Npc/NpcBrain.cs`, `NpcBrainTypes.cs` — decisions, pure
- `Systems/Npc/NpcFlyerMover.cs`, `NpcClearance.cs` — path following, re-path rules, straight-flight fallback, easing turns, separation, stuck, corpse sink; staying out of solid tiles
- `Systems/Npc/NpcHealth.cs`, `NpcStun.cs`, `NpcHealthBand.cs` — health, stun, bands, corpse
- `Systems/Npc/NpcBite.cs`, `NpcBiteZones.cs` — the bite
- `Systems/Npc/NpcProfile.cs`, `NpcCatalog.cs` — per-kind numbers; the spawnable list (`Assets/Resources/NpcCatalog.asset`)
- `Systems/Navigation/GridPathfinder.cs`, `TileNavGrid.cs`, `NavWalkability.cs`
- `Systems/Npc/Editor/SpaceCarpPrefabRecipe.cs` — builds the carp from `Art/Models/Entities/Creatures/Aliens/Xenobiology/SpaceCarp.fbx`, its Animator controller, profile, examine text, FishNet and catalog registration (**SS3D → NPC → Run All NPC Prefab Recipes**)
- `Systems/IngameConsoleSystem/Commands/SpawnNpcCommand.cs`, `ClearNpcsCommand.cs`

(Paths under `Assets/Scripts/SS3D/`.)

## Extension points

**Consumers depend on small hooks they own, never on Npc** (SystemsFolderCycleTests):
- Vision's `VisionCulledBody` hides a non-Entity body out of sight.
- Furniture's `AirlockDoorwayBlocker` holds an airlock open.
- Health's `ICreatureHealth` is the damage sink.

**A new creature:**
- Write a recipe like `SpaceCarpPrefabRecipe`, with an `NpcProfile` asset and a catalog entry, plus a row in `MapEditorSpawnCatalog.Creatures` for the map editor.
- A walker needs `NavMode.Walker` and a walking mover. Only the flyer exists.

**A player-controlled creature** (observer.md §9) would produce an `NpcIntent` instead of the brain.

## Tests

- EditMode (`Tests/EditMode/Npc/`):
  - `GridPathfinderTests`: walls, doors, corners, space, caps, worst-case timing.
  - `NpcBrainTests`.
  - `NpcRulesTests`: stun, bands, target validity, bite zones.
  - `CarpBiteOutcomeTests`: Downed in 4–9 chest bites, pinned with the owner (measured: 9).
- Scenarios (`validate.sh --steps scenarios:Combat`, `CarpScenarios`):
  - chase through the test room's open airlock and bite an undressed dummy;
  - a shut airlock keeps the carp out;
  - knife and pistol kill it, and the corpse blocks nothing;
  - a taser stuns it, then it chases again;
  - `spawnnpc` / `clearnpcs`;
  - a map marker brings one carp and takes it away again;
  - a bite shows the HUD's bitten chip, which fades;
  - the map editor's pause holds a carp, and resuming lets it go.
- `mppm:carp` (`CarpAutomation`): a remote client sees the carp swim, bite, flinch and die, and is told it was bitten; after rejoining, the corpse already lies still.

## Pitfalls

- **Scenario teardown despawns NPCs.** A carp left alive hunts the next scenario's host and throws off timing tests: `ScenarioFixture.DespawnScenarioObjects` handles `NpcActor`. Hit 2026-12-11.
- **Hover height is absolute.** The floor is at y = 0 (`TileQueryService.TileToWorld`), and the profile's heights are measured from it. A map with floors at other heights needs the mover to read the floor's height.
- **Physics can't keep the mover out of walls.** Walls and tables are both on Default, and no prefab uses the `Walls` layer, so a cast on Walls hits nothing (carp flew into walls, 2026-12-11) and one on Default sticks over every table. `NpcClearance` asks the tile grid instead, every tick.
- **The brain thinks five times a second, the body moves thirty.** Anything the mover steers by must be read live (the quarry's transform), or it turns and stops in bursts.

- **Time creatures by `NpcSubSystem.Now`, not `Time.time`.** The map editor's admin pause stops `HandleTick` and that clock together (polled from `MapEditorSubSystem.SimulationPause`, because Tile can't reference Npc). A `Time.time` stun or wind-up would run out while paused. Markers stay live, and the sim bar's Step doesn't move creatures.
- **The controller isn't rebuilt on a rerun.** `SpaceCarpPrefabRecipe` keeps an existing `SpaceCarpAnimator.controller`, so its GUID survives. After changing clips, speeds or the bite wind-up, delete it and rerun.

## Depends on / Used by

- **Depends on:**
  - [tile](tile.md) (occupancy)
  - [health](health.md) (`HumanHealthController`, `ICreatureHealth`)
  - [combat](combat.md) (`ServerApplyLivingHit`, `CarpBite`)
  - [fov](fov.md) (`VisionLineOfSight`, `VisionCulledBody`)
  - [action-messages](action-messages.md)
  - [audio](audio.md)
  - [rounds-lobby](rounds-lobby.md) (round state)
- **Used by:** [ingame-console](ingame-console.md) (`spawnnpc`, `clearnpcs`); combat, the blast and airlocks through the hooks above

## Related docs

- Design: [npcs.md](../../design/npcs.md)
- Plan: [npc-foundation-carp](../../plans/npc-foundation-carp.plan.md)
- Catalog: [expected-content.md](../../milestones/expected-content.md) U39

