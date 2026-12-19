---
name: Cleanbot
overview: The first bot. A server-run robot that finds mess, rolls to it, mops it dry and can be switched off, locked or welded back together. It opens the doors a janitor could. It is built in one step from an empty bucket, a proximity sensor and a robot arm to hand, with parts sold by cargo. Delivered in two PRs, A (the bot) and B (building and supply).
todos:
  - id: mess-query
    content: "blind, PR A — Liquids: a pure mess rule (FloorLiquidTraits: Drying != DriesUp && Slip != Lube); a query for mess cells near a point over pools and marks (films included), skipping burning cells and cells where water + lube exceed FloorLiquidCatalog.FilmLitres; ServerWipeClean(point, yaw) reusing TryWipe to MatterAccount.Structure with no film, raising ObserversMopped. EditMode"
    status: completed
  - id: npc-mind-seam
    content: "blind, PR A — Npc: INpcMind; NpcActor hands think, death and examine damage lines to a mind component and skips the creature brain, bite, perception, petting, bark and corpse; NpcSubSystem's sleep check asks the mind; NpcProfile.Stuns (default true) honoured by NpcHealth; a catalog entry gets an optional palette label (the label is the profile's DisplayName today, which is also the in-world name). Carp, Ian and rats unchanged. EditMode"
    status: completed
  - id: door-walking
    content: "blind, PR A — TileNavGrid takes a caller-passed door test, like extraBlocked, so Navigation stays Tile-only; NpcNavigator offers a walker grid for a mind that opens doors; the mover waits at a shut door until it opens. Bolted, welded, unpowered, live, sealed (firelock) and OpensOnApproach=false doors are impassable. EditMode (GridPathfinderTests)"
    status: completed
  - id: door-passers
    content: "blind, PR A — Furniture: a registry of non-player door passers (position + AccessMask); AirLockProximityService also collects doors around them, AirLockOpener authorizes them through AirLockAccessGate by mask and tracks them apart from its HumanInventory occupants. Player behaviour unchanged. EditMode (AirLockProximityServiceTests, AirLockAreaAccessTests)"
    status: completed
  - id: bot-brain
    content: "blind, PR A — new Systems/Bots: BotBrain (plain C#: wait, go to mess, clean 2 s, patrol, 3 min ignore list, shared claims, one look every 3 s) and BotMind : INpcMind. Depends on Npc, Liquids, IdAccess, Furniture; nothing depends on it. No using of Systems.Cleaning. EditMode (BotBrainTests)"
    status: completed
  - id: bot-controls
    content: "blind, PR A — on/off, locked and patrol SyncVars (on, locked and patrolling at spawn); access rule Service or Science; radial verbs and empty-hand switch, no petting; welder repair (16 health, 1 s, anyone); refusal line; examine lines (on/off, lock, /tg/'s three damage lines), each read from synced state (NpcHealthBand splits at 50 % and can't carry the 30 % line). EditMode"
    status: completed
  - id: bot-death-parts
    content: "blind, PR A — proximity sensor and robot arm item definitions and their editor recipe code (run in bot-prefab-art); on death drop an empty bucket, a sensor, the arm at 50 %, then despawn. EditMode for the drop rule"
    status: completed
  - id: bot-prefab-art
    content: "rig, PR A — export CleanBot.blend, ProximitySensor.blend and the arm mesh; CleanBotPrefabRecipe on NpcPrefabBuilder (health 40, 1.5 m/s, walker, not solid, no Draggable, regen 0, atmos damage 0, Stuns false, CountsTowardCap false); an NpcCatalog entry, Cleanbot; item prefabs; light lit only while on; brush spin, clean and drive clips, sounds"
    status: completed
  - id: bot-scenarios
    content: "rig, PR A — CleanbotScenarios (blood and water: blood goes, water stays, no film; patrol through a public door, not the armory; destroyed drops parts; the build is CleanbotBuildScenarios) and an mppm check that a remote client and a late joiner see on/off, the wipe and the door"
    status: pending
  - id: assembly-steps
    content: "blind, PR B — AssemblyCraftingRecipes: one Nearby step on the bucket (an empty-container requirement; the sensor and arm in a hand, carried or within 2 m, found by AssemblyNearby and used up) gives the bot through a spawn hook Assembly owns and Bots registers; assembly node names and editor recipe. EditMode (AssemblyGraphTests)"
    status: completed
  - id: cargo-pack
    content: "blind, PR B — SupplyCatalogSetup: Cleanbot parts (4 proximity sensors, 2 robot arms), Supplies, 600, locked to Science. AssetAudit (SupplyCatalogAssetTests)"
    status: completed
  - id: assembly-prefab
    content: "rig, PR B — run the assembly and supply catalog recipes (the half-built assembly item was dropped: nothing to build)"
    status: completed
  - id: system-map
    content: "blind, PR A and B — Documents/architecture/systems/bots.md and the INDEX row (update-system-docs)"
    status: completed
  - id: patrol-beacons
    content: "owner follow-up — patrol beacons as Scripts > Patrol markers with a name and a next stop, bots walking them, the Patrol systems view, and the bot centring on a tile before it cleans. EditMode (PatrolRouteTests, BotBrainTests)"
    status: completed
