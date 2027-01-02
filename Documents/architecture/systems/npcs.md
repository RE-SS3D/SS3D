> Code paths: Assets/Scripts/SS3D/Systems/Npc/, Assets/Scripts/SS3D/Systems/Navigation/
> Entry points: NpcSubSystem, NpcActor, NpcBrain, GridPathfinder, NpcPrefabBuilder
> Status: partial
> Verified: b8fc0bbd6 — 2026-12-30

# NPCs and navigation

## Overview

Creatures the server runs ([npcs.md](../../design/npcs.md)): the space carp, a hostile flyer; Ian and the corgi, pets that walk; rats, timid vermin; and the hostile rat, a walking hunter (§8). They come from admins (`spawn carp [count]`, the same as `spawnnpc`, `clearnpcs`, the [admin inspector](admin-inspector.md)) or a map marker (map editor, **Scripts → Creatures**); there is no random event yet. Plans and decision logs: [npc-foundation-carp](../../archive/plans/npc-foundation-carp.plan.md) (archived), [npc-ian-rats](../../plans/npc-ian-rats.plan.md).

**Every frame of an NPC's life is on the server.**
- `NpcSubSystem` is plain and process-wide (SystemsBootstrap). Once a server runs it subscribes to the `npc` channel of `SimulationClock`, which fires every network tick and stops while a world suspension (map load, import, restore) holds it. Its fires show as `SS3D.Clock.npc` in the Profiler and the `Server hitch` line. It has no Systems view, so the admin step doesn't step it; the map editor's pause holds the NPC clock (`Now`).
- Each tick it steps every awake NPC (`NpcActor.ServerStep`: mover, then bite).
- Five times a second, in turns spread over the ticks, each NPC thinks (`NpcActor.ServerThink`):
  1. `NpcPerception` gathers the valid people in sight from `HumanHealthController.ServerInstances`, with `VisionLineOfSight.HasSight` as the line of sight.
  2. The plain-C# `NpcBrain` state machine (Idle, Wander, Chase, Search, Stunned, Flee, Scurry, Migrate, Dead) turns that into an `NpcIntent`, by the profile's `Temperament`:
     - **Hostile** (carp, hostile rat): wanders and hunts. At or below `NpcProfile.FleeBelow` of its health it flees (`NpcSenses.HealthLost`) and keeps its target for later; once whole it hunts again.
     - **Pet** (Ian, corgi): potters by single tile steps (`StepChancePerSecond`), spins after its tail, barks, and never bites. A hit sends it into Scurry: running from the seen person nearest where the hit came from, by local steps, until 9 tiles away or 3 s unseen. Its idle steps keep off door tiles and the tiles beside them, and it steps out of a doorway it finds itself in.
     - **Timid** (rat): potters like a pet (no spin or bark), and Scurries by local steps from the nearest seen person within 3 tiles (`NpcBrainSettings.TimidFleeDistance`), or from where a hit came from, until nobody has been that close for 1 s (`TimidReleaseSeconds`). Cornered, it stays and faces them.
  3. The mover and the bite act on the intent.
