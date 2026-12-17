> Code paths: Assets/Scripts/SS3D/Systems/Bots/
> Entry points: BotMind, BotBrain, BotControls, CleanbotRecipe
> Status: partial
> Verified: 84640bea4 — 2026-12-17

# Bots

## Overview

Simple robots the server runs ([bots.md](../../design/bots.md)). The first is the Cleanbot: it finds mess, rolls to it, mops it dry, opens a Janitor's doors, can be switched off, locked and welded, and drops its parts when destroyed. A proximity sensor on an empty bucket and then a robot arm builds one. Plan: [cleanbot](../../plans/cleanbot.plan.md).

**No prefab exists yet.** Code and art are in, but **SS3D → NPC → Run Cleanbot Recipes** has not been run, so nothing in game can spawn or build one.

A bot is an `NpcActor` with a mind (`INpcMind`): the actor hands it thinking, hits and destruction, so it has no creature brain, bite, bark or corpse. Health, mover, navigation, the catalog and map markers are the creatures' ([npcs.md](npcs.md)).

- `BotMind` (server) answers `BotBrain` (plain C#: look, go, clean, patrol, ignore what it can't reach, shared `BotClaims`) from `FloorMessSearch` and the tile map, and wipes with `FloorLiquidSubSystem.ServerMop` and no mop, so it lays no film.
- `BotControls` (networked): on, locked, patrols, cleaning and damage SyncVars; radial verbs and the empty-hand switch; welder repair; examine lines.
- `CleanbotLook` (clients): the sensor's glow, the arm sweep (the Animator's `Cleaning`) and the brush spin.
- Doors: the mind's `OpensDoor` lets `TileNavGrid` path through a shut door, `NpcMover` waits at it, and `AirLockProximityService` opens it for an `IAirLockPasser` whose `AccessMask` the gate allows.
- Building: `AssemblyOutcomeKind.BecomeThing` hands the finished assembly to whatever registered its name in `AssemblySpawns`; `BotSpawns` registers the Cleanbot.

## Start here

| File | Role |
|---|---|
| `Assets/Scripts/SS3D/Systems/Bots/BotMind.cs` | server: sight, routes, wiping, drops |
| `Assets/Scripts/SS3D/Systems/Bots/BotBrain.cs` | the plain state machine |
| `Assets/Scripts/SS3D/Systems/Bots/BotControls.cs` | synced state, verbs, repair |
| `Assets/Scripts/SS3D/Systems/Bots/BotAccess.cs` | which doors it opens, who works its controls |
| `Assets/Scripts/SS3D/Systems/Npc/INpcMind.cs` | the seam into `NpcActor` |
| `Assets/Scripts/SS3D/Systems/Npc/Editor/CleanbotRecipe.cs` | items, both bot prefabs, supply catalog |
| `Tools/export_cleanbot.py` | the rigged FBX and its clips from SS3D-Art |

## Extension points

- **A new bot:** a component implementing `INpcMind`, a recipe on `NpcPrefabBuilder` (`NpcPrefabSpec.Extend` adds its components) and a catalog id. One that is built by hand also registers a spawn in `AssemblySpawns`.
- **Its tile work:** `BotBrain` asks an `IBotStation`; a bot with another chore answers it differently.
- **A new non-player door opener:** register an `IAirLockPasser` in `SceneRegistry`.

## Pitfalls

- A bot waits forever at a shut door → the airlock only scans around players → register the body as an `IAirLockPasser` as well as giving the mind `OpensDoor`; either alone does nothing.
- The brush doesn't spin → every clip keys the brush bone, so the Animator writes it each frame → turn it in `LateUpdate`, from its rest rotation.
- The arm hangs in the air → the source blend's rest pose holds it up; its saved pose has the brush on the floor → `export_cleanbot.py` keeps the saved pose and lays the actions' movement over it.

## Tests

EditMode `Assets/Scripts/Tests/EditMode/Bots/` and `AssemblyGraphTests` (never run yet). No scenario or multiplayer check yet. `AssemblyGraphTests` and `ItemSizeWeightTableTests` need the item prefabs, so they fail until the recipe has run.

## Depends on / Used by

**Depends on:** [npcs](npcs.md), [liquids](liquids.md), [id-access](id-access.md), [furniture](furniture.md) (airlocks), [assembly](assembly.md) (spawn hook).
**Used by:** nothing; Assembly reaches it only through `AssemblySpawns`.

## Related docs

- [Design](../../design/bots.md)
- [Cleanbot plan](../../plans/cleanbot.plan.md)