---

# Cleanbot

## 1. Implements

- **Catalog:** `JAN19` in [expected-content-station.md](../milestones/expected-content-station.md) (proposed row, tier `later`, slice `MVP3`). MVP3 has no gate doc yet, so there is no slice to link from.
- **Design:** [bots.md](../design/bots.md) (new, all sections); [cleaning.md](../design/cleaning.md) §3; [crafting.md](../design/crafting.md) §2a.
- **Deviations:** none open. cleaning.md was revised (§4 below).

## 2. Starting state

- NPCs: `Assets/Scripts/SS3D/Systems/Npc/` (`NpcActor`, `NpcSubSystem`, `NpcMover`, `NpcHealth`, `NpcCatalog`, `NpcMapMarkers`, `NpcPrefabBuilder`). Everything spawns and ticks `NpcActor`.
- Paths: `Systems/Navigation/TileNavGrid.cs`; shut doors block walkers.
- Airlocks: `Systems/Furniture/AirLockProximityService.cs` scans only doors near players; `AirLockOpener.cs` authorizes a `HumanInventory`.
- Mess: `Systems/Liquids/` (`FloorLiquidTiles` pools, `FloorMarks` prints and films, `ServerMop`, `ServerWipeFloor`).
- Building: `Systems/Assembly/AssemblyCraftingRecipes.cs`. Cargo packs: `Systems/Cargo/Editor/SupplyCatalogSetup.cs`.
- Nothing bot-like exists: no sensor or robot arm item, no mess search, no non-player door opener.
- Art: `CleanBot.blend` and `ProximitySensor.blend` are in SS3D-Art, not imported. `CyborgRightArm` exists only in the owner's uncommitted `StandardCyborg.blend`.

## 3. Owner questions

None blocks the build.

| # | Question | Recommendation the build follows | Todos |
|---|----------|----------------------------------|-------|
| Q1 | Which mesh is the "robot arm" item? | `CyborgRightArm`, once you commit `StandardCyborg.blend`. Until then, `EngineerBorgArmR` + `EngineerBorgHandR` from the committed `EngineeringCyborg.blend` | bot-prefab-art |
| Q2 | Is patrol a random wander, since there are no nav beacons? | Answered (owner, 2026-12-17): /tg/-style beacons, placed in the map editor only for now but open to crew-built ones; a random stroll where a map has none | bot-brain, patrol-beacons |
| Q3 | Should it leave flooded tiles alone? | Yes: skip a tile where water or lube stand above a thin film (1.2 L) | mess-query |
| Q4 | It erases blood trails that Security may want. Accept? | Yes, as /tg/ does. Switching it off keeps the evidence | bot-brain |
| Q5 | How fast does it roll? | 1.5 m/s, a walking pace | bot-prefab-art |
| Q6 | Cut dragging from this pass? (/tg/ lets you pull a bot) | Yes: a draggable body blocks other walkers and holds airlocks open, and the bot is never in the way | bot-prefab-art |
| Q7 | Are the other cuts right (bots.md §7)? | Yes; the "ignore blood" switch is the likeliest next | all |
| Q8 | Keep `JAN19` as an MVP3 row, or move it to an earlier gate? | Keep it. Building it doesn't depend on the gate; the row stays "(proposed)" until you say | none (catalog only) |

