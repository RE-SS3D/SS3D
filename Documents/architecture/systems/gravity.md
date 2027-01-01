> Code paths: Assets/Scripts/SS3D/Systems/Gravity/, Assets/Scripts/SS3D/UI/MachineInterface/GravityGenerator*
> Entry points: GravityGenerator, GravitySubSystem, StationGravity, GravityGeneratorRules, GravityGeneratorInterfaceController
> Status: partial
> Verified: d1ab5ca5b — 2026-12-27

# Gravity

## Overview

Station gravity and the gravity generator ([gravity.md](../../design/gravity.md)), after /tg/'s `gravitygenerator.dm`. Built: the generator's charge cycle, power draw and breaker (§1), station gravity with the no-generator rule, floating over the deck and magboots (§2), the panel (§3), the heavy field's brute and slowdown (§4), and the heavy field's screen warp (`ScreenEffectType.HeavyGravity`, [screen-effects](screen-effects.md)), and the strips, the core's rings and black hole, hum, pulse, alert and shake (§5). Not built: breaking and the four-step repair (§6, waiting on art for /tg/'s `fix0`–`fix3` looks), so the generator is unbreakable; the admin kickstart; the radiation pulse. No station map has a generator yet, so every map keeps its gravity until a mapper places one.

`GravityGeneratorRules` is pure: the state struct, `SetPower`/`SetBreaker`, `Step` (one 2 s /tg/ `process()`), the core stage, the pulse roll, `StationHasGravity` and the field's numbers. `GravityGenerator` (server) steps it on the `gravity-generator` `SimulationClock` channel, reads power from its `BasicPowerConsumer` (environment channel; 3 kW while on, 0 otherwise), syncs on/breaker/charging/charge, crushes `HumanHealthController`s in the field, and asks `GravitySubSystem` to recount when it turns on or off, spawns or goes. `GravitySubSystem` (on the `NetworkSystemsHub`) syncs one bool, the station's gravity, and on a change sends `GravityShiftPresentation` (camera impulse and `alert.ogg` at the camera) to every client.

Floating reads `StationGravity.IsOn` through `HumanoidSpaceSupport`: `GetSupportAt` and `GetSupportFor` turn deck into `Unsupported` while it's off, unless `GetSupportFor` is told the body's magboots grip (`EvaGearController.MagbootsGrip`) or finds it in a seat (`SeatRegistry`). `GetDeckAt` is the gravity-free probe; health's vacuum exposure uses it. `HumanoidLivingController` multiplies the walk speed and foot playback by `StationGravity.SpeedFactorAt`. `StationGravity.InHeavyField` is the field test both use; `ScreenEffectsSubSystem` reads it at the local living body for the screen warp.

## Start here

