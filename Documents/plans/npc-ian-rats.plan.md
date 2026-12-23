---
name: Ian and rats on a walking mover
overview: The second and third kinds of server-run creature, on a walking mover built from the carp's. Ian the corgi (and a generic corgi) potters about, can be petted and killed; rats scurry from people and die into a small item; an admin- or map-placed hostile rat hunts and bites legs. Walkers keep to floors, go round furniture (dragged lockers included) and under tables, and suffer bad air.
todos:
  - id: prefab-builder
    content: "blind, PR A — pull NpcPrefabBuilder out of SpaceCarpPrefabRecipe (model import, Animator controller kept by GUID if present, colliders, NetworkObject + NetworkTransform, profile, examine, NpcCatalog + MapEditorSpawnCatalog.Creatures registration). SpaceCarpPrefabRecipe becomes a thin caller. First commit of PR A, reviewable alone"
    status: completed
  - id: profile-fields
    content: "blind, PR A — NpcProfile gains Temperament {Hostile, Timid, Pet}, Solid (default true), BreaksObstacles (default true; walkers false), CountsTowardCap (true for hostiles), CorpseItem (item prefab or null), AtmosDamagePerSecond (0 = immune; walkers 1.6), BarkSoundIds/HappySoundIds/SqueakSoundIds clip arrays, a Bite MeleeWeaponProfile and weighted BiteZones (data, no per-creature switch; review of #1766); wander pacing (idle seconds, StepChancePerSecond 0.05, SpinChancePerSecond 0.02) into NpcBrainSettings per profile. Carp profile values unchanged"
    status: completed
  - id: nav-walker
    content: "blind, PR A — TileObjectSo.blocksWalkers (default false); TileOccupancy.BlocksWalker set by TileOccupancyEvaluator from the FurnitureBase layer; NavWalkability Walker branch also refuses BlocksWalker (BlockedEdges and the Flyer branch untouched). INavGrid/TileNavGrid take an optional Func<Vector2Int,bool> extraBlocked from the caller, so Navigation stays Tile-only"
    status: completed
  - id: npc-footprints
    content: "blind, PR A — Npc/NpcFootprints: cells covered by SceneRegistry<Draggable> transform bounds (lockers, crates, canisters, the bomb), skipping any Draggable on a dead ICreatureHealth root (a corpse blocks nothing, npcs.md §2); rebuilt at most once a tick, only when a walker asks. NpcNavigator passes it as extraBlocked to Walker grids, and IsPassableNow uses it, so a dragged locker blocks from the tick it arrives"
    status: completed
  - id: mover-walker
    content: "blind, PR A — NpcFlyerMover gets the Walker mode (class rename waits, see rename-mover): y = floor 0, corpse lies at 0, no straight-flight fallback, BreaksObstacles gates the break-through grid. Adds a local step (best passable 8-neighbour without corner cutting, toward or away from a point) used for Pet/Timid idle steps and Scurry; Pet/Timid never call A*. Non-solid creatures skip NpcCrowd both ways"
    status: completed
  - id: brain-temperaments
    content: "blind, PR A (Timid in PR B) — NpcBrain reads Temperament. Hostile: today's machine. Pet: Idle with a 5%/s one-tile step and a 2%/s tail-chase spin; on WasHit it Scurries from the attacker (HitFrom, then the attacker's position while seen) at run speed 3 until 9 tiles away or 3 s unseen, never searches or bites (owner 2026-12-12; /tg/ DEFAULT_BASIC_FLEE_DISTANCE 9); never steps onto or stops on a door tile or a tile orthogonally next to one, and steps off one at the next think when a free neighbour exists (stays put if none). Timid: new Scurry state with Danger = nearest seen person within 3 tiles or HitFrom; releases after 1 s with nobody within 3; cornered = stays and faces the danger. WasHit → Search stays Hostile-only"
    status: completed
  - id: pet-interaction
    content: "blind, PR A — Npc/NpcPetInteraction: the help-mode primary interaction on a living creature with an empty active hand (Downed allowed, reach rules as any hand verb); action message 'X pets <name>' to onlookers; Pet temperament adds ObserversRpc PetReaction (heart effect + 33% happy bark, 1 s cooldown). Unarmed harm hit line reads 'kicks' on a Pet creature, 'hits' otherwise"
    status: completed
  - id: ian-sounds
    content: "blind, PR A — import SS14 CC0 dog_bark1–3 and small_dog_bark_happy (Resources/Audio/Animals, attributions into the audio credits); ObserversRpc random bark at 1%/s (/tg/ BB_SPEAK_CHANCE 1), pitched-up bark as the hurt yelp. Clip ids in NpcAudioTrackIds, set as arrays on the profiles"
    status: completed
  - id: atmos-damage
    content: "blind, PR A — walkers with AtmosDamagePerSecond > 0 sample their tile once a second on NpcSubSystem.Now (AtmosAreaSampler.TrySampleTile, as HumanHealthController) and take that brute per second while AirHazard.Evaluate(sample) is Danger. Paused with the editor pause; sleeping walkers aren't sampled (Pitfall)"
    status: completed
  - id: catalog-caps
    content: "blind, PR B — NpcCatalog entries get Variants (NpcActor[]); TryGet keeps its signature and returns a random variant (UnityEngine.Random, server only, no determinism needed). NpcSubSystem: only creatures with CountsTowardCap count toward MaxLiving 30 (carp + hostile rats, as today); rats, Ian and corgis are uncapped until perf-capture shows a need (owner 2026-12-12). Marker overflow past the hostile cap logs one warning per round"
    status: completed
  - id: rats-behaviour
    content: "blind, PR B — rat profile: Timid, Solid false, 8 health, cruise 1.5, flee 5, CountsTowardCap false, CorpseItem DeadRat(colour). Squeak: server checks in ServerStep whether a spawned player's root enters 0.3 m (edge-triggered, 1 s cooldown) and on hit/death → ObserversRpc npc.rat.squeak (SS14 CC0 mouse_squeak). BodySoftContact skips non-solid creatures"
    status: completed
  - id: dead-rat-swap
    content: "blind, PR B — on death a creature with CorpseItem plays Death, then lies still to 2.5 s (NpcSubSystem.Now; was 1 s, see decision 46), then the server despawns the NPC and spawns the item at its transform. NpcMapMarkers keeps its _spawned entry (null NPC), so the marker isn't refilled this round. DeadRat: Tiny, 0.2 kg, hold style Soda (ItemSizeWeightTable, HoldStyles rows)"
    status: completed
  - id: hostile-rat
    content: "blind, PR B — hostile rat profile: Hostile, Solid true, 24 health, cruise 1.5, chase 3.5, vision 7, leash 14, no flee, no regen, BreaksObstacles false, CountsTowardCap true. MeleeWeaponProfile.RatBite 8 brute Slash; bite windup 0.3, cooldown 2 s, reach 0.9; zones legs 50/50 on a standing person, chest 40 / arms 30 / legs 30 on a Downed one. Bitten chip names the creature from DisplayName"
    status: completed
  - id: recipes-code
    content: "blind, PR A (corgi) / PR B (rats) — CorgiPrefabRecipe (Ian, corgi: Corgi.fbx, Speed blend Idle/Walk, Attack→Bite unused, Hit, Death→Dead) and RatPrefabRecipe (RatGrey/RatBrown × rat/hostile rat, hit capsule ~0.3 m on Characters; DeadRat item prefabs from the Death end pose via SkinnedMeshRenderer.BakeMesh), on NpcPrefabBuilder; examine texts per decision 29; the palette picks rat and hostilerat up from their catalog entries (NpcSpawnPalette, #1762 review)"
    status: completed
  - id: editmode-tests
    content: "blind — GridPathfinderTests (walker blocked by BlocksWalker, passes under a table, extraBlocked cell, flyer grid unchanged by BlocksWalker); NpcBrainTests (Pet ignores hits, Pet steps avoid door-adjacent tiles and leave one, Pet stays when boxed in; Timid scurry from nearest, from HitFrom, release after 1 s, cornered); NpcRulesTests (atmos Danger damage, hostile rat zones standing/Downed, rat dies to one fist, two batons, only CountsTowardCap creatures count; Pet scurries from its attacker to 9 tiles and stops); NpcFootprints skips a corpse; AssetAudit WalkerBlockingAuditTests: every non-draggable FurnitureBase TileObjectSo is blocksWalkers or on the pass list (tables, chairs, beds), and no Draggable tile object has blocksWalkers"
    status: completed
  - id: docs
    content: "blind — npcs.md §8 and revisions (done on this branch); system map: walker, temperaments, footprints, caps, corpse items, fix '2 searches per tick' to 1, Pitfalls (sleeping walkers take no atmos damage; dragged tile objects keep registration, so footprints read transforms); catalog U41 SS3D column; INDEX coverage"
    status: completed
  - id: art-import
    content: "rig — copy SS3D-Art-main Assets/Models/Entities/Creatures/Animals/Mammals/Corgi-Unity and Rat-Unity into Assets/Art/Models/Entities/Creatures/Animals/Mammals/Corgi and Rat; import settings (rig Generic, clips Idle/Walk/Run/Attack/Hit/Death, loop flags)"
    status: completed
  - id: run-recipes
    content: "rig — run SS3D → NPC → Run All NPC Prefab Recipes; carp prefab, SpaceCarpAnimator.controller and profile show no git diff (prefab-builder proof); set blocksWalkers on solid non-draggable furniture assets until WalkerBlockingAuditTests passes; audio entries"
    status: completed
  - id: scenarios
    content: "rig — NpcWalkerScenarios under scenarios:Combat: Ian walks round a locker dragged into his path; Ian holds an airlock but never idles in its doorway; petting line + heart; Ian dies to 2 pistol shots and leaves a draggable corpse; a rat passes under a table; a rat flees the host to 3 tiles; a rat dies to one punch and leaves a DeadRat; a pistol kills a rat on the floor at 2 m; a hostile rat bites an undressed dummy's leg; a walker in a vented room loses health"
    status: completed
  - id: mppm-walkers
    content: "rig — mppm:walkers (removed 2026-12-19, with CarpAutomation): a remote client sees the pet line and heart and the rat's death swap; after rejoining, the DeadRat item is there and the NPC isn't"
    status: completed
  - id: perf-capture
    content: "rig — measure what NPCs cost (owner 2026-12-12: prove it rather than set a cap): server tick time and client bandwidth on Firststation with 10, 30, 60 and 100 awake rats, plus the same counts of carp, pinned clocks (perf-capture-method). Record per-NPC cost in the system map; a cap or a distance ObserverCondition only if the numbers call for it. Done for corgis and carp 2026-12-12 (npcs.md Performance; crowd gather fixed); rerun with rats in PR B"
    status: completed
  - id: hand-test
    content: "rig — owner: Ian on a map marker feels right (pace, spin, barks, petting); rats read at floor level and are hittable with the mouse. Ian done 2026-12-12; rats pending"
    status: in_progress
  - id: rename-mover
    content: "blind, PR A, after RE-SS3D/SS3D#1762 merges (merged 2026-12-12) — rename NpcFlyerMover → NpcMover (file, class, docs) as the last commit"
    status: completed