## 4. Design changes

| Change | Where | Source |
|--------|-------|--------|
| New doc: bot rules and the Cleanbot | [bots.md](../design/bots.md) | /tg/ `code/modules/mob/living/basic/bots/`; owner, 2026-12-17 |
| The Cleanbot cleans dry, an exception to "mopping leaves a wet tile" | cleaning.md §1, §3 | /tg/ `code/datums/components/cleaner.dm` |
| Bots are not creatures | npcs.md opening | owner, 2026-12-17 |

## 5. Decision log

"tg" paths are under `code/` in tgstation.

| # | Decision | Tag | Source |
|---|----------|-----|--------|
| 1 | Bots are not creatures; similar movement, own rules | owner | chat, 2026-12-17 |
| 2 | Own design doc | SS3D | Documents/SKILL.md, "Starting a new domain" |
| 3 | Two PRs: the bot, then building and cargo; sensor and arm items go in the first so death drops are complete | SS3D | AGENTS.md (a branch may carry steps of one plan); A is playable without B |
| 4 | Map markers and `spawnnpc` place it; one Cleanbot, patrol is its switch and starts on | owner | `_maps/map_files/MetaStation/MetaStation.dmm` places `/mob/living/basic/bot/cleanbot` and `/autopatrol`; chat, 2026-12-18 (no copy per mode) |
| 5 | One build step from an empty bucket, with the sensor and arm in a hand, carried or within 2 m; no half-built item | owner | chat, 2026-12-18; /tg/ builds it in two steps (`modules/reagents/reagent_containers/cups/_cup.dm`; `modules/mob/living/simple_animal/bot/construction.dm`) |
| 6 | 4 s, SS14's two 2 s steps added up | SS14 | `Resources/Prototypes/Recipes/Crafting/Graphs/bots/cleanbot.yml` |
| 7 | A filled bucket is refused; the bot drops a new empty one | adaptation | tg keeps the bucket inside (`construction.dm`); SS3D's assembly replaces items and would destroy the liquid |
| 8 | Built bot is on and locked, where the assembly was | tg | `modules/mob/living/basic/bots/_bots.dm`; `construction.dm` |
| 9 | Cargo sells 4 sensors and 2 arms, 600, locked | adaptation | tg `modules/cargo/packs/science.dm` robotics pack; SS3D has no exosuit fabricator |
| 10 | Mess is what stains or stays; not water or lube | tg | `bots/cleanbot/cleanbot.dm` `cleanable_decals`; urine, feces and soda are SS3D's own stains |
| 11 | A tile with mess is wiped whole | SS3D | cleaning.md §3 |
| 12 | A tile with more than 1.2 L of water or lube is skipped | taste (Q3) | tg has no floods |
| 12a | Burning liquid waits until it is out | adaptation | `datums/components/cleaner.dm` wipes decals; SS3D's fire is a state of the pool |
| 12b | Frozen mess is cleaned as the mop cleans it; gib splats on walls beside it go too | SS3D | cleaning.md §2, §3 |
| 13 | Cleans dry, no water or charge | tg | `datums/components/cleaner.dm` |
| 14 | Looks every 3 s, 5 tiles, line of sight, path ≤ 15, 2 s per tile, ignores unreachable 3 min | tg | `bots/cleanbot/cleanbot.bt.json`, `cleanbot_ai.dm` |
| 15 | Cleans its own tile or a neighbour, never through a barrier | tg + adaptation | `cleanbot.bt.json` `required_dist` 1 |
| 16 | Two bots don't take one tile | adaptation | tg `TRAIT_CURRENTLY_CLEANING` |
| 17 | Patrol toggle, on from the start (owner, 2026-12-18); beacons, a stroll where there are none | owner | tg `_bots.dm` patrol control |
| 18 | Opens doors its access allows | tg + adaptation | `game/machinery/doors/door.dm` `Bumped`; `bots/bot_ai.dm` `get_access` |
| 19 | Its access is a Janitor's (service, maintenance, crew); not Science | adaptation | tg card is robotics + janitor; SS3D's Science opens the whole wing |
| 20 | Controls need Service or Science while locked; starts on and locked | tg + adaptation | `cleanbot.dm` `req_one_access`; `_bots.dm` |
| 21 | No control panel: radial verbs, empty hand switches | adaptation | tg opens a bot UI |
| 22 | Keeps working unwatched | tg | `bots/bot_ai.dm` `RUN_WHILE_UNWATCHED` |
| 23 | Health 40, not solid, no stun, no self-heal, no air damage | tg | `_bots.dm`; scale from npcs.md §8 |
| 24 | Drops bucket, sensor, arm 50 %; no corpse | tg | `_bots.dm` and `cleanbot.dm` `explode()` |
| 25 | 1.5 m/s | taste (Q5) | SS14 `Resources/Prototypes/Entities/Mobs/NPCs/silicon.yml` `MobCleanBot` walks slower than crew |
| 26 | Not counted in the hostile cap; no bot cap | tg + SS3D | `bots/cleanbot/cleanbot.dm` sets none; npcs.md §8 (pets and rats don't count) |
| 27 | Examine uses /tg/'s three damage lines | tg | `_bots.dm` `examine` |
| 28 | Arm mesh | low-confidence (Q1) | owner's uncommitted art |
| 29 | Dragging cut | taste (Q6) | npcs system map: a `Draggable` blocks walkers and holds airlocks open |
| 30 | Other cuts: emag, EMP, PDA, pAI, knife, pests, trash, graffiti, speech, salutes, titles, renaming, blood switch, beacons built in a round | taste (Q7) | bots.md §7; SS3D has no emag or EMP |
| 31 | One root: the bot is an `NpcActor` with a mind from `Systems/Bots` | SS3D | npcs system map "A player-controlled creature would produce an `NpcIntent`"; TECH_DEBT §1.41 |
| 32 | Reuses `NpcHealth` with a `Stuns` flag; no `Draggable` | SS3D | npcs system map hooks |
| 33 | A welder gives back 16 health; no panel or unlock first | owner + tg | chat, 2026-12-17; `modules/mob/living/basic/bots/_bots.dm` `welder_act` |

## 6. Phases

**Blind** (no Unity), in order:
1. PR A: `mess-query`, `npc-mind-seam`, `door-walking`, `door-passers`, `bot-brain`, `bot-controls`, `bot-death-parts`.
2. PR B: `assembly-steps`, `cargo-pack`.
3. `system-map` with each PR.

**Rig** (Unity Editor, one visit):
1. PR A: `bot-prefab-art`, `bot-scenarios`.
2. PR B: `assembly-prefab`.

## 7. Done when

| Check | Lane | Tier | Todos |
|-------|------|------|-------|
| A: a Cleanbot placed on the map or spawned is there, on and locked | rig | scenario | bot-prefab-art, bot-controls |
| A: it goes to blood, vomit or oil in sight and removes it, leaving water and no wet film | blind, rig | EditMode, scenario | mess-query, bot-brain, bot-scenarios |
| A: with patrol on it moves about and opens an allowed airlock, not a restricted one | blind, rig | EditMode, scenario | door-walking, door-passers, bot-scenarios |
| A: a Service or Science ID switches, locks and unlocks it; without one, locked, it refuses | blind | EditMode | bot-controls |
| A: a welder repairs a damaged one | blind, rig | EditMode, scenario | bot-controls, bot-scenarios |
| A: destroyed, it drops a bucket, a sensor and sometimes the arm | blind, rig | EditMode, scenario | bot-death-parts, bot-scenarios |
| A: a remote client and a late joiner see on/off, the wipe and the door | rig | MPPM | bot-scenarios |
| A: it looks like a robot mopping | rig | hand test | bot-prefab-art |
| B: an empty bucket with a sensor and an arm to hand gives a Cleanbot; a filled bucket, or a part out of reach, is refused | blind, rig | EditMode, scenario | assembly-steps, assembly-prefab |
| B: cargo delivers the parts crate | blind, rig | AssetAudit, scenario | cargo-pack, assembly-prefab |

## 8. Risks

| Risk | Early sign |
|------|------------|
| Walking through doors stalls the mover or fights the proximity service's occupant tracking (it assumes `HumanInventory`) | a bot stuck at a door, or a door that never closes, in the door scenario |
| The mind seam in `NpcActor` changes creature behaviour | `NpcBrainTests`, `CarpScenarios` or `NpcWalkerScenarios` fail |
| Bots share the one path search per network tick with hunting carp | carp react late with several bots on the map |
| Door work is the largest part and could hold up PR A | `door-walking` and `door-passers` still open when the rest of A is done; they can ship as their own PR, patrol staying room-bound meanwhile |
| The Beepsky-named clips don't suit the body | seen at import; the brush spin is code-driven either way |

## 9. Implementation notes

- **One branch.** A and B were built together on `feature/cleanbot-build`, as asked (chat, 2026-12-17), not as two PRs.
- **Prefabs** were built by **SS3D → NPC → Run Cleanbot Recipes**, which covers both prefab todos.
- **Not yet done:** the scenarios and MPPM check (`bot-scenarios`), running any test, and playing it.
- **Sounds:** none while cleaning, as /tg/'s `cleaner` component plays none; sparks when damaged and destroyed.
- **Centring:** the bot drives onto the middle of the tile it cleans from, and gives that up after 2.5 s if something is in the way.
- **Beacons** are spawn markers of kind `PatrolBeacon`; the bot reads them through `IPatrolBeacon`, so a crew-built one plugs in there.
- **Station routes** (owner, 2026-12-17): Firststation and classic-ministation ship with one loop each round their hallways, placed with the Map Editor's own command and save. Neither map is a /tg/ import, so there were no source beacons to copy. The legacy ministation, kept for tests, has none.
- **Mess search** is `FloorMessSearch` beside `FloorLiquidSubSystem`, which is at the class-size cap. The wipe is `ServerMop` with no mop rather than a new `ServerWipeClean`.
- **One catalog entry:** the first build had a second, patrolling Cleanbot in the catalog (so two in the map editor's Creatures tab and `spawnnpc`); it is gone, and patrol starts on (owner, 2026-12-18).
- **Building** is one step of a new kind, `AssemblyRequirementKind.Nearby` (`AssemblyNearby` finds the parts), and ends in a new assembly outcome, `BecomeThing`, resolved by `AssemblySpawns`. The half-built assembly item the first build made is gone (owner, 2026-12-18); `CleanbotBuildScenarios` builds a bot from a bucket, a sensor in hand and an arm on the floor.
- **Controls** want an empty hand, so a held tool or weapon keeps its own click.
- **Arm mesh** (Q1): the engineering borg's arm and hand. To swap it, change `RobotArm` in `Tools/export_item_meshes.py`.
- **Clips:** the source's actions hold the arm at rest height, so `Tools/export_cleanbot.py` lays their movement over the saved pose, with the brush on the floor.
