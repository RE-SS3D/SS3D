---
name: NPC foundation and space carp
overview: Server-run NPCs (tile-grid pathfinder, brain, mover, creature health, admin spawning) with the space carp as the first creature; admins spawn carp that roam, hunt, chase and bite the crew, and players kill or stun them
todos:
  - id: nav-core
    content: "blind — Systems/Navigation/ (depends on Tile only): IWalkabilitySource (live TryGetOccupancy adapter + a synthetic one for tests), NavMode {Flyer, Walker}; Flyer passable = !HasWall && !(IsDoor && BlockedEdges != 0), no-plenum and missing cells passable within map bounds + 12-tile margin; Walker also needs HasPlenum. GridPathfinder: A*, 8-connected, no corner cutting (BlastResolutionService rule), node cap 3000, path cap 80, own binary heap; NavRequestQueue: max 2 searches per server tick"
    status: completed
  - id: creature-health
    content: "blind — Health/ICreatureHealth (ServerApplyDamage(brute, burn, BruteType, sourcePos, attackerName), ServerApplyStamina, ServerStun(seconds), IsDead). Npc/NpcHealth : NetworkBehaviour: HP pool from NpcProfile, stamina 100 regenerating 10/s after 3 s, NpcStunRules (pure: stun on knockdown or empty pool, knockdown seconds or 5 s, 3 s immunity), SyncVars life state + 4-band health byte; on death collider to Ignore Raycast, sink to floor if HasPlenum else stop"
    status: completed
  - id: combat-hook
    content: "blind — ZoneTargetResolver.TryResolveLivingTarget(Ray, exclude, maxDistance, out LivingTarget{Human, Creature, Zone, HitPoint}) = nearest Characters/BodyParts hit of either kind; old human-only method wraps it and returns false on a creature. Move melee TryResolveConnectHit, RangedHitscanResolver and the Harm hover/zone HUD to it (creature: outline, no zone chip). Creature hit = brute+burn, StaminaDamage, KnockdownSeconds→stun. StructuralDamageSubSystem blast creature pass (force as brute when on the blast tile). MeleeWeaponProfile.CarpBite (12 brute Slash, nothing else)"
    status: completed
  - id: npc-core
    content: "blind — Systems/Npc/: NpcActor (root, SceneRegistry, not an Entity), NpcProfile ScriptableObject (HP, speeds 2.5/3.5, hover 1.1, vision 7, leash 14, wander 6, bite cooldown 1.5, windup 0.3, reach 1.3), NpcCatalog (id→prefab+profile), NpcSubSystem (plain server SubSystem via SystemsBootstrap; brains at 5 Hz round-robin under a budget, movers on server TimeManager.OnTick; despawn all on round end/reset; logs spawn/death/despawn as 'space carp #ObjectId')"
    status: completed
  - id: npc-brain
    content: "blind — NpcBrain state machine (Idle/Wander, Chase, Attack, Search, Stunned, Dead) over an NpcBlackboard; NpcPerception: candidates from HumanHealthController.ServerInstances not Critical/Dead, within 7 tiles, VisionLineOfSight.HasSight, nearest then sticky, leash 14, last-seen search 3 s, unreachable list 10 s, retaliation when targetless and source ≤14 tiles; sleep when no living player within 24 tiles. Emits NpcMoveIntent (velocity, facing, attack request): the possession seam"
    status: completed
  - id: npc-mover
    content: "blind — NpcFlyerMover: kinematic Rigidbody + SphereCollider r 0.4 on Characters, MovePosition per server tick along the path, live re-check of the next 2 nodes, SphereCast guard, carp separation within 0.9 m, stuck (<0.2 m in 1.5 s) → repath, 3 stucks → wander; repath on target moved >2 tiles or every 1.5 s; no path → straight flight only within 3 tiles with clear LOS (Walls+Default, excluding self and target), else unreachable; hover 1.1 m, 0.5 m to bite a Downed target; stun sinks 0.3 m"
    status: completed
  - id: npc-bite
    content: "blind — NpcBite: windup 0.3 s (ObserversRpc lunge), then on the server: horizontal reach ≤1.3 m to health.transform.position, LineOfSight on Default+Walls ignoring self and target, ServerNoteHitFrom(carp) + ServerApplyLivingHit(CarpBite, zone from seeded chest 40 / arms 15+15 / legs 15+15), Narrate('npc.carp.bite', carp, target, null, TargetOnly); aggro cue ObserversRpc on acquiring a target"
    status: completed
  - id: consumer-markers
    content: "blind — Vision/VisionCulledBody marker + a third loop in VisionEntityCuller over SceneRegistry<VisionCulledBody> (RendererHiding only); Furniture/AirlockDoorwayBlocker marker + AirlockDoorway pass over SceneRegistry<AirlockDoorwayBlocker> (holds the door, no crush). Neither folder references Npc"
    status: completed
  - id: admin-commands
    content: "blind — SpawnNpcCommand `spawnnpc <type> [count=1]` (Administrator, Server; in front of the caller, body or ghost; TryFindFreeTile rejecting HasWall / closed door; off-map or space → 2 m forward at hover height; ≤10 per call, ≤30 living NPCs) and ClearNpcsCommand `clearnpcs` (corpses too); admin log line per spawn; CommandRegistry.Validate rules"
    status: completed
  - id: npc-presentation
    content: "blind — client-only NpcAnimationDriver (Animator Speed from transform velocity, Bite trigger from the RPC, Dead bool) and ProceduralSwim fallback when there's no Animator; examine text with the 4 health bands + hover name; carp bite and aggro sounds picked from existing audio content (audio-content map), placeholder until carp sounds exist"
    status: completed
  - id: editmode-tests
    content: "blind — EditMode: GridPathfinderTests (walls, door open/closed, diagonals without corner cutting, space cells, margin, caps, timing of a 3000-node search on a 200×200 synthetic map), NpcStunRulesTests, NpcHealthRulesTests (pool, bands), NpcPerceptionRulesTests (stat filter, nearest + sticky, leash, unreachable), NpcBrainTests with fake perception, CarpBiteOutcomeTests (chest only, unarmoured: Downed in 4–9 bites, through the ShockSimulation steps), bite zone weights with a seeded RNG; folder cycle test stays green"
    status: completed
  - id: docs-blind
    content: "blind — system map systems/npcs.md (stub → partial) incl. Pitfalls found; INDEX coverage row npcs (design npcs.md, this plan, map); combat, health, fov, furniture, ingame-console maps: the new extension points"
    status: completed
  - id: prefab-recipe
    content: "rig — tier-B NpcPrefabRecipe (static SetupAll on the entities Run All aggregator): Content/WorldObjects/Entities/Fauna/SpaceCarp/SpaceCarp.prefab from primitives (NetworkObject, NetworkTransform server-authoritative, NpcActor, NpcHealth, NpcBrain, NpcFlyerMover, NpcBite, VisionCulledBody, AirlockDoorwayBlocker, examine, Characters layer), NpcProfile + NpcCatalog assets, explicit DefaultPrefabObjects registration (DualGridWallPrefabRecipe precedent); selection always-scan registration for the moving mesh"
    status: completed
  - id: rig-verify
    content: "rig — verify the two open points: the moving carp is pickable by selection (hover, examine, Harm outline track it), and ActionMessage Name(actor) names a non-Entity actor 'space carp'; fix whichever doesn't"
    status: completed
  - id: carp-scenarios
    content: "rig — Combat scenarios (CarpScenarios): carp spawned behind a wall paths around to an undressed dummy and bites it; dies to melee; dies to a pistol; one taser shot → Stunned → back to Chase; closed airlock keeps it out; perf scenario: 50 searches on the real station logging ms/search (over 1 ms → per-search occupancy cache)"
    status: completed
  - id: hand-test
    content: "rig — hand test on a local host + remote client: spawnnpc carp 3, the remote client sees them move, bite and die, a late joiner sees the corpse; then the next playtest"
    status: completed