- An NPC with no living person within 24 m sleeps. A carp on its way in (`NpcActor.ServerMigrate`, the event director's) stays awake until it arrives, sees someone or gives up. A bot that is on (`StaysAwake`) works on instead; with nobody living within 35 m (`WatchedRange`, as far as sight reaches, so no screen shows it) it thinks and moves only every fourth tick (`UnwatchedStride`), with a time step four times as long, so it covers the same ground. A player's own creature is never slowed.
- When the round goes back to Stopped, every NPC is despawned, corpses too.

**Catalog and cap:** `NpcCatalog` maps an id to a prefab plus `Variants`; `TryGet` picks one at random on every call, so each rat spawned is grey or brown. Only profiles with `CountsTowardCap` (carp, hostile rat) count toward `NpcSubSystem.MaxLiving` (30); pets and rats are uncapped (see Performance). Bots (`CountsTowardBotCap`) have their own cap, `MaxLivingBots` (60). `ServerSpawn` returns null past either; `HasRoomFor` asks first. A marker that finds the cap full logs one warning per round.

**Map markers:** on the server only, `NpcMapMarkers` keeps one NPC per `SpawnPointKind.Creature` marker in `TileSubSystem.SpawnPoints` from round Ongoing to Stopped: a marker added mid-round spawns at once, a removed one despawns its NPC, and a dead or cleared NPC isn't replaced until the next round.

**Clients only see the result.** They get:
- the transform, from a server-authoritative `NetworkTransform` on a kinematic body;
- `NpcHealth`'s health band (`SyncVar<byte>`, four steps, Dead included);
- ObserversRpcs for the bite's lunge, the flinch when hurt, a sound by id (the profile's clip arrays, ids in `NpcAudioTrackIds`: barks, the yelp, a rat's squeak) and a pat (`NpcActor.Petted`, which `NpcPetHeart` shows as a heart);
- the aggro sound, played through `AudioSubSystem` when `NpcProfile.AggroSoundIds` has a clip (the carp has none, as /tg/'s doesn't).

`NpcAnimationDriver` plays these on the model's Animator: `Speed`, triggers `Bite` and `Hit`, bool `Dead`. Nothing is predicted.

**Navigation** (`Systems/Navigation/`, depends on Tile only) is a tile-grid A*:
- `GridPathfinder` is 8-connected with no corner cutting. It gives up after 1500 tiles (`MaxNodes`) or on a path longer than 80 tiles. `Begin` and `Continue` carry one search out in parts.
- `TileNavGrid` reads `TileQueryService.TryGetOccupancy` live, once per tile per search. It applies `NavWalkability`: walls and shut doors block, and a flyer may cross space within 12 tiles of the map. A walker needs a plenum and is also blocked by `TileOccupancy.BlocksWalker`, which `TileOccupancyEvaluator` sets from a FurnitureBase tile object's `TileObjectSo.blocksWalkers` (not on a Draggable: those count where they stand). Tables, seats (not the diner booth) and floor vents leave it off, so walkers go under them (`WalkerBlockingAuditTests` holds the list). A **roller** (`NavMode.Roller`, the MULEbot) is a walker that fills its tile: `TileOccupancy.BlocksRoller` stops it at tables and seats too, set from `TileObjectSo.blocksRollers`.
- A walker grid also takes `extraBlocked`, `NpcFootprints.IsBlocked`: the cells under every `Draggable` (a locker dragged across the room, a crate, the bomb), read from collider bounds: at once for one that moved (after a `Physics.SyncTransforms`, or its colliders still stand where it was), and about once a second for the rest, as a part can move by itself (a locker's door). Measuring all of them every time was the server's largest single cost on Firststation (2026-12). A Draggable tile object counts only if its asset has `blocksWalkers`, so walkers still pass under an office chair, and a roller doesn't; creatures, dead or alive, never count. Navigation itself stays Tile-only.
- `NpcNavigator` shares one pathfinder and allows one search per tick (`MaxSearchesPerTick`, 30 a second). A roller's searches are long ones and go to `FarPathSearch` instead: 200 tiles of path, 12000 tiles read, 400 a tick, one search at a time. The mover stands still while it waits for the answer, and while there is no way (`NpcMover.HasNoWay`).
- Pets don't search at all: their steps are `NpcLocalStep` (best free neighbour, no corner cutting) over the navigator's `Walkers` area.
- The mover re-reads its next two path tiles every tick, so a door that shuts makes it re-path.
- **Breaking through** (npcs.md §4): while the intent has a target, the mover searches a second grid (`TileNavGrid` with `breaksThrough`) where closed doors, shut firelocks and glazed windows (`NavWalkability.IsBreakable`) pass at `BreakTileCost` (20 steps). A window frame with no glass (`TileOccupancy.IsEmptyWindowFrame`) is open to a flyer in every grid and closed to a walker. `INavGrid.BreakCost` carries that cost; `GridPathfinder` never takes a diagonal touching such a tile. When the next path tile is still shut, the mover waits on the tile before it and reports it (`TryGetObstacle`); `NpcActor` starts an obstacle bite on it every `NpcObstacles.BiteSeconds`, and `NpcObstacles.TryBite` applies `StructuralDamageSource.Creature` force to the piece `StructuralHitResolver` puts first (a shut firelock before its airlock, glass before its frame; `TryGetBiteTarget`), sized from that piece so the bite count matches /tg/ (`BitesToBreak`). The source isn't resisted. A target that refuses (indestructible) makes the mover give up on that way (`GiveUpOnObstacle` → `PathFailed`). While it waits at one, `NpcSenses.Breaking` keeps a Search from timing out.

**Being hit:**
- `NpcHealth` implements `Health/ICreatureHealth`, and `Health/ICreatureTraits` for the action lines and soft contact (kicked, proper name, solid). Weapons find it through `ZoneTargetResolver.TryResolveLivingTarget`, the nearest living thing on the ray, so a carp in front of a person takes the hit.
- The blast finds it through `SceneRegistry<ICreatureHealth>`, corpses included: `ServerApplyBlast` gibs it at force `NpcHealth.BlastGibForce` (100) and does brute below that.
- Fire: `NpcAirExposure` burns it once a second while its tile's gas is alight, even one that needs no air; `FloorFireIgnition` (burning floor liquid) and `NapalmSubSystem` set it alight through `Ignite(ICreatureHealth)`. `ICreatureHealth.CanBurn` is false for a corpse and for a machine (`INpcMind`).
- `NpcStun` holds the stamina pool and the stun/immunity rules.
- `NpcHealth.ServerTick` heals `RegenPerSecond` once `RegenDelay` has passed since the last brute or burn (/tg/ regenerator), and moves the band with it.
- On death, `NpcHealth` moves every collider to Ignore Raycast with `excludeLayers` full, so a corpse blocks nothing, and `IDragLock` releases its `Draggable` ([dragging](dragging.md)). The collider stays on: `RopeDrag` sweeps it for walls.

**Walkers** (`NpcProfile.NavMode` Walker): the same mover (`NpcMover`) keeps them at y = 0, or on top of a conveyor belt (`DeckSteps`), alive or dead, carries them on running belts (`BodyCarriers.MoveAt`), and implements `IFlingTarget` so a mass driver throws living creatures into space too (substepped on the flyer clearance grid, staying awake until at rest), with no straight-flight fallback and no breaking through unless `BreaksObstacles`. A creature that isn't `Solid` skips `NpcCrowd` both ways. One that needs air (`AtmosDamagePerSecond` > 0) takes that much brute each second its tile reads Danger (`AirHazard.TileIsDangerous`), timed by `NpcAirExposure` on `NpcSubSystem.Now`. A walker looks and bites from 0.2 m up, so its lines of sight don't skim the floor.

**Rats** aren't `Solid`: besides skipping `NpcCrowd`, they report `ICreatureTraits.IsSolid` false, so `BodySoftContact` doesn't push people off them, and their prefabs get no `AirlockDoorwayBlocker` and no `Draggable` (which would also hold an airlock). `NpcActor.ServerStep` squeaks (`SqueakSoundIds`) when a body's feet come within 0.3 m (edge-triggered, 1 s apart), and every hit or death squeaks too. A creature with a `CorpseItem` plays Death over `NpcActor.DeathClipSeconds` (2 s; the controller sets the state's speed) and lies still until `CorpseItemSeconds` (2.5 s on `NpcSubSystem.Now`), then the server spawns the item (an `ObjectAssetReference`, through `ItemSubSystem.SpawnItemAtRest`) at the corpse's place and yaw and despawns the NPC. `NpcMapMarkers` keeps the marker's entry, so it isn't refilled this round. The items are `DeadRatGrey`/`DeadRatBrown` (Tiny, 0.2 kg), meshes baked from each model's last Death frame by `RatPrefabRecipe`.

**Petting:** `NpcPetInteraction` is the help-intent, empty-hand interaction on a living creature. Its action line is "X pets the corgi" or "X pets Ian" (`NpcProfile.ProperName`, which also keeps the name's capital in action lines). On a Pet it plays the heart and, one time in three, the happy bark. An unarmed harm hit on a creature reads "hits", on a pet "kicks".

**Biting:** `NpcBite` calls `MeleeHitInteraction.ServerApplyLivingHit` with the profile's `Bite` (a `MeleeWeaponProfile`: the carp's `CarpBite`, the hostile rat's `RatBite`, 8 slash) on a zone picked by weight from its `BiteZones`, or its `DownedBiteZones` on someone lying Downed when it has them (the hostile rat: a standing person's legs, the carp's spread on someone Downed), then sends the victim's client `TargetBitten`, which raises `NpcActor.LocalPlayerBitten`; the HUD's `BittenChip` shows it.

## Start here

- `Systems/Npc/NpcSubSystem.cs` — tick loop, think turns, sleep, spawn/clear, round-stop cleanup
- `Systems/Npc/NpcActor.cs` — one NPC: senses → brain → mover/bite; RPCs, logs
- `Systems/Npc/NpcBrain.cs`, `NpcBrainTypes.cs` — decisions, pure; `NpcLocalStep.cs` — one-tile steps for pets
- `Systems/Npc/NpcFootprints.cs` — where Draggables block walkers
- `Systems/Npc/NpcPetInteraction.cs`, `NpcPetHeart.cs`, `NpcAudioTrackIds.cs`, `NpcAirExposure.cs` — petting, the heart, barks, bad air
- `Systems/Npc/NpcMover.cs`, `NpcClearance.cs`, `NpcCrowd.cs` — path following, walker steps, re-path rules, straight-flight fallback, easing turns, separation, stuck, corpse sink; staying out of solid tiles
- `Systems/Npc/NpcHealth.cs`, `NpcStun.cs`, `NpcHealthBand.cs` — health, stun, bands, corpse
- `Systems/Npc/NpcBite.cs`, `NpcBiteZones.cs` — the bite, at a person or at an obstacle
- `Systems/Npc/NpcObstacles.cs` — what a creature bites through, bites per kind, the structural hit
- `Systems/Npc/NpcProfile.cs`, `NpcCatalog.cs` — per-kind numbers; the spawnable list (`Assets/Resources/NpcCatalog.asset`)
- `Systems/Npc/NpcSpawnPalette.cs` — hands the catalog to the map editor's Creatures palette (`MapEditorSpawnCatalog.SetCreatureSource`)
- `Systems/Navigation/GridPathfinder.cs`, `TileNavGrid.cs`, `NavWalkability.cs`
- `Systems/Npc/Editor/NpcPrefabBuilder.cs` — builds a creature from an `NpcPrefabSpec`: profile, Animator controller, examine text, prefab, FishNet and catalog registration. `SpaceCarpPrefabRecipe.cs` (carp, `Art/Models/Entities/Creatures/Aliens/Xenobiology/SpaceCarp.fbx`) and `CorgiPrefabRecipe.cs` (Ian and corgi, `Art/Models/Entities/Creatures/Animals/Mammals/Corgi/Corgi.fbx`, one shared controller) and `RatPrefabRecipe.cs` (rat and hostile rat in grey and brown, `.../Mammals/Rat/RatGrey.fbx`, `RatBrown.fbx`, one controller; the dead rat items through `ImportedItemPrefab`) are specs on it (**SS3D → NPC → Run All NPC Prefab Recipes**)
- `Systems/IngameConsoleSystem/Commands/SpawnNpcCommand.cs`, `ClearNpcsCommand.cs`

(Paths under `Assets/Scripts/SS3D/`.)

## Extension points

**Consumers depend on small hooks they own, never on Npc** (SystemsFolderCycleTests):
- Vision's `VisionCulledBody` hides a non-Entity body out of sight.
- Furniture's `AirlockDoorwayBlocker` holds an airlock open.
- Health's `ICreatureHealth` is the damage sink; `ICreatureTraits` says how lines and bodies treat it (kicked, proper name, solid).
- Tile's `MapEditorSpawnCatalog` takes the palette and its icons from `NpcSpawnPalette`.

**A new creature:**
- Write a recipe like `CorgiPrefabRecipe`: an `NpcPrefabSpec` for `NpcPrefabBuilder`, whose `InitProfile` sets the profile's numbers the first time. Its catalog entry alone puts it in the map editor's Creatures palette, named after its profile's `DisplayName` in title case and drawn with its entry's `Icon` (`NpcSpawnPalette`; none: the tab's piranha, as the carp). What differs between creatures is data on the profile, never a switch to edit: the bite (`Bite`, `BiteZones`, `DownedBiteZones`), the corpse item and its sounds (clip-id arrays, one at random, ids in `NpcAudioTrackIds`).
- A walker sets `NavMode.Walker` on its profile; a new solid furniture asset needs `blocksWalkers` (or a place on the audit's pass list, and then `blocksRollers` unless it lies flat).

**A machine that isn't a creature** implements `INpcMind`: `NpcActor` hands it thinking, hits and destruction ([bots](bots.md)). State every NPC of a kind shares (which tile each bot is heading for) is `NpcSubSystem.Shared<T>()`, dropped when the round or server stops, not a static.

**A player in a creature** ([observer.md](../../design/observer.md) §5): `CreatureBody` on every NPC prefab is the `Entity` a mind fits in ([entities](entities.md)). The prefab builder adds it, with the `ViewPoint` the player hears and looks from.

- The owner's `CreatureInput` sends a way to go and a bite (`CmdDrive`, `CmdBite`); the server bounds both (`CreatureSteering`), so there is no prediction.
- While a player is in (`CreatureBody.IsDriven`), `NpcActor` skips the brain, or a bot's `INpcMind`, and hands the way to `NpcMover.SetDrive`. The mover keeps its speeds, clearance and crowding. A click bites whoever is nearest that way within 60°, through the same wind-up and damage.
- It never sleeps, and doors that need no access open for it (`IAirLockPasser`).
- Death and every despawn (`NpcSubSystem.ServerDespawn`: `clearnpcs`, a removed marker, round end) leave the player a ghost.
- **Gib and dust** (`Entity.TryServerGib`, `TryServerDust`, [entities](entities.md)) go through `CreatureGibbing`. Each kills
  first, then marks the actor gone (`NpcActor.IsGone`, `ServerLeaveNoRemains`), so no corpse item comes. A creature's gib
  sends a `GibBroadcast` scaled by its collider box over a person's (`Share`, [health-gib](health-gib.md)), pours that
  share of a person's blood and despawns 1.5 s later. A machine's (an `INpcMind`) is its death: it falls apart into its
  parts at its next step. Dust leaves ash (`HumanDusting.LeaveAsh`) and despawns at once, so a machine drops no parts.
- **The engineering borg** is catalog id `borg`: an `NpcActor` with `CreatureBody`, run by `BorgMind` (`Bots/`), which
  stands it still, opens every door (`IAirLockPasser` with every access bit) and drops two robot arms when destroyed.
  `BorgLook` sets its Animator's `Power` while a player is in it; the model and Animator sit under `Visual`. The prefab is
  hand-made, not a recipe's.
- A disconnect gives the creature back to its brain until the player returns (`EntitySubSystem.TryReclaimEntity`).
- The borg speaks and uses its built-in radio: it carries `LocalSpeechEmitter` and `BuiltInRadio` ([chat-audio-screens](chat-audio-screens.md)). Any body with the emitter can.
- Not there: a creature HUD (the human one is hidden), speech for the other creatures, using or picking anything up.

## Tests

- EditMode (`Tests/EditMode/Npc/`):
  - `GridPathfinderTests`: walls, doors, corners, space, caps, worst-case timing; breaking through doors and windows, going round when it's short, no corners through a breakable tile; an empty window frame passes a flyer, not a walker; `BlocksWalker` furniture and `extraBlocked` cells stop a walker, a table doesn't.
  - `NpcBrainTests`: includes fleeing, healing back to the hunt, and a search held open while it bites a door; a pet runs from its attacker and stops at 9 tiles, keeps off door tiles, steps out of a doorway and stays put when boxed in.
  - `NpcObstacleTests`: bites to break the real airlock, firelock, window and reinforced window assets, none for the frame and walls; a shut firelock alone in a doorway is breakable and takes the firelock's count, in front of an airlock too; the last bite breaks it; a creature bite isn't resisted.
  - `NpcRulesTests`: stun, bands, target validity, bite zones, bad-air damage once a second, footprints skip creatures.
- AssetAudit `WalkerBlockingAuditTests`: every non-draggable FurnitureBase asset blocks walkers or is on the pass list, and nothing else does.
  - `CarpBiteOutcomeTests`: Downed in 4–9 chest bites, pinned with the owner (measured: 9).
- Scenarios (`validate.sh --steps scenarios:Combat`, `CarpScenarios`):
  - chase through the test room's open airlock and bite an undressed dummy;
  - a shut airlock keeps the carp out;
  - knife and pistol kill it, and the corpse blocks nothing;
  - a zero-spread shot through `RangedHitscanResolver` hits the dummy, and the carp instead once it's on the line;
  - a taser stuns it, then it chases again;
  - `spawnnpc` / `clearnpcs`;
  - a map marker brings one carp and takes it away again;
  - a bite shows the HUD's bitten chip, which fades;
  - three carp after one person stay apart and still get at them; a living carp pushes a body out, a dead one doesn't, and only a dead one can be dragged;
  - the map editor's pause holds a carp, and resuming lets it go;
  - a carp in space bites through the test room's west window (a single-piece `SteelWindow`) and comes in;
  - a carp stabbed below half flees, heals after 6 s, and comes back for the host once whole.
- Scenarios (`scenarios:Combat`, `NpcWalkerScenarios`): Ian runs from a hit round a locker dragged into his way; holds the airlock open but steps out of its doorway; a pat gives the line and the heart; three pistol rounds kill him into a draggable corpse on the floor; a vented room hurts him.
- Scenarios (`scenarios:Respawn`, `EntityControlScenarios`): the host in a carp swims, bites a dummy it clicks at and not one it doesn't, and is a ghost when it dies; `transform`, `control` and `spawn` with bodies. `mppm:creature-control` (`CreatureControlAutomation`): a remote player turned into a rat walks it with keys and stops it, on its screen and the server's, and is a ghost when it dies. Gib and dust: a gibbed carp leaves no corpse and can't burst twice, a rat dusted from the inspector leaves ash, a gibbed Cleanbot drops its bucket and sensor and a dusted one none, a person dusted is a ghost. The borg stands still with nobody in it, walks for its player and breaks into two arms when it dies. EditMode `CreatureControlTests`: the way's bounds, who a bite takes, kind names, that every catalog prefab has its `CreatureBody` and `ViewPoint`, the borg prefab's server mover, mind and Animator, and the burst's scaling.
- `mppm:npc-budget` (`NpcBudgetAutomation`, on demand): the cost table under Performance, logged as `[npc-budget]`.

## Performance

Measured with `mppm:npc-budget` (`NpcBudgetAutomation`, `npc_budget <id> <count> <seconds>`): creatures spawned on
the ~80 open tiles around the host on Firststation, all awake, one remote client, in the editor (dev overhead; compare
runs with each other, not with a release build). The `npc` channel's time per server tick, 2026-12-12, after the crowd fix:

| Awake | Corgis (walk, pet) | Rats (walk, timid) | Hostile rats (walk, hunt) | Carp (fly, hunt) | Sent: corgis / rats / hostile rats / carp |
|---:|---:|---:|---:|---:|---:|
| 10 | 0.30 ms | 0.32 ms | 0.44 ms | 0.38 ms | 9 / 10 / 18 / 16 KB/s |
| 30 | 0.81 ms | 0.55 ms | 1.33 ms | 1.16 ms | 15 / 13 / 29 / 28 KB/s |
| 60 | 2.0 ms | 1.03 ms | 2.9 ms | 3.6 ms | 20 / 17 / 49 / 47 KB/s |
| 100 | 4.3 ms | 1.41 ms | 4.7 ms | 5.0 ms | 33 / 24 / 67 / 68 KB/s |

Rerun with rats 2026-12-12, every player invincible (100 hostile rats killed the remote client in the first try).

- About 30–50 µs per awake creature, a tick at 30 Hz. A sleeping one (nobody within 24 m) costs only its distance check.
- The rise per creature with the count is the test packing up to 100 into ~80 tiles: each one's crowd is denser. Before
  the fix every solid creature gathered every other one each tick (`GatherCrowd`), 6.5–6.8 ms at 100.
- Rats cost about 14 µs each at 100: they skip the crowd entirely and never search a path. A hundred rats are cheaper than thirty carp.
- Hunters send most: their transforms change every tick. Corpses and sleepers send nothing.
- `MaxLiving` (hostiles) is cap enough for these numbers. Bots needed one of their own: they never sleep, and a stress test on the live server (2026-12-27) spawned them by the hundred. 63 ran at 60 fps, 413 at about 40, 482 at 1.7, 1,234 at 0.3. What each one costs there hasn't been profiled.

## Pitfalls

- **Go by `NpcMover.Position`, not the body or the transform, between ticks.** The body moves at the next physics step, and on a slow frame several ticks run before one. Going by the body made each tick undo the last, and creatures on one spot never came apart (2026-12-30).
- **A crowded creature passes a path tile from up to 1 m away.** Within 0.25 m only, a school whose members share a path jams round the tile one of them is on.
- **A creature's collider is for hits, not for blocking.** The bodies are kinematic, and a walking person's controller skips Characters (body-network Decision 21). `NpcCrowd` keeps creatures off each other and off people; `BodySoftContact` pushes people off living creatures. Ignore Raycast isn't free passage either: people still collide with it (a corpse blocked them until 2026-12-11).
- **A creature without a `ViewPoint` is deaf.** `LocalSpeechListener` and `TypingBubbles` give a viewer with none nothing to hear. The prefab builder makes one; an NPC prefab built any other way needs it too (found 2026-12-21, before any player was in one).
- **Despawn a creature through `NpcSubSystem.ServerDespawn`.** `ServerManager.Despawn` on one with a player in it destroys their body and leaves the mind in nothing.
- **Scenario teardown despawns NPCs.** A carp left alive hunts the next scenario's host and throws off timing tests: `ScenarioFixture.DespawnScenarioObjects` handles `NpcActor`. Hit 2026-12-11.
- **Hover height is absolute.** The floor is at y = 0 (`TileQueryService.TileToWorld`), and the profile's heights are measured from it. A map with floors at other heights needs the mover to read the floor's height.
- **Physics can't keep the mover out of walls.** Walls and tables are both on Default, and no prefab uses the `Walls` layer, so a cast on Walls hits nothing (carp flew into walls, 2026-12-11) and one on Default sticks over every table. `NpcClearance` asks the tile grid instead, every tick.
- **A step can be longer than the body.** A rat run by a player goes 0.167 m a tick on a 0.15 m radius, so its middle lands inside the wall. `NpcClearance.Keep` leaves alone only the tile the middle was in before the move (`from`), for a door that shut on it; it once excused the tile it had just entered, and rats ran through every wall (playtest 2026-12). Always pass `from` for a move.
- **An open tile isn't an open way in.** A glass pane closes one side of a tile that is otherwise floor, so `IsPassableNow` says yes on both sides of it. Anything that moves a creature must also ask about the side between the two tiles: `NpcNavigator.IsSealedNow`, or `NpcLocalStep.IsSealedStep` for a step that may be diagonal. Anything else that reaches across a tile's side (a bot's mop, a carried machine) asks `TileCrossing`. `NpcClearance` holds the body off the glass, player-driven creatures included.
- **The brain thinks five times a second, the body moves thirty.** Anything the mover steers by must be read live (the quarry's transform), or it turns and stops in bursts.

- **Time creatures by `NpcSubSystem.Now`, not `Time.time`.** The map editor's admin pause stops `HandleTick` and that clock together (polled from `MapEditorSubSystem.SimulationPause`, because Tile can't reference Npc). A `Time.time` stun or wind-up would run out while paused. Markers stay live, and the sim bar's Step doesn't move creatures.
- **The controller isn't rebuilt on a rerun.** `SpaceCarpPrefabRecipe` keeps an existing `SpaceCarpAnimator.controller`, so its GUID survives. After changing clips, speeds or the bite wind-up, delete it and rerun.

- **A cornered flight isn't an unreachable target.** The mover's `PathFailed` from fleeing reaches the brain on the tick it stops fleeing; read as "no way to the target", it dropped the host for 10 s (2026-12-12). The brain clears it on that tick.
- **Dragged tile objects keep their tile registration** (`DraggedFurniture`), so occupancy still has a dragged locker at home. Walkers read where it stands from `NpcFootprints`, never from occupancy.
- **A corpse item swap is a despawn and a spawn.** Anything holding an `NpcActor` (a marker entry, a test) finds it destroyed a second after a rat dies; compare with `== null`, not a cached `IsDead`.
- **A gibbed or dusted creature must leave no corpse item.** `HandleServerDied` schedules the swap; `CreatureGibbing` calls `ServerLeaveNoRemains` after the kill, or a rat burst into blood would also turn into a dead rat 2.5 s later.
- **A dead machine is gone at its next step.** Its `INpcMind.ServerDestroyed` runs then and the body despawns, so gibbing a dead bot is refused ("already falling apart"); dusting one still despawns it first, before the parts.
- **A shared controller is built from the first spec's profile.** The rats' blend thresholds and Death speed come from the grey rat's profile; the hostile rat's 3.5 m/s chase blends Walk toward Run against the timid rat's 5 m/s threshold.
- **Sleeping NPCs take no bad-air damage.** Air is checked in `ServerThink`, which a sleeping NPC (no living person within 24 m) skips: Ian in a vented room nobody is near lives until someone comes.
- **The examine name lower-cases in action lines** ("pets the corgi") unless the creature's `ICreatureTraits.HasProperName` (2026-12-12: the client read "pets ian.").
- **One door-test delegate per access set.** `NpcNavigator` keeps a grid for each `(NavMode, breaksThrough, opensDoor)`, keyed by the delegate itself: a mind that builds a new `OpensDoor` lambda per bot or per think gets a grid each time. Keep one static delegate per access set, as `BotAccess.OpensDoor`.
- **Glass panes aren't bitten yet,** though npcs.md §4 wants it (owner, 2026-12-25: later, not with the panes). The search that breaks through things treats a pane's side as closed, as the plain one does.
- **Glass panels on grilles aren't bitten.** `DualGridGlassPanelGrille` is a wall in occupancy but not named a window, so `IsBreakable` skips it: a carp treats it as a wall. Only doors and the steel windows' glass are breakable; their empty frames are simply open to a flyer.

## Depends on / Used by

- **Depends on:**
  - [tile](tile.md) (occupancy)
  - [health](health.md) (`HumanHealthController`, `ICreatureHealth`)
  - [combat](combat.md) (`ServerApplyLivingHit`, `CarpBite`)
  - [structural-destruction](structural-destruction.md) (`TryApplyStructuralDamage`, `StructuralDamageSource.Creature`)
  - [fov](fov.md) (`VisionLineOfSight`, `VisionCulledBody`)
  - [action-messages](action-messages.md)
  - [audio](audio.md)
  - [atmospherics](atmospherics.md) (`AirHazard`)
  - [interactions-runtime](interactions-runtime.md) (petting)
  - [dragging](dragging.md) (`Draggable`, `IDragLock`)
  - [rounds-lobby](rounds-lobby.md) (round state)
- **Used by:** [ingame-console](ingame-console.md) (`spawn`, `spawnnpc`, `clearnpcs`); [entities](entities.md) (`EntityKinds`, `CreatureBody`); combat, the blast and airlocks through the hooks above

## Related docs

- Design: [npcs.md](../../design/npcs.md)
- Plans: [npc-foundation-carp](../../archive/plans/npc-foundation-carp.plan.md) (archived), [npc-ian-rats](../../plans/npc-ian-rats.plan.md)
- Catalog: [expected-content.md](../../milestones/expected-content.md) U40, U41

