> Code paths: Assets/Scripts/SS3D/Systems/Bots/
> Entry points: BotMind, BotBrain, BotControls, CleanbotRecipe, BorgMind
> Status: partial
> Verified: 6f4369dee — 2026-12-21

# Bots

## Overview

Simple robots the server runs ([bots.md](../../design/bots.md)). There are two. The MULEbot has its own section below. The Cleanbot finds mess, rolls onto it, mops it dry, walks the map's patrol beacons, opens a Janitor's doors, can be switched off, locked and welded, and drops its parts when destroyed. Right-clicking an empty bucket with a proximity sensor and a robot arm to hand builds one. Plan: [cleanbot](../../plans/cleanbot.plan.md).

**Not yet played.** The prefab is built (`spawnnpc cleanbot`, the map editor's Creatures tab, or a bucket built up with its parts), but no one has run one. There is one Cleanbot, not a copy per mode: patrol is its `BotControls` switch, on at the start.

A bot is an `NpcActor` with a mind (`INpcMind`): the actor hands it thinking, hits and destruction, so it has no creature brain, bite, bark or corpse. A player can be put in one as in a creature ([npcs](npcs.md)): they drive it, and its cleaning and patrol wait (`INpcMind.ServerPause`) until they leave. Health, mover, navigation, the catalog and map markers are the creatures' ([npcs.md](npcs.md)).

- `BotMind` (server) answers `BotBrain` (plain C#: look, go, get onto the middle of the tile, clean, patrol, ignore what it can't reach, `BotClaims` shared through `NpcSubSystem.Shared`) from `FloorMessSearch` and the tile map, and wipes with `FloorLiquidSubSystem.ServerMop` and no mop, so it lays no film.
- The cap (`NpcSubSystem.MaxLivingBots`, [npcs](npcs.md)): `BotSpawns` gives `AssemblySpawns` its refusal, and `AssemblyEngine.BlockedWarning` then refuses the build before its timer starts.
- Patrol: `PatrolBeacons.Collect` gathers the map's beacon markers and any `IPatrolBeacon` in `SceneRegistry`; `BotPatrolRoute` picks the next one. With none, the bot strolls.
- The map editor's **Patrol** view (`Bots/SystemsView/`): each beacon's walk, found by the same pathfinder as the bots', and the route's problems ([map-editor-systems-views](map-editor-systems-views.md)). Placing and ordering beacons: [map-editor-creative-hooks](map-editor-creative-hooks.md).
- Sounds: none while cleaning; sparks when damaged and destroyed.
- `BotControls` (networked): on, locked, patrols, cleaning and damage SyncVars; radial verbs and the empty-hand switch; welder repair; examine lines.
- `CleanbotLook` (clients): the sensor's glow, the arm sweep (the Animator's `Cleaning`) and the brush spin.
- Gib and dust ([npcs](npcs.md), `CreatureGibbing`): a gibbed bot dies, and falls apart into its parts and sparks at its
  next step, as any destroyed bot; a dusted one despawns at once, leaving ash and no parts.
- **The engineering borg** (catalog `borg`, [ai-cyborgs.md](../../design/ai-cyborgs.md) deferred) is a body for a player,
  not a bot with a job: `BorgMind` stands it still with nobody in it, registers itself as an `IAirLockPasser` with every
  access bit (/tg/'s silicons open every door) while a player drives it, sparks when hurt and drops two robot arms when
  destroyed. `BorgLook` sets the Animator's `Power` (Off, Idle, Walk) while a player is in it. Its prefab is hand-made,
  not a recipe's.
- Doors: the mind's `OpensDoor` lets `TileNavGrid` path through a shut door, `NpcMover` waits at it, and `AirLockProximityService` opens it for an `IAirLockPasser` whose `AccessMask` the gate allows.
- Building: one `Nearby` assembly step on the bucket (`AssemblyBuildCleanbot`): `AssemblyNearby` finds the sensor and the arm in a hand, carried or lying within 2 m, `AssemblyOutcomeKind.BecomeThing` hands the bucket's place to whatever registered the name in `AssemblySpawns` (`BotSpawns` registers the Cleanbot), and the parts are used up with it. No half-built item.

## The MULEbot

`MuleBot.prefab` (catalog `mulebot`), an `NpcActor` whose mind is `MuleMind`. Its parts, all in `Assets/Scripts/SS3D/Systems/Bots/`:

- `MuleBrain` (plain C#): the errand, the destination and home, the three switches. `MuleMind` (server) drives it: it finds the way with the creatures' navigation, unloads or picks up at the beacon, and notices when it is stuck.
- `MuleControls` (networked): on, locked, damage, number; `ServerOrder(MuleOrder, word)` is the one way in for both screens. It registers in `SceneRegistry<MuleControls>`, which the app lists.
- `MuleLoad`: what rides on the bed. The load stays its own network object, placed on the bed by every peer each frame, with its colliders off (`UntouchableParts`). The bed is a child of the model. It is an `ILiftedLoad`, as a machine on a cart is, so a save and a round's end put it back on the floor.
- `MuleCell`: an `IPowerCellSocket` behind the hatch, and what a tile costs. `MuleTraffic`: slowing for people, and knocking them down or driving over them with the avoidance wire cut. `MuleLook`: the wheels.
- `MulePanel` is an `IMachinePanel`, so its screen is the generic machine panel. `BotKeeperApp` and `BotKeeperReport`, with `UI/Computers/Views/BotKeeperView.cs`, are the app.
- It finds its way as `NavMode.Roller` ([npcs](npcs.md)): round tables and seats too, over what lies flat.
- Its wires are `WireKind.Mule` in `Systems/Engineering/WireSets.cs` and `WireBoard.cs`; the hatch asks an `IHatchLock` before a screwdriver opens it.
- `DeliveryBeacons` reads the map's markers (`SpawnPointKind.DeliveryBeacon`); their names are `SpawnPoints/DeliveryBeaconNames.cs`.
- Built by `Systems/Npc/Editor/MuleBotRecipe.cs` from `Tools/export_mulebot.py`. Cargo's pack names it by catalog id (`SupplyPack.Creature`), and `SupplyCrateSpawner.ServerSpawnBeside` brings it.

## Start here

| File | Role |
|---|---|
| `Assets/Scripts/SS3D/Systems/Bots/BotMind.cs` | server: sight, routes, wiping, drops |
| `Assets/Scripts/SS3D/Systems/Bots/BotBrain.cs` | the plain state machine |
| `Assets/Scripts/SS3D/Systems/Bots/BotControls.cs` | synced state, verbs, repair |
| `Assets/Scripts/SS3D/Systems/Bots/PatrolBeacon.cs`, `BotPatrolRoute.cs` | what a beacon is, and which one a bot heads for |
| `Assets/Scripts/SS3D/Systems/Bots/SystemsView/` | the Patrol view: plan, problems, source, style, host |
| `Assets/Scripts/SS3D/Systems/Tile/SpawnPoints/PatrolBeaconRoute.cs` | how placing, renaming and removing change the route |
| `Assets/Scripts/SS3D/Systems/Bots/BotAccess.cs` | which doors it opens, who works its controls |
| `Assets/Scripts/SS3D/Systems/Npc/INpcMind.cs` | the seam into `NpcActor` |
| `Assets/Scripts/SS3D/Systems/Bots/BorgMind.cs`, `BorgLook.cs` | the engineering borg's shell and look |
| `Assets/Scripts/SS3D/Systems/Npc/Editor/CleanbotRecipe.cs` | items, the bot prefab, supply catalog |
| `Tools/export_cleanbot.py` | the rigged FBX and its clips from SS3D-Art |

## Extension points

- **A new bot:** a component implementing `INpcMind`, a recipe on `NpcPrefabBuilder` (`NpcPrefabSpec.Extend` adds its components) and a catalog id. One that is built by hand also registers a spawn in `AssemblySpawns`.
- **Its tile work:** `BotBrain` asks an `IBotStation`; a bot with another chore answers it differently.
- **A beacon the crew can build:** implement `IPatrolBeacon` and register it in `SceneRegistry<IPatrolBeacon>`; bots and the Patrol view then use it. Its hover name reads map markers only, so give the view a name source for it too.
- **A new non-player door opener:** register an `IAirLockPasser` in `SceneRegistry`.

## Pitfalls

- A bot parked in a doorway doesn't reopen a door a player closed on it → `AirLockPassers.Hold` holds whoever was there, like a person, until it steps away; a newcomer still opens it.
- A bot waits forever at a shut door → the airlock only scans around players → register the body as an `IAirLockPasser` as well as giving the mind `OpensDoor`; either alone does nothing.
- What rides on a bot jitters → `NpcAnimationDriver` glides the model between network ticks, and the body under it moves in steps → hang the mount on the model (`Visual`), and follow it in a `LateUpdate` ordered after the driver's (`MuleLoad`).
- The brush doesn't spin → every clip keys the brush bone, so the Animator writes it each frame → turn it in `LateUpdate`, from its rest rotation.
- The arm hangs in the air → the source blend's rest pose holds it up; its saved pose has the brush on the floor → `export_cleanbot.py` keeps the saved pose and lays the actions' movement over it.

## Tests

EditMode `Assets/Scripts/Tests/EditMode/Bots/` (both brains, the beacon route, who works the locked controls and the Patrol view's plan), `AssemblyGraphTests` and `SpawnPointAuthoringTests` (a beacon's save). PlayMode `CleanbotBuildScenarios` builds one from parts at hand, and `FirststationPatrolScenarios` / `ClassicMinistationPatrolScenarios` walk each shipped map's beacon loop.

## Depends on / Used by

**Depends on:** [npcs](npcs.md), [liquids](liquids.md), [id-access](id-access.md), [furniture](furniture.md) (airlocks), [assembly](assembly.md) (spawn hook), [map-editor-systems-views](map-editor-systems-views.md) (the Patrol view's framework).
**Used by:** nothing; Assembly reaches it only through `AssemblySpawns`, and Cargo through the NPC catalog.

## Related docs

- [Design](../../design/bots.md)
- [Cleanbot plan](../../plans/cleanbot.plan.md)