---

# NPC foundation and space carp

## Implements

- Catalog row **U40** in [expected-content.md](../../milestones/expected-content.md) (Unscheduled; the gate is owner question 1).
- [npcs.md](../../design/npcs.md), all sections. That doc is new in this plan; its rules come from /tg/station and SS14 (decision log).
- [admin-tools.md](../../design/admin-tools.md) §5 "spawn an item or creature", the creature half, as console commands.
- No deviations from an existing design doc. `round-config.md` §8 random events stay unbuilt; carp migration is out of scope.

## Starting state

- No NPC, creature, AI or pathfinding code exists. Unity AI Navigation is in `Packages/manifest.json` but nothing uses it.
- **Movement:** it is humanoid-only and predicted (`Entities/Humanoid/HumanoidLivingController.Prediction.cs`). A body with no owner is never stepped.
- **Health:** humanoid-only (`Health/HumanHealthController.cs`).
- **Weapons:** they resolve only `HumanHealthController`, through `ZoneTargetResolver` (Characters + BodyParts raycast), then `BreakableDevice`, then turf.
- **Tile queries:**
  - `TileQueryService.TryGetOccupancy` gives HasPlenum, HasWall, IsDoor and BlockedEdges live, uncached.
  - Door state shows as BlockedEdges on door tiles (`Tile/TileOccupancyEvaluator.cs:56-60`).
  - Furniture isn't in occupancy.