| Need | File |
|------|------|
| Numbers and the state machine | `Systems/Gravity/GravityGeneratorRules.cs` |
| The machine, power and the field | `Systems/Gravity/GravityGenerator.cs` |
| Station gravity, the alert | `Systems/Gravity/GravitySubSystem.cs`, `GravityShiftPresentation.cs` |
| What floating and movement read | `Systems/Gravity/StationGravity.cs`; `Entities/Humanoid/Body/HumanoidSpaceSupport.cs` |
| Strips, core VFX, hum, pulse | `Systems/Gravity/GravityGeneratorView.cs`, `GravityGeneratorAudioTrackIds.cs` |
| Panel | `UI/MachineInterface/GravityGeneratorInterface{Controller,Snapshot,SnapshotMapper,SnapshotSerializer,ViewModel}.cs`, `Bindings/GravityGeneratorBinder.cs`, `Content/Systems/UI/MachineInterface/Templates/GravityGeneratorInterface.uxml`/`.uss`. Drawn first in the UI bible: `Documents/plans/assets/ui-bible/gameplay/new.js`, `define('gravity')` |
| Core VFX | `Art/Graphics/Gravity/GravityRing.shader` (a camera-facing ribbon on a circle strip: draws in by `_Fill`, pulses, flicker), `GravityWell.shader` (the black hole: a billboard that bends the opaque texture as a point mass does, round a black horizon, a photon ring and an accretion disc; its second pass writes the horizon's depth so a ring behind the hole is hidden, which needs it to draw before the rings). `GravityGeneratorView` drives them from `GravityGeneratorRules.CoreLevel` and `RingFill` |
| Prefab, tile, hub, sounds | `Systems/Gravity/Editor/GravityContentPrefabRecipes.cs` (**SS3D → Gravity → Run Content Prefab Recipes**), `GravityGeneratorPrefabSetup.cs`, `GravityHubRecipe.cs` |
| Model | `Tools/export_gravity_generator.py` (one SS3D-Art pillar, placed three times in a T round the centre: both sides and the back, the front open) → `Art/Models/Furniture/Machines/Engineering/GravityGenerator.fbx` |

## Extension points

- **Breaking and repair (§6):** add `Operational` state to `GravityGenerator` (today a constant `true`). The panel already shows "No data available" and locks its switch when it's false, and `ApplyControl` refuses the breaker. A broken generator should discharge (`SetPower(false)`), and each repair step needs its own model state.
- **Admin kickstart** (the blackout is the [event director](director.md)'s `GravityOutageEvent`): a server method on `GravityGenerator` that writes the state and calls `GravitySubSystem.ServerRefresh(true)`.
- **Mapping one:** place `GravityGenerator` from the Map Editor (Engineering) in a room with an APC. The footprint runs toward the anchor's local -X and -Z, so the anchor is a corner tile.

**The `gravity` command** (`IngameConsoleSystem/Commands/GravityCommand.cs`, Admin) calls `GravitySubSystem.ServerSetGravity`. That forces every generator with `GravityGenerator.ServerForce` (`GravityGeneratorRules.Forced`: `Running` or `Off`, then `SetPower`, so an unpowered generator forced on runs down). It also sets `_gravityWithoutGenerators`, the answer `StationHasGravity` gives for a map with no generator. The hub outlives a round, so `GravitySubSystem` sets it back when the round stops. `GravityGeneratorView` snaps to a charge jump of more than 10, so the core appears or vanishes at once.

**Floating** is drawn by `Entities/Humanoid/FloatBob.cs`, which `HumanoidLivingController` adds at runtime. The procedural body keeps its stance with the legs hanging and no foot placed (`Procedural/FloatPose.cs`), crossing over in 0.4 s as it lifts off or lands. FloatBob lifts the hips 0.03–0.17 m over a 2 s sine and rolls and rocks them a few degrees. The upper arms hang 9° out and sway, and the forearms trail them, the right arm out of step with the left. All of it eases in and out over 0.6 s, and the bones go through a `BoneSet`, so they start again from the posed body on a frame nothing posed it. It runs from the synced `IsFloating`, so every peer sees it. A knockdown stops it at once, with no easing (see Pitfalls).

## Pitfalls

- **Magboots must be asked whether they grip, not whether they hold.** `EvaGearController.MagbootsAnchored` is false while the body floats, so handing it to `GetSupportFor` kept a floating body afloat however long its boots were on (review, 2026-12-22). `MagbootsGrip` leaves floating out; open space still floats it, as there's no deck to catch.
- **Nothing may add to a ragdoll's bones after a physics step.** The server's physics keeps the move and starts the next step from it. `FloatBob` used to ease out over a knockdown, and lifted the body 0.64 m in half a second on a host (2026-12-23); it now drops its weight and calls `BoneSet.Release` as soon as `IsKnockedDown` is true.
- **A panel keeps its viewers until something closes it.** The base class checks reach only when a panel opens. `GravityGeneratorInterfaceController` asks `MachineInterfaceOperatorResolver.TryResolveOperator` (hand able to act and in reach, not inside anything) on each tick and each breaker press, as this switch reaches the whole station.
- **Gravity off must not mean vacuum:** `HumanoidSpaceSupport.GetSupportAt` now folds in station gravity. Anything that asks "is this open space" for air, exposure or ambience must call `GetDeckAt`, or a station that loses gravity also suffocates. `HumanHealthController`'s environment check is the one caller that does today.
- **A weightless ragdoll keeps its root on the deck:** `Ragdoll.AlignToHips` puts the root on the floor under the hips wherever there's a deck (`GetDeckAt`), gravity or not, as `GetSupportAt` reads gravity off as open space. Under the hips' height, a body that got up from under the ceiling stood with its capsule through it (2026-12-20). Over open space the root is at the deck's height too.
- **A float has to be brought back down:** its coast is planar, so with no gravity a body kept any height it gained (the controller steps up onto furniture, a ragdoll got up high or on top of a wall). It then caught on door frames and drifted over the 2 m walls. Each float step now ends with `ZeroGravityRules.SettleToDeck` (body, jetpack, `VehicleStep.Drift`), and a weightless ragdoll's hips sink back above 1 m (`RagdollGravity`): the ceiling is at 2.5 m, over the walls, so it doesn't hold a body in its room (2026-12-27). Over open space there is no floor to end that sink, so it eases out by 0.3 m; before, the body went on below the deck until the station-bounds rescue. The sink goes by the whole body's speed: by the hips', a tumbling body bobbed up and down for good.
- **Invincible bodies float too:** `HumanoidSpaceSupport.GetSupportFor` treats an `EntityInvincibility` body as standing on deck wherever it is (it walks over open space), then applies gravity, so it floats when the station's gravity is off (owner, 2026-12-20). The rule is `HumanoidSpaceSupport.SupportFor`, tested in `GravitySupportTests`.
- **Floating isn't open space any more:** `HumanoidLivingController.Snapshot.IsFloating` is true for anyone floating in a room with gravity off. `AmbienceSubSystem.InOpenSpace` reads it, but only uses it where the atmos cell reads Unknown and for the space bed, which also needs the listener outside every area. A new check that keys on `IsFloating` alone will call a gravity-less room open space.
- **Footprint offset:** multi-tile furniture covers the anchor and the tiles toward local -X and -Z (`TileObjectSo.GetGridOffsetList`). The recipe moves the baked mesh by (-1, 0, -1) and puts `Core` there. Centring the mesh on the root instead puts two thirds of it outside its tiles.
- **Power is read only on change:** the generator calls `SetPower` when `PowerStatus` flips, like /tg/'s `power_change()`. Calling it every step would turn a full, idle generator back to charging each time.

## Tests

- EditMode: `Tests/EditMode/Gravity/GravityGeneratorRulesTests.cs` (spin-up and run-down timing, breaker, power back mid-run-down, the core's level and ring fill, pulse, the no-generator rule and the command's override of it, forced on and off, field brute and reach), `GravityRecountTests.cs` (the recount as generators turn off, leave or are destroyed, and `gravity off` ending with the round on a map with none), `GravitySupportTests.cs` (who floats, and boots gripping on a floating body) and `GravityGeneratorPanelTests.cs` (snapshot round-trip, Charge Mode text and tones, the time to full or empty, the chip, room power apart from the breaker, bar tones, locked switch, and who may press the breaker). Liquid: `FloorLiquidTests.Weightless_HoldsStill_ThenSpreadsWhenGravityReturns` and `FloorLiquidHeatTests.ADrain_DrainsNothing_WhileTheStationHasNoGravity`.
- PlayMode: `EvaGearScenarios.Magboots_SwitchedOnWhileFloating_PutTheBodyBackOnTheDeck`, with the station's gravity off. It's the only check that the movement asks for the grip, so keep it. `EnvironmentScenarios.FloatingBody_KnockedDown_IsNotLiftedByItsBob`.
- Not covered: a PlayMode scenario that places a generator and cuts its APC.

## Depends on / Used by

- Depends on: Electricity (`BasicPowerConsumer`, area APC power), Health (`HumanHealthController.ApplyDamage`), Audio (`AudioSubSystem` clips by id), Screens (`CameraFollow.AddImpulse`), Core (`SimulationClock`, `SceneRegistry`), Rounds (`RoundStateUpdated`).
- Used by: Entities (`HumanoidSpaceSupport`, `HumanoidLivingController`), and through `GetSupportAt` the ragdoll, item physics, slip launch and dragging. Gravity never uses Entities.

## Related docs

- [gravity.md](../../design/gravity.md) — the design
- [machine-interface.md](machine-interface.md) — panels
- [electricity.md](electricity.md) — area power
- [entities.md](entities.md) — floating and zero-g movement
