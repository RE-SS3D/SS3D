> Code paths: Assets/Scripts/SS3D/Systems/Furniture/, Assets/Content/WorldObjects/Furniture/
> Entry points: (various world object behaviours); AirLockProximityService
> Status: partial
> Verified: e2002f930 — 2026-11-16

# Furniture / world objects

## Overview

Station furniture and interactable world objects — airlocks, lockers, disposal units, vending machines, jukebox, and related prefab behaviours. Steel/wood/glass tables, three locker variants, thirteen opted-in machines, and the airlocks share [structural damage](structural-destruction.md): tabletop dents/tears for steel, grain-following gouges/splits for wood, branching fractures for glass, side-casing damage on machines, and marks on moving door leaves, plus material-specific contact bursts. Destruction removes furniture without its floor; lockers/machines release stored items first, including through locked removal gates. Power consumption and visuals delegate to [electricity](electricity.md) consumers; airlock opening respects area APC power. Vending machines open a diegetic panel via [machine-interface](machine-interface.md) instead of a direct dispense interaction. Disposal chute/outlet gameplay lives under [disposal](disposal.md).

Steel tables leave procedural collapsed tops and legs through [structural-destruction](structural-destruction.md); remains do not block movement and clear when rebuilt.

## Start here

- `Assets/Scripts/SS3D/Systems/Furniture/Locker.cs` — door + ID lock; implements `IStorageAccessGate` so view/store only while open; closing door closes storage panels; door petal shows Open/Close by state, lock/unlock use the `Lock`/`Unlock` padlock icons
- `Assets/Scripts/SS3D/Systems/Furniture/AirLockProximityService.cs` — server HashGrid index; player-centric proximity tick (not per-door FixedUpdate); hoists MapEditor/EntitySubSystem + passes `SpawnedPlayers` into each door
- `Assets/Scripts/SS3D/Systems/Furniture/AirLockOpener.cs` — padded proximity auto-open; click Open/Close (`AirLockDoorInteraction`); access-denied SFX + door-light blink; SyncVar→local Animator (no NetworkAnimator); power-gated; `IDynamicTileOccupant` notifies [atmospherics](atmospherics.md)
- Airlock floor (half tiles copying the floors either side, plenum showing through an open half): owned by [tile](tile.md), `DoorAdjacencyConnector` + `AirlockFloorVisual`
- `Assets/Scripts/SS3D/Systems/Furniture/AirLockDoorInteraction.cs` — Open requires ID; Close does not; manual open still auto-closes
- `Assets/Scripts/SS3D/Systems/Furniture/AirLockPryInteraction.cs` — crowbar on an unpowered airlock: Pry open / Pry shut, no access check, instant (tgstation `try_to_crowbar`, unpowered branch); powered doors don't offer it. Server side is `AirLockOpener.ServerPryWithoutPower`; the door then stays put, since an unpowered door runs no proximity pass or close timer
- `Assets/Scripts/SS3D/Systems/Furniture/MachineScreenVideo.cs` — a machine's screen video on one material slot (station consoles). One shared `VideoPlayer` and render texture per clip; the screen is unlit while powered and uses its off material without power. Presentation only, nothing networked, skipped with no graphics device. Videos are VP8 `.webm` under `Art/Videos/` (encode as in [ui-shell-main-menu](ui-shell-main-menu.md))
- `Assets/Scripts/SS3D/Systems/Furniture/AirlockAudioTrackIds.cs` — `AirlockDeny` clip id ([audio](audio.md))
- `Assets/Scripts/SS3D/Systems/Furniture/AirlockStateMachine.cs` — open/close SFX + door-light colors via `AirLockOpener.SetDoorLightColor`
- `Assets/Scripts/SS3D/UI/MachineInterface/VendingMachineController.cs` — vending machines (machine-interface controller)
- `Assets/Scripts/SS3D/Systems/Audio/Boombox.cs` — jukebox toggle; stops audio on power loss
- `Assets/Content/WorldObjects/Furniture/Machines/Vendors/` — vending machine prefabs
- `Assets/Scripts/SS3D/Systems/Furniture/AirLockAccessGate.cs` — door access from assigned room / department defaults ([id-access](id-access.md))
- `Assets/Scripts/SS3D/Systems/StructuralDamage/Editor/AirlockSkinSetup.cs` — tier-B recipe: 14 department skins × solid/glass from `SS13Airlocks.fbx`, copied from `CivillianAirlock` (leaf meshes, glass material, light slot, fallback access, examine). Each skin's tile pair lives in its own `Resources/Structures/Doors/<Skin>AirlockVariants/` folder: 14 Doors palette entries, each cycling Standard ↔ Glass with V. Glass names add only a `Glass` suffix (`EngineeringAirlockGlass`, `CivillianAirlockGlass`) so the shared prefix makes the labels Standard and Glass. Rerun after editing the Civilian door so every skin picks it up. Double-width doors aren't built: the tile system has no two-tile objects.
- `Assets/Scripts/SS3D/Systems/StructuralDamage/Editor/ExternalAirlockSetup.cs` — tier-B recipe for the external airlock (SS3D-Art `Firelock.blend`, exported by `Tools/export_firelock.py`): a `CivillianAirlock` copy whose leaves are swapped for the skinned model that sinks into the floor. It opens only through the Open interaction (`AirLockOpener._opensOnApproach` off, so it never joins `AirLockProximityService`) and closes itself after `_autoCloseDelay` (6 s) once the doorway is clear. The airlock animator is reused through `ExternalAirlockAnimator.overrideController`, with Opening/Closing clips rebuilt from the FBX action (paths re-rooted under `Model/`, Closing reversed). The solid `Blocker` collider rides the `Top` bone. It plays SS14's `airlock_ext_open`/`airlock_ext_close` through `AirLockOpener._openSoundId`/`_closeSoundId` (empty = the standard airlock sounds, read by `AirlockStateMachine`). SS13 `/obj/machinery/door/airlock/external` imports as it.
- `Assets/Scripts/SS3D/Systems/Furniture/Draggable.cs` — furniture drag on a rope (girder, Syndicate bomb, supply crate, three lockers via `LockerDragPrefabSetup`): server swept move that stops at walls; a dragged object or corpse in the doorway holds an airlock open (`AirLockOpener` doorway check). Documented in [dragging](dragging.md)
- `Assets/Scripts/SS3D/Systems/Furniture/Nuke.cs` / `NukeDeviceState.cs` — nuclear device: disk, arm countdown, defuse, examine; documented in [gamemodes-roles-traits](gamemodes-roles-traits.md)
- Disposal: see [disposal](disposal.md) (`DisposalBin`, `DisposalOutlet`, `DisposalSubSystem`)
- `Assets/Scripts/SS3D/Systems/StructuralDamage/Editor/StructuralIntegrityPrefabSetup.cs` — tier-B presentation/examine recipe for supported tables, lockers, machines and civilian/security airlocks