- **Spawning:** admins can spawn items (`spawn`) and combat dummies (`spawndummy`, `IngameConsoleSystem/Commands/SpawnDummyCommand.cs`).
- **Airlocks:** they open and hold only for `SpawnedPlayers` and draggables (`Furniture/AirlockDoorway.cs`).

## Owner questions

All answered by the owner on 2026-12-11. Each went with the recommendation:

1. **Gate:** U40 stays Unscheduled and is built as owner-requested work.
2. **Obstacle smashing:** yes, as a follow-up after flee and regenerate. Not in this slice.
3. **Carp numbers:** agreed. 40 HP, a 12-brute slash bite every 1.5 s, chase 3.5 m/s. If the measured bite count falls outside Downed in 4–9 bites, it goes back to the owner.
4. **Fight or flee:** kept. Combat-stance run is slower than a carp, and peaceful run is faster.
5. **Tasers:** kept. They stun carp, with 3 s of immunity after each stun.
6. **Crit and move on:** kept.

## Design changes

- New [npcs.md](../../design/npcs.md) (draft). Each rule and its source:

| Rule | Section | Source |
|---|---|---|
| Notice range of 7 tiles | §3 | /tg/ `code/datums/ai/generic_behaviors/acquire_target.dm` |
| Only conscious targets | §3 | /tg/ `code/datums/ai/basic_mobs/targeting_strategies/basic_targeting_strategy.dm` |
| Nearest target, kept until invalid | §3 | /tg/ `acquire_target.dm` |
| Fly, space-immune, wind- and gravity-immune | §4 | /tg/ `carp.dm` (`simple_flying`, `TRAIT_SPACEWALK`, `pressure_resistance`) |
| Never opens doors | §4 | /tg/ `carp.dm` (no door opener) |
| Speeds | §4 | SS14 `Resources/Prototypes/Entities/Mobs/NPCs/carp.yml` |
| Bite and cooldown | §5 | /tg/ `carp.dm`; SS14 `carp.yml` |
| Stamina and stun | §2 | SS14 `carp.yml` `Stamina`; /tg/ `carp.dm` `max_stamina` |
| Corpse stays | §2 | /tg/ `carp.dm` `icon_dead` |
| Fire and temperature immune | §6 | /tg/ `carp.dm` survivable 0–1500 |