---

# Ian and rats on a walking mover

## Implements

- Catalog row **U41** in [expected-content.md](../milestones/expected-content.md); slice L9 of [crew-life.md](../milestones/crew-life.md).
- Design: [npcs.md](../design/npcs.md) §8 (new), with §1 intro, §2 corpse rule and Out of scope revised on this branch (see Design changes).
- Builds on [npc-foundation-carp](../archive/plans/npc-foundation-carp.plan.md) and the [NPC system map](../architecture/systems/npcs.md).
- Deviates from /tg/ in two places, both recorded as adaptations: walkers pass under tables (Ian too, where /tg/ blocks dogs), and a dead hostile rat or Ian keeps the carp's corpse rule while a timid rat becomes an item (as /tg/).

## Starting state

- `Systems/Npc/` runs one creature, the space carp. `NpcBrain` is hostile only; `NpcFlyerMover` hovers and paths on `Systems/Navigation/` (tile A*, `NpcNavigator.MaxSearchesPerTick = 1` at 30 Hz).
- `NavMode.Walker` exists in `NavWalkability` (needs a plenum, no space, no empty window frame) but nothing uses it. Tile occupancy knows walls, doors and windows, not furniture.
- Lockers, crates and canisters are `Draggable`; dragged tile objects keep their tile registration (`StructuralDamage/DraggedFurniture.cs`).
- Art: `SS3D-Art-main/.../Mammals/Corgi-Unity/Corgi.fbx`, `Rat-Unity/RatGrey.fbx`, `RatBrown.fbx`, each rigged with Idle, Walk, Run, Attack, Hit, Death. Not yet in the repo.