## Extension points

- New furniture interactions: add `InteractionTargetNetworkBehaviour` (or `IInteractionTarget` on an existing networked behaviour) + domain interactions per [interactions-framework](interactions-framework.md).
- Powered machines: attach `MachinePowerConsumer` or `BasicPowerConsumer` + `ElectricDeviceAdjacencyConnector`; add `ConsumerPowerVisual` when emissive meshes should dim unpowered (see [electricity](electricity.md)).
- Panel-driven machines: subclass `MachineInterfaceBehaviour` and register UI per [machine-interface](machine-interface.md) extension recipe.
- Wall light switches: use [area](area.md) `LightSwitchController`, not furniture scripts.
- Debug/automation door hold: `AirLockOpener.ServerDebugHoldOpen` (powered doors only; `door` console command).

## Pitfalls

- **A power event alone misses an already-powered machine:** `BasicPowerConsumer.OnPowerStatusUpdated` fires from the SyncVar's change hook. A machine whose consumer is already Powered when it spawns never sees a change, so a screen that only listens stays dark. `MachineScreenVideo` also reads the status each frame. Hit 2026-11-28 (`CargoScenarios`).

- **Room access edits do not affect doors:** civilian/security skins serialized fixed masks and disabled area defaults. `AirLockAccessGate` now resolves assigned-room explicit access, then department defaults; legacy skin masks (migrated via `FormerlySerializedAs`) are only fallbacks for unassigned doors. Public assigned rooms stay public.
- **SS13-scale airlock FixedUpdate:** hundreds of doors each calling `SpawnedPlayers.ToList()` + `GetComponent` every physics tick (~814× on Metastation). Proximity is owned by `AirLockProximityService` (HashGrid neighborhood of players only). Empty close passes use `_pendingEmptyPass` (doors with occupants), not a walk of all `_openerCells` — `EmptyPassSweep` must stay O(pending). Do not re-add per-door `FixedUpdate`. Hit 2026-07-28 (perf capture).
- **Airlock proximity GC per tick:** do not prune `_deniedOccupants` with `RemoveWhere` capturing `_proximityScratch` (allocates a display class + delegate every call). Use a list prune. Do not `TryGet` MapEditor/EntitySubSystem inside each door — hoist in the service and pass `SpawnedPlayers`. Do not read `renderer.sharedMaterials` on door-light updates (new array every call); resolve color property once and set via MPB material index. Hit 2026-07-29.
- **Airlock panel SMR vs bones:** `AirlockPanel` uses `SkinnedMeshRenderer` for blend shapes (`Confirm`/`On`), not skeletal bones. That path breaks SRP Batcher grouping vs `MeshRenderer`. Replacing with MeshRenderer + MPB/emissive is a content change, not a zero-cost swap. Hit 2026-07-29.
- **Door animator — no NetworkAnimator:** open state is already a SyncVar (`_isOpen` → `OnOpenChanged` → `_animator.SetBool`). A FishNet `NetworkAnimator` on every airlock re-polled that bool every network tick on the host (~1.5k doors × Metastation) for a result the SyncVar already produced. Do **not** re-add `NetworkAnimator` to airlock prefabs. Keep prefab `Animator.cullingMode = CullCompletely`. Do not AOI-toggle `Animator.enabled` (`KeepAnimatorStateOnDisable: 0` desyncs Open). DisposalBin/Outlet still use `NetworkAnimator.Play` for one-shots — leave those. Hit 2026-07-29 (deep profile).
- **Open door still physically shut:** the solid colliders ride on the animated `LeftDoor`/`RightDoor`, and the prefabs use `CullCompletely` (Metastation animator cost). A culled animator leaves `IsOpen` true with the panels shut, always on a dedicated server (no camera). `AirLockOpener` holds `AlwaysAnimate` after a state change only for its longest clip plus a margin (at least `PanelMotionTime`; the external airlock's 2 s clips need it), then restores the prefab's mode, so idle doors stay culled in rounds and the map editor. `CullUpdateTransforms` is not enough: it skips the same transforms.
- **Airlock `CreateTargetInteractions` alloc on hover:** returning `new IInteraction[] { new AirLockDoorInteraction(...) }` every outline probe GC-spikes when looking at doors. Cache the interaction instance + array on the opener; only refresh `Name`. Hit 2026-07-28.
- **Client airlocks never open:** remotes are NetworkTransformed on the server — `CharacterController.Move` never runs for them, so Unity triggers / CC Overlap miss. Disable CC when `!IsOwner` so NT can drive the server transform. Probe `EntitySubSystem.SpawnedPlayers` with `Collider.ClosestPoint` + padding (~0.85m): closed door solids stop characters just outside the trigger OBB, so a strict contains check never fires. Drive `Animator.Open` from the `_isOpen` SyncVar OnChange. Hit 2026-07-26.
- **Click Close reopened at once:** the proximity tick reopened any closed door with an authorized occupant, so closing a door you stand in did nothing. `ServerCloseFromInteraction` now records the doorway's occupants (plus the closer) in `_closeHeldOccupants`; they don't reopen it until they leave the volume, and anyone else arriving still does. Keep that set in `NeedsEmptyProximityPass` so it drains once players walk away.
- **Doors shut on a body and push it into the wall:** the panels' solid colliders slide across the doorway, and a character controller caught by them was pushed out sideways into the wall beside the door, from where it could walk out in any direction. A click Close while standing in the doorway hit this every time, and so could an auto-close or power-loss close with a denied body in the frame. `SetOpen(false)` now holds the door open while any spawned player (authorized or not) stands in the door volume (`DoorwayBodyMargin` past the trigger box), re-checking every `BlockedCloseRetryInterval` and closing once the doorway is clear; any open cancels the wait. Covered by `AccessScenarios.Door_ClickedClosed_WaitsForTheBodyInTheDoorway`. Hit 2026-11-09 (playtest).
- **Access-denied spam at a locked door:** unauthorized players in the padded proximity volume must only trigger deny once per approach (`_deniedOccupants` edge). Calling `ServerPlayAccessDenied` every FixedUpdate floods SFX/blinks. Clear the denied set when they leave or on power loss. Hit 2026-07-26 (design).
- **Glass airlock door light lit the window:** the FBX orders a glass leaf's submeshes body, glass, light (like the windows), but a solid leaf's body, light. `AirLockOpener._doorLightMaterialIndex` and the `ConsumerPowerVisual` panel slots are 2 on glass skins and 1 on solid ones; a skin built with the solid order tints the window and leaves the lights dark. `AirlockSkinTests` checks the light slot holds the faces above the door. Hit 2026-11-16.
- **Atmospherics glass airlock source art:** in `SS13Airlocks.blend` (SS3D-Art) `AirlockAtmosphericsGlassL/R` give the door lights the Glass slot and the window the body slot, so the FBX mesh has no window. `AirlockSkinSetup` rebuilds its slots face by face from Engineering glass (same geometry) into `AtmosphericsAirlockGlassMeshes.asset`. Drop that step once the blend is fixed and the FBX re-exported. Hit 2026-11-16.
- **Security cannot open civilian airlocks:** Security role preset omitted `AccessLevel.Civilian` (bit 128). Civilian doors require that bit; host and client both fail access. SecurityOfficer preset + `Security.asset` include Civilian. Hit 2026-07-26.
- **Airlocks stuck open after leaving the trigger:** `AirLockOpener` closes on `OnPowerStatusUpdated(Inactive)`. If [electricity](electricity.md) `PowerAreaConsumers` writes `Inactive` then `Powered` every tick (~0.2s), the SyncVar OnChange restarts the 2s close timer forever. Assign final `PowerStatus` once per consumer; never clear-then-set. Defense: `ScheduleCloseAfterDelay` must not restart an already-running timer. Regression test: `PowerAreaConsumers_AssignsFinalStatusOnceWithoutFlicker`. Hit three times (91b053c1d, Jul 16 uncommitted, 2026-07-18).

## Tests

`Assets/Scripts/Tests/EditMode/Furniture/` (`AirLockProximityServiceTests`, `AirLockAreaAccessTests`, `AirlockSkinTests`); PlayMode `Scenarios/AccessScenarios.cs` covers door access in the test room; `Scenarios/AirlockPryScenarios.cs` covers the crowbar on a powered and a dead door (APC broken). `Scenarios/ReachScenarios.cs` covers off-camera panel motion and idle doors staying culled.

## Depends on / Used by

- **Depends on:** [interactions-framework](interactions-framework.md), [interactions-runtime](interactions-runtime.md), [tile](tile.md), [electricity](electricity.md), [area](area.md) (airlock/switch area resolution), [atmospherics](atmospherics.md) (airlock passability), [audio](audio.md) (deny/open/close SFX), [id-access](id-access.md), [machine-interface](machine-interface.md) (vending), [disposal](disposal.md) (chute/outlet behaviours)
- **Used by:** world scenes and construction content; [dragging](dragging.md) (`Draggable`)

## Related docs

- [disposal](disposal.md) — disposal item network
- [machine-interface](machine-interface.md) — vending UI and diegetic shell
- Effort: [2026-07_metastation-scale-perf.md](../../archive/architecture/2026-07_metastation-scale-perf.md) — airlock proximity invert + Map Editor sim suspend
- Plan: [areas_implementation_plan_c0639343.plan.md](../../archive/plans/areas_implementation_plan_c0639343.plan.md)
- [INDEX.md](../INDEX.md)