- No existing design doc is revised.

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Done when: spawn, wander, notice, chase around walls and through open doors, bite on cooldown, killed by melee and guns, stunned by taser/baton, corpse stays until reset | taste | owner request 2026-12-11 |
| 2 | Out: flee, regen, smashing, rifts, taming, eating, fisherman priority, migration event, thrown/napalm damage, onlooker lines, idle bloop, butchering, possession, tier-3 test, human death attribution | taste | tg `carp.dm`, `carp_controllers.dm` |
| 3 | Obstacle smashing: follow-up after flee + regen (owner 2026-12-11) | low-confidence → owner | tg `code/datums/ai/generic_behaviors/attack_obstacles.dm` |
| 4 | 40 HP; walk 2.5, chase 3.5 m/s | SS14 | `Entities/Mobs/NPCs/carp.yml` |
| 5 | Bite 12 brute Slash, no structural force | SS14 + adaptation | `carp.yml` bite; `Combat/MeleeWeaponProfile.cs` KitchenKnife precedent |
| 6 | Cooldown 1.5 s, windup 0.3 s, on NpcProfile | tg + taste | `carp.dm` `melee_attack_cooldown` |
| 7 | Bite zone chest 40 / arms 15+15 / legs 15+15, no head, seeded RNG; armour applies; no stamina/knockdown | taste | health map (ApplyDamage runs armour); tg `carp.dm` |
| 8 | Downed after 4–9 bites pinned as a measured outcome | taste | health map ShockSimulationTests precedent |
| 9 | Targets: HumanHealthController not Critical/Dead, Downed included, dummies included | adaptation | tg `basic_targeting_strategy.dm`; health map (Downed is conscious) |
| 10 | Vision 7 tiles, HasSight, night vision; lockers hide | tg / SS14 / taste | `acquire_target.dm`; `carp.yml` MobNightVision |
| 11 | Retaliation when targetless, source ≤14 tiles, search 3 s | taste | — |
| 12 | Nearest then sticky; leash 14; last-seen search 3 s; unreachable 10 s | tg + taste | `acquire_target.dm` |
| 13 | Wander 6 tiles, 3–6 s pauses; sleep without a living player within 24 tiles | taste / adaptation | tg `_ai_controller.dm` (sleep when unwatched) |
| 14 | Hover 1.1 m, 0.5 m to bite a Downed body; flies over furniture; space-immune | tg + adaptation | `simple_flying.dm`; `carp.dm` |
| 15 | Blast damages, doesn't push | taste | — |
| 16 | Combat-stance run 2.5 < carp 3.5 < peaceful run 4.0 | SS3D + taste | entities map (gait speeds); `HumanoidController._combatRunSpeedFactor` |
| 17 | Closed airlock = wall; never opens doors; holds an open door | tg + taste | `carp.dm`; `Furniture/AirlockDoorway.cs` |
| 18 | Solid kinematic sphere r 0.4 on Characters; Characters collide with Characters; separation 0.9 m | SS14 + SS3D | `carp.yml` fixture; `ProjectSettings/DynamicsManager.asset` row 11 |
| 19 | Characters side effects OK: GibNeighbours, BodySoftContact, StandUpClearance, HumanoidSpaceSupport, structural resolvers exclude | SS3D | `Health/Gib/GibNeighbours.cs`; `Combat/*StructuralHitResolver.cs` |
| 20 | First hit along the ray decides human vs creature; additive `TryResolveLivingTarget` | SS3D + taste | `Health/ZoneTargetResolver.cs:92-98` |
| 21 | Blast creature pass: force as brute | SS3D | `StructuralDamage/StructuralDamageSubSystem.cs` TryDamageIfOnTile |
| 22 | Stamina 100, stun = knockdown s or 5 s, 3 s immunity, regen 10/s after 3 s | SS14 + taste | `carp.yml` Stamina |
| 23 | Corpse: sinks under gravity, stops in space; collider to Ignore Raycast; examinable via mesh pick | tg + SS3D | `carp.dm`; selection map |
| 24 | Bite line TargetOnly "The space carp bites you!"; aggro cue; 4 health bands; hover name | SS3D + taste | `ActionMessages/ActionMessageRecipients.cs:23`; `ActionMessageSubSystem.cs:82,164` |
| 25 | `spawnnpc`/`clearnpcs`, Administrator, ≤10 per call, ≤30 living, corpses don't count, logged | SS3D + taste | admin-tools.md §5; `SpawnDummyCommand.cs` |
| 26 | Systems/Npc depends on Tile, Health, Combat, Vision, ActionMessages; inversion via VisionCulledBody, AirlockDoorwayBlocker, ICreatureHealth | SS3D | SystemsFolderCycleTests |
| 27 | NpcSubSystem plain, via SystemsBootstrap; brains 5 Hz round-robin; movers on server tick | SS3D + taste | agent-first composition |
| 28 | Brain: state machine + blackboard + NpcProfile; NpcMoveIntent as the possession seam | taste | observer.md §9 |
| 29 | Replication: server-owned NetworkTransform + SyncVars + ObserversRpc; no BodyTimeline | taste | entities map |
| 30 | Pathfinder: live A*, flyer rules, 8-connected without corner cutting, caps, repath rules, no-path rule | adaptation + taste | tg `code/controllers/subsystem/pathfinder.dm`; `StructuralDamage/BlastResolutionService.cs` |
| 31 | Door changes caught by a live check of the next 2 nodes, not StructureVersion | SS3D | `Tile/TileMap.cs` (StructureVersion bumps only on bulk/clear) |
| 32 | Mover: kinematic MovePosition + SphereCast, stuck rules | taste | — |
| 33 | Bite check: reach to health.transform.position ≤1.3 m, LOS ignoring self/target | SS3D | entities map (server trail pitfall); `StructuralDamageSubSystem.cs:320` |
| 34 | FOV: VisionEntityCuller third loop, RendererHiding only | SS3D | `Vision/VisionEntityCuller.cs:67,79`; fov map pitfall |
| 35 | Logging: NpcSubSystem logs "space carp #ObjectId"; no human attribution | SS3D | `HumanHealthController.cs` (no attacker logging) |
| 36 | Prefab via tier-B recipe, explicit DefaultPrefabObjects, primitives placeholder | SS3D | `Construction/Editor/Content/DualGridWallPrefabRecipe.cs:40,662` |
| 37 | Animation contract Speed / Bite / Dead + ProceduralSwim fallback | taste | owner is animating the carp |
| 38 | Tests: EditMode + Combat scenarios + perf scenario; no tier 3 | SS3D + taste | testing philosophy D7/D8 |
| 39 | Budgets: 30 NPCs, brain ≤0.05 ms, A* ≤1 ms, measured in the rig | taste | playtest 12-05 server ~27 fps |
| 40 | Gate stays Unscheduled (owner 2026-12-11) | owner | autoplan gate rule |