## Owner questions

Answered by the owner on 2026-12-12; none remain open.

1. **Rats:** both a timid rat and an admin/marker-only hostile rat. Agreed.
2. **Ian when hurt:** he runs off from his attacker (not /tg/'s stay-put). Todos: `brain-temperaments`, `profile-fields`.
3. **Tables:** Ian and rats go underneath. Agreed.
4. **Rat speed:** uncatchable at 5 m/s. Agreed.
5. **Cable chewing and roundstart rats:** later, with cable cutting. Agreed.
6. **Caps:** no new rat cap; `perf-capture` measures what NPCs cost, and a cap comes only if it's needed. Todos: `catalog-caps`, `perf-capture`.
7. **Atmos damage for walkers:** stays in. Todo: `atmos-damage`.
8. **Gate:** U41 stays ungated.

## Design changes

All in [npcs.md](../design/npcs.md), on this branch:

- **§8 Pets and vermin** (new): Ian, corgi, rat, hostile rat: where they come from, walking rules, behaviour, petting, solidity, health, air. Sources: /tg/ `pets/dog/corgi.dm`, `_dog.dm`, `code/datums/ai/dog/dog_bt.dm` (`idle_dog`), `datums/elements/pet_bonus.dm`, `vermin/mouse.dm` (mouse, rat, deadmouse, controllers), `basic.dm` (`habitable_atmos`, `unsuitable_atmos_damage`, default health 20); SS14 `Entities/Mobs/NPCs/animals.yml` `MobMouse`, `regalrat.yml` `MobRatServant`.
- **Intro**: creatures aren't all hostile; §3–§6 are the hostile rules.
- **§2 corpse**: a rat's corpse becomes an item (/tg/ `mouse.dm` `death()` → `/obj/item/food/deadmouse`).
- **Out of scope**: "Creatures that walk" removed; barks and squeaks in; added airlock crushing, cable chewing, holding creatures, pet commands/taming/tricks/breeding/hats/regal rat, wind on walkers.

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Extend npcs.md with §8; new catalog row U41, no gate | taste | owner request 2026-12-12 (memory); U40 precedent |
| 2 | Rat = /tg/ mouse role (timid); hostile rat as a second, admin/marker-only profile | owner (agreed) | /tg/ `vermin/mouse.dm` `/mob/living/basic/mouse`, `/mouse/rat` |
| 3 | Grey/brown random per spawn; markers re-roll each round | tg | `mouse.dm` `body_color` at Initialize |
| 4 | Ian map- and admin-placed; no uniqueness; generic corgi too | tg | `pet.dm` `unique_pet` (rename only); `corgi.dm` `/mob/living/basic/pet/dog/corgi` |
| 5 | Ian: idle, 5%/s one-tile step, 2%/s tail spin, 1%/s bark; no commands, taming, fetch, tricks, breeding, tongs, harassment | tg + taste | `dog_bt.dm` `idle_dog`; `dog_corgi.bt.json`; `_dog.dm` `BB_SPEAK_CHANCE` |
| 6 | Ian hurt: yelps and scurries from his attacker to 9 tiles at 3 m/s, never bites back | owner (2026-12-12) | overrides /tg/ `dog.bt.json` stay-put; distance `DEFAULT_BASIC_FLEE_DISTANCE` 9 |
| 7 | Pet = help click with an empty hand; line, heart, 33% happy bark; Downed may pet | tg + code | `pet_bonus.dm`; `Inventory/Containers/Hand.cs:74` |
| 8 | Unarmed harm on a Pet reads "kicks" | tg | `_dog.dm` `response_harm_continuous` |
| 9 | No holding living creatures | taste | /tg/ `can_be_held` needs a mob-holder system |
| 10 | Dead rat becomes a Tiny pickup item after its Death clip (2.5 s, decision 46); Ian and hostile rat corpses as the carp's | tg + taste | `mouse.dm` `death()`, `/obj/item/food/deadmouse`; npcs.md §2 |
| 11 | No cable chewing this slice | owner (agreed) | `eat_cable.bt.json`; no runtime cable cut in `Construction/`, `Electricity/` |
| 12 | Rats non-solid, share tiles, squeak when stepped over; Ian solid and holds airlocks open | tg | `mouse.dm` `density = FALSE`, `PASSMOB`, `on_entered`; dog density default |
| 13 | Rats hit through the camera mouse ray onto a ~0.3 m hit capsule | code + low-confidence | `MeleeHitInteraction.TryBuildConnectAimRay`; scenario "pistol kills a rat at 2 m" settles guns |
| 14 | Walkers never open doors; pass open ones; no breaking through (`BreaksObstacles` false) | tg | `mouse_rat.bt.json` `attack_obstructions` with `obj_damage` 5 ≈ never |
| 15 | Walkers take 1.6/s while AirHazard is Danger (low O2, toxins, pressure, temperature) | tg + adaptation | `basic.dm` `habitable_atmos`, `unsuitable_atmos_damage` 1; `Atmospherics/Pipes/AirHazard.cs`, `AtmosAreaSampler.TrySampleTile` |
| 16 | No wind on walkers; no path off floor; stranded walker stays, steps back onto floor | adaptation | carp precedent npcs.md §4 |
| 17 | Furniture: `blocksWalkers` flag (default false) on solid non-draggable tile objects, audited; Draggables by live footprint; tables, chairs, beds pass | adaptation, owner agreed | /tg/ PASSTABLE on mice; `vision.md` §3; `DraggedFurniture.cs` |
| 18 | Footprints skip dead creatures' Draggable | SS3D | npcs.md §2 "a corpse blocks nothing" |
| 19 | Navigation stays Tile-only; footprints injected from Npc as `extraBlocked` | code | system map; Npc already uses Furniture (`NpcHealth.cs`) |
| 20 | Speeds: rat 1.5 / flee 5; hostile rat 1.5 / chase 3.5; Ian 1.2 stroll / 3 run off (4.5 read as far too fast in the hand test, owner 2026-12-12) | SS14 + taste (owner agreed) | `animals.yml` `MobMouse` sprint 5; `regalrat.yml` `MobRatServant` 3.5; `GaitSettings` run 4 |
| 21 | Health ×1.6: Ian 32, rat 8, hostile rat 24; stamina = health; no regen | tg + adaptation | `basic.dm` 20; `mouse.dm` 5 and 15; `BASIC_MOB_STAMINA_MATCH_HEALTH`; carp 25→40 |
| 22 | Baton/taser stun all three (knockdown hit); two batons kill a rat | code | `MeleeWeaponProfile.StunBaton`, `RangedWeaponProfile` taser, `NpcStun` |
| 23 | Timid: Scurry from the nearest person within 3 tiles or HitFrom, by local steps; release after 1 s clear; cornered stays | tg | mouse controller `BB_BASIC_MOB_FLEE_DISTANCE` 3, `run_away_from_target` |
| 24 | Pet/Timid wander by one-tile steps, no A*; hostile rat keeps carp A* wander | tg + taste | `idle_dog`, `random_walk` |
| 25 | Ian never steps onto, or idles on, a door tile or one next to a door; boxed in, he stays | taste | multi-tile doors register every tile (#1576) |
| 26 | Only hostiles count toward MaxLiving 30; rats and pets uncapped until measured | owner (2026-12-12) | `NpcSubSystem.MaxLiving`; /tg/ `RATCAP` not adopted |
| 27 | Catalog variants; `TryGet` picks at random on the server; colour into DeadRat by profile | code | `NpcCatalog.TryGet`, `NpcMapMarkers.cs:139` |
| 28 | Hostile rat bite 8 Slash, legs standing / spread when Downed, windup 0.3, cooldown 2 s, reach 0.9 | SS14 + adaptation + tg | `MobRatServant` Slash 5 + Piercing 3; `basic.dm` `melee_attack_cooldown` 2 s |
| 29 | Examine texts: rat (cable line dropped), hostile rat, dead rat, corgi from /tg/; Ian "The station's beloved corgi" | tg + adaptation | `mouse.dm`, `corgi.dm` descs |
| 30 | Sounds from SS14 CC0: dog_bark1–3, small_dog_bark_happy, mouse_squeak | SS14 | `Resources/Audio/Animals/attributions.yml` |
| 31 | One mover with a Walker mode; rename after #1762 merges | taste | merge risk with #1762 review |
| 32 | Path budget: 1 search/tick at 30 Hz; Pet/Timid cost none; hostiles ≤ 20/s | code | `NpcNavigator.cs:16`, `Boot.unity` `_tickRate: 30`, `ChaseRepathSeconds` 1.5 |
| 33 | No ObserverCondition now; capture decides | low-confidence | client-hitch AOI finding; `perf-capture` |
| 34 | Editor pause freezes atmos damage, squeaks, swap timer; DeadRat placeable as an item | code | system map Pitfall on `NpcSubSystem.Now` |
| 35 | Two PRs stacked on #1762: A = walker + Ian, B = rats | taste | — |
| 36 | Office chairs are Draggable but walkers pass under them, so `blocksWalkers` may sit on a Draggable: occupancy ignores it there and `NpcFootprints` uses it where the object stands; a loose Draggable (crate, bomb, girder) always blocks. Replaces "no Draggable has blocksWalkers" in `editmode-tests` | code | `WalkerBlockingAuditTests`; office chair prefab |
| 37 | Footprints skip every creature, living or dead (a living one is already kept off by `NpcCrowd`) | code | decision 18 widened |
| 38 | Ian's scurry may cross door tiles, so he can hold an airlock while running; idle steps keep off them and step off at the next think | taste | decision 25 |
| 39 | Walker pass list: tables and frames, plastic and office chairs, the dinner booth, floor vents, injector, scrubber intake, cargo pad, meter. Sleeper, disposal outlet, plants, grilles and machines block | tg + taste | /tg/ sofas aren't dense; `WalkerBlockingAuditTests.WalkersPass` |
| 40 | Air read with `AirHazard.TileIsDangerous` on `AtmosSubSystem.Simulation`, not `AtmosAreaSampler` (same Danger rule, no sample object) | code | `NpcActor.IsAirDangerous` |
| 41 | An unarmed hit on any creature now has a public line ("hits"; "kicks" on a pet); there was none before | taste | decision 8 |
| 42 | The heart is Heroicons Solid `Heart.png`, tinted pink, rising 0.5 m over 1.2 s | taste | `NpcPetHeart` |
| 43 | Proper names keep their capital in action lines ("pets Ian."); found by `mppm:walkers` | code | `ActionMessageSubSystem.Name` |
| 44 | A non-solid creature's prefab gets no `AirlockDoorwayBlocker` and no `Draggable`: either would hold an airlock open over a rat, and its corpse becomes an item anyway | code | `AirlockDoorway.Scan` counts every Draggable |
| 45 | A walker looks and bites from 0.2 m up, so sight and bite rays don't skim the floor | code | `NpcActor.WalkerEyeHeight`, `NpcBite.MinEyeHeight` |
| 46 | The rats' Death clip (1.2 s) plays over 2 s, and the dead rat swaps in at 2.5 s; the item's mesh is the clip's last frame, pivot on the floor, so the swap doesn't jump. At 1.2× to fit a 1 s swap, the roll onto its back took a quarter second and read as a snap | owner (hand test 2026-12-12) | `RatPrefabRecipe.BakeDeathPose` |
| 47 | `spawnnpc rat 5` and the budget pick a colour per rat, not one per command | taste | decision 3 |
| 48 | `ICreatureTraits.IsSolid` (was on ICreatureHealth before review): `BodySoftContact` pushes people only off solid creatures | code | decision 12 |
| 49 | `npc_budget` makes every player invincible, not just the host: 100 hostile rats killed the remote client mid-capture | code | `NpcBudgetAutomation` |

## Phases

**PR A, blind:** `prefab-builder` → `profile-fields` → `nav-walker` → `npc-footprints` → `mover-walker` → `brain-temperaments` (Pet) → `pet-interaction` → `ian-sounds` → `atmos-damage` → `recipes-code` (corgi) → `editmode-tests` (A's share) → `docs`.

**PR A, rig:** `art-import` (corgi) → `run-recipes` → `scenarios` (Ian, atmos) → `mppm-walkers` (pet) → `hand-test` (Ian). After #1762 merges: `rename-mover`.

**PR B, blind:** `catalog-caps` → `brain-temperaments` (Timid) → `rats-behaviour` → `dead-rat-swap` → `hostile-rat` → `recipes-code` (rats) → `editmode-tests` (B's share) → `docs`.

**PR B, rig:** `art-import` (rats) → `run-recipes` → `scenarios` (rats) → `mppm-walkers` (death swap, rejoin) → `perf-capture` → `hand-test` (rats).

## Done when

| Check | Lane | Tier | Todos |
|---|---|---|---|
| A walker keeps to floors, goes round a locker dragged into its path, and passes under a table | blind + rig | EditMode, scenario | nav-walker, npc-footprints, mover-walker, scenarios |
| Ian potters, never idles in a doorway, and holds an airlock open while in it | blind + rig | EditMode, scenario | brain-temperaments, scenarios |
| Petting Ian shows the line and heart to a remote client | rig | MPPM | pet-interaction, mppm-walkers |
| Ian dies to two pistol shots and leaves a draggable corpse | rig | scenario | recipes-code, scenarios |
| A rat flees the host to 3 tiles and can't be outrun | blind + rig | EditMode, scenario | brain-temperaments, rats-behaviour |
| A rat dies to one punch (or a pistol shot at 2 m on the floor) and leaves a DeadRat item, also seen after a rejoin | rig | scenario, MPPM | dead-rat-swap, mppm-walkers |
| A hostile rat chases and bites a standing dummy's leg | blind + rig | EditMode, scenario | hostile-rat, scenarios |
| A walker in a vented room loses health | blind + rig | EditMode, scenario | atmos-damage, scenarios |
| The per-NPC server and bandwidth cost is measured and recorded | rig | capture | perf-capture |
| Ian and rats look and feel right | rig | hand test | hand-test |

## Risks

1. **#1762's review changes the mover or brain.** It shows as merge conflicts on `NpcFlyerMover`/`NpcBrain`; PR A keeps its changes additive and defers the rename.
2. **Rats are hard to hit at floor level.** The "pistol at 2 m" and "one punch" scenarios show it first; the fix is the hit capsule or the aim ray.
3. **Unflagged solid furniture lets walkers clip through.** `WalkerBlockingAuditTests` fails on any new non-draggable FurnitureBase object without a decision.
4. **Many networked rats cost bandwidth or tick time, with no cap to stop an admin.** `perf-capture` shows it; a cap or a distance ObserverCondition is the follow-up.
5. **The prefab-builder refactor changes the carp.** A git diff of the carp prefab, controller and profile after `run-recipes` shows it before anything else lands.