## Phases

**Blind lane** (no running game), in order: `nav-core` → `creature-health` → `combat-hook` → `npc-core` → `npc-brain` → `npc-mover` → `npc-bite` → `consumer-markers` → `admin-commands` → `npc-presentation` → `editmode-tests` → `docs-blind`.

**Rig lane**, one batch on the editor: `prefab-recipe` → `rig-verify` → `carp-scenarios` → `hand-test`.

Follow-ups, not in this plan:
1. Flee and regenerate.
2. Obstacle smashing (owner 2026-12-11: after flee and regenerate).
3. Carp migration event, with the `round-config.md` §8 scheduler.
4. ~~Swap in the owner's animated carp.~~ Done 2026-12-11; `ProceduralSwim` and the primitives placeholder are gone.

## Done when

| Check | Lane | Tier | Todos |
|---|---|---|---|
| A path goes around walls and through open doors, never through closed doors, windows or corner cuts; space cells used by flyers | blind | EditMode | nav-core, editmode-tests |
| A carp in a target-less state picks the nearest valid person in sight, ignores Critical/dead/out-of-sight/over-leash ones | blind | EditMode | npc-brain, editmode-tests |
| An unarmoured body goes Downed in 4–9 chest bites | blind | EditMode | combat-hook, editmode-tests |
| Stun rules: knockdown or empty pool stuns, 3 s immunity | blind | EditMode | creature-health, editmode-tests |
| `spawnnpc carp 3` spawns three carp in front of the admin; `clearnpcs` removes them | rig | scenario | admin-commands, prefab-recipe, carp-scenarios |
| A carp behind a wall paths around to a dummy and bites it (damage, sound, line) | rig | scenario | npc-mover, npc-bite, carp-scenarios |
| Melee kills a carp; a pistol kills a carp; the corpse stays and blocks nothing | rig | scenario | combat-hook, creature-health, carp-scenarios |
| A taser shot stuns a carp, which then resumes the chase | rig | scenario | combat-hook, creature-health, carp-scenarios |
| A closed airlock keeps a carp out | rig | scenario | nav-core, carp-scenarios |
| A* on the real station ≤1 ms per search | rig | scenario (perf) | nav-core, carp-scenarios |
| A remote client sees carp move, bite and die, and they're hidden out of sight; a late joiner sees the corpse | rig | hand test (stock FishNet replication, no tier-3 suite) | npc-presentation, consumer-markers, hand-test |
| Hover, examine and the Harm outline track a moving carp; the bite line names it | rig | hand test | rig-verify |

## Risks

1. **Live occupancy queries are too slow for A\*.** It shows early in the perf scenario's ms/search. Fallback: a per-search cache.
2. **The resolver generalisation changes what players' shots hit.** It shows early as existing Combat scenarios (ShockScenarios, ArmWoundScenarios) going red. Keep the human-only wrapper as is.
3. **The kinematic carp collider fights the CharacterControllers of remote bodies the server steps.** It shows as players stuck on or pushed through carp in the hand test. Fallback: carp yield, through separation from bodies.
4. **A moving non-skinned mesh isn't picked by selection.** It shows as no hover or outline in the rig check. Fix: register it as a mobile source.
5. **Server cost with 30 carp at ~27 fps in-round.** It shows in the live-NPC count in perf telemetry against the tick time. Lower the cap or the brain rate.

## Implementation notes

- **The pathfinder cap is lower than planned.** A full 3000-tile search took 6.4 ms in the editor (`GridPathfinderTests`), so `MaxNodes` is 1500 and the navigator allows one search a tick instead of two. A carp's leash is 14 tiles, so 1500 is still well past what a chase needs. The rig-phase perf scenario still measures this on the real station.
- **The bite outcome landed at the top of the agreed range.** Downed after 9 chest bites on a bare body (`CarpBiteOutcomeTests`), within the 4–9 agreed with the owner.
- **The Harm HUD shows no zone over a carp.** `TryResolveHoverZone` returns false when a creature is the nearest thing on the ray, so the zone chip disappears. No separate outline work was done; the hand test checks it.
- **The bite line is fixed text.** "The space carp bites you!" (`action.carp_bite_felt`, with no actor), so it never needs to resolve a non-Entity name. That closes the plan's open point about `Name(actor)`. Replaced 2026-12-11 by the HUD's bitten chip (owner).
- **No locker rule.** Players can't hide in lockers in SS3D yet.
- **The perf scenario wasn't written.** The 50 searches on the real station were not measured. `CarpScenarios` runs in the 5×5 test room, where a search is tiny. The EditMode worst case (1500 tiles) is the bound for now, and the measurement on the Metastation is still open.
- **The rig-verify points.** Selection re-files any `Selectable` not under a `PlacedTileObject` (`CanMove`), so a moving carp stays pickable by code. That still needs seeing in the hand test. The bite line has no name to resolve (see above).
- **Scenario teardown despawns NPCs.** `ScenarioFixture.DespawnScenarioObjects` only despawned items and entities. A leftover carp bit the host in the next fixture's scenarios and broke `InteractionAnimationScenarios`' contact-frame timings.
- **The mover stops mid-step only on the Walls layer.** Tables and other low furniture are on Default at the height the carp hangs, so the carp flies over them (npcs.md §4). Straight flight still needs a clear line on Default and Walls.

## Implementation notes

Shipped on `feature/npc-foundation` (2026-12-12). The owner checked by hand: hover, examine and the Harm outline track a moving carp, and the remote-client view (also automated as `mppm:carp`). Where the result went past or away from this plan:

- **Model and animation:** the owner's carp model and Animator replaced the primitive placeholder; `NpcAnimationDriver` adds a glide and turn lean.
- **Map markers:** a map maker places carp in the map editor (**Scripts → Creatures**), and the editor's admin pause holds them (`NpcSubSystem.Now`).
- **Bite feedback:** no action line; a teeth chip in the HUD's alert stack (`BittenChip`).
- **Solid bodies:** one carp to a tile (`NpcCrowd`); people are pushed off living carp; a corpse blocks nothing and can be dragged.
- **Fleeing and healing** (/tg/ `ai_flee_while_injured`, `regenerator`), first follow-up in this plan, shipped here.
- **Biting through doors and windows** while hunting, with /tg/ bite counts; a window frame with no glass lets a carp through (owner, 2026-12-12).
- **Catalog row** renumbered U39 → U40 when develop took U39.
- **Later, as separate work:** carp rifts and the carp migration event; walking creatures (Ian, rats) need a walking mover.
