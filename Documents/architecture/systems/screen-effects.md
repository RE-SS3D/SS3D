> Code paths: Assets/Scripts/SS3D/Systems/ScreenEffects/
> Entry points: ScreenEffectsSubSystem
> Status: partial
> Verified: 7785df8dc — 2026-11-06

# Screen-space effects

## Overview

Client-only URP Volume overlays for diegetic feedback from [main-hud](../../design/main-hud.md) §5: temperature, fire/freezing, low oxygen, dying/critical, blood-loss tunnel vision, concussion, unconsciousness, heavy gravity, plus momentary melee hit flash, blast flash and the station-detonation white-out. Driven by intensity (0..1) via `SetEffect` / `TriggerHitFlash` / `TriggerBlastFlash` / `TriggerWhiteout`. Also hosts `SetUiBackdropBlur`, which drives Dual Kawase fullscreen blur (`UiBackdropBlurContext` → [rendering](rendering.md) `UiBackdropBlurRendererFeature`) for soft world focus behind sharp UI Toolkit overlays — separate from `ScreenEffectType` so health clears do not wipe it. Diegetic panels also paint a dark UITK scrim on the overlay root.

**Health wiring shipped:** local-owner [health](health.md) drives dying/blood-loss/oxy/concussion/unconscious via `HealthScreenEffectMapper`, and hit flash via `HumanHealthController` TargetRpc. While dying/critical is active, LowOxygen screen intensity is attenuated so the red heartbeat blink reads; unconscious uses a world-only flat blackout (no pulsed red veil). Dying pulses Dual Kawase via the same `UiBackdropBlurContext` as machine UI (max of UI vs health channels). Temperature/fire/frost are driven from synced `HealthSnapshot.Environment` via `AtmosScreenEffectMapper` (F1 → Screen Effects / `screeneffect` still for debug solos). Blast flash is fired by [structural-destruction](structural-destruction.md) `BlastVfxPresenter` (distance-gated from the controlled body). It drives a 6 EV full-frame exposure flash with a 40 ms attack and 650 ms recovery, plus a warm-white vignette; health and station white-out keep their own channels.

Bootstraps itself with `RuntimeInitializeOnLoadMethod` (not in Boot.unity) so it can land without scene YAML edits.

**Condemned UI:** Screen Effects debug Canvas (F1 tool) (`ScreenEffectsDebugMenuView`) — do not port to UITK; delete when health rewrite absorbs debug. Volume/effect path stays.

**Room light (sodium):** each frame after the suppression gate, a crossfaded saturation term follows the local player object (body or ghost): `PollRoomLight` resolves its area every 0.25 s and adds `LightProfiles.ViewSaturationOffset` (the room's [area](area.md) light profile `Desaturate`, −30 for sodium) while that area's lighting state is Normal. Emergency, Dark and a switched-off room remove it. It joins the body terms' clamped sum, so a strong body effect can hide it ([plan](../../archive/plans/room-light-profiles.plan.md)).

**Heavy gravity ([gravity](gravity.md) §4):** `HeavyGravity` is the one sustained effect no mapper drives. `ProbeGravity` sets it every frame from `StationGravity.InHeavyField` at the local living body (a `HumanoidLivingController` on the player object, so ghosts get nothing). It rises at 4/s and falls at 1.2/s. Its onset slam is the gap to `_gravitySettled`, as for heat. It drives the volume's `LensDistortion` (`ApplyLensDistortion`): a bulge that throbs on a 0.85 s heartbeat, x and y multipliers that squeeze in turn, and a centre pulled down. It also adds a dark green vignette, colour fringing and −35 saturation.

**Shock (health.md §7):** `Shock` (grey vignette + desaturation, staged by `ShockSimulation.FeelIntensity`) and `ShockBuildUp` (a dark heartbeat pulse while pending pain will put a standing body down) come from `HealthScreenEffectMapper`; `SensesView` takes the hearing down with it (`HealthPersonalAudioMapper.ComputeMuffle` into [audio](audio.md)'s `LocalHearing`).

**Flash (health.md §5a):** [health](health.md)'s `SensesView`, a component it puts on this subsystem's object while there is something to show, lays a white sheet over the whole screen and writes `Concussion`, each frame from the snapshot. The sheet is not a `ScreenEffectType`: it is an element of the [UI shell](ui-shell.md)'s `Diegetic` layer, so it covers the HUD, storage and machine panels but not the Escape menu, and lets clicks through. It thins as an unconscious player's blackout comes up. White, or near-black with the player's Dark flashes setting (`.screen-flash` in `ss3d-tokens.uss`).

**Drunk (chemistry.md §8a):** `Drunk` rolls the camera slowly from side to side (`CameraFollow.Sway`, at most 3.5°); it also drives the strong Kawase blur and colour fringing, by its square, with `Concussion`'s softer blur added from level 71.

**Trip (chemistry.md §8b):** `HealthScreenEffectMapper` drives `Trip` from `HealthSnapshot.Trip`. No URP override can draw it, so the subsystem sets the strength on its own `TripVolume` (less while dying, short of oxygen or blood, or in shock, whose cues show through), and [rendering](rendering.md)'s `TripRendererFeature` draws it.

**A medipen's rush (chemistry.md §9):** `Medipen` tells the injected body's owner (`TargetRush`), whose client calls `InjectionRushView.Play()`. The view is a component on this subsystem's object with a volume of its own, at priority 101 over the subsystem's 100: vignette, colour fringing and [rendering](rendering.md)'s `EdgeBlurVolume`, all at full, and the volume's **weight** follows `InjectionRush.Strength`. So it mixes with whatever the subsystem shows and needs no `ScreenEffectType`. Do the same for another short, one-off look.

## Start here

- `Assets/Scripts/SS3D/Systems/ScreenEffects/ScreenEffectsSubSystem.cs` — Volume + world blackout + ember/frost particles; `SetEffect` / `TriggerHitFlash` / `TriggerBlastFlash` / `TriggerWhiteout` (post-exposure burn to white plus a white vignette) / `SetUiBackdropBlur`
- `Assets/Scripts/SS3D/Systems/ScreenEffects/StationDetonationPresentation.cs` — station detonation ([2026-11_round-end-loop](../../archive/architecture/2026-11_round-end-loop.md) Decision 19): white-out plus a heavy `CameraFollow.AddImpulse`; the round-end overlay waits while `IsPlaying`
- `Assets/Scripts/SS3D/Systems/ScreenEffects/ScreenEffectType.cs` — sustained effect enum
- `Assets/Scripts/SS3D/Systems/Health/HealthScreenEffectMapper.cs` — `HealthSnapshot` → health-driven intensities
- `Assets/Scripts/SS3D/Systems/ScreenEffects/ScreenEffectsDebugMenuView.cs` — Screen Effects tool opened from F1 (lazy uGUI build)
- `Assets/Scripts/SS3D/Systems/IngameConsoleSystem/Commands/ScreenEffectCommand.cs` — `screeneffect set <effect> <0-1>` / `screeneffect release`
- `Assets/Scripts/SS3D/Systems/IngameConsoleSystem/Commands/ScreenEffectHitFlashCommand.cs` — hit-flash trigger

## Extension points

- Atmos integration: call `SetEffect` for HotRoom/OnFire/ColdRoom/Freezing from temperature/fire state (leave health types alone). `Scorching` is the exception: `AtmosScreenEffectMapper` only hands over the local body with `SetHeatProbe`, and `ScreenEffectsSubSystem` reads the air under it every frame from the client atlas (`AtmosRenderContext.Snapshot.TemperatureData`).
- New sustained effect: add to `ScreenEffectType`, handle in `ScreenEffectsSubSystem` update/composite, expose in debug menu + command usage string.
- UI focus blur: the lobby and Escape menu call `SetUiBackdropBlur(0..1)` while open and clear it on close; machine panels don't blur. Strength feeds `UiBackdropBlurContext` (Dual Kawase), not Volume DoF.

## Pitfalls

- **A flash fire must hit at once:** `HealthSnapshot.Environment` arrives once per health tick (1 s), which made a room going from 293 K to 1000+ K feel like nothing until critical. `Scorching` (363 K → 1500 K, log scale) reads the client atlas per frame instead, rises at 8/s and falls at 0.5/s. Its onset shock is the gap between the heat now and `_heatSettled` (which catches up at 0.6/s): heavy Dual Kawase blur, a white glare of up to about 1.5 EV and extra haze that ease off over a second or two. The heat haze itself is drawn by the atmos distortion pass from `AtmosRenderContext.PlayerHeatHaze` (owner-tuned 2026-12-09).

- **Unconsciousness must black out the world, not menus:** `ScreenEffectsSubSystem` writes `UiBackdropBlurContext.BlackoutIntensity`; the URP backdrop pass blends black after post-processing and before overlay UI. Do not restore the old sorting-order-999 blackout Canvas.
- **Other players wipe your overlays:** `ScreenEffectsSubSystem` is global. Only clear health-driven intensities from a controller that was driving them (`_drivingLocalScreenEffects`); never `Clear` on every non-owner mind change.
- **A flash never flickers:** `SensesView` rises over 0.2 s and falls with the level; a second flash merges into the first. Don't trigger it from anything that repeats, and don't add a pulse to it.
- **Do not fold UI blur into `ScreenEffectType`:** `HealthScreenEffectMapper.Clear` zeros health types; UI backdrop blur must stay on the separate `SetUiBackdropBlur` path.
- **Critical washed out by LowOxy + Unconscious:** mapper attenuates LowOxygen under dying; compositor scales oxy vignette. Dying is a hard heartbeat blink (vignette + Dual Kawase), not a soft continuous red. Unconscious blackout stays flat opaque black — do not pulse/tint it with dying (that looked worse than the old ending).
- **Kawase is shared:** `SetUiBackdropBlur` (the lobby menu) and health dying both write channels; `UiBackdropBlurContext.Intensity = max(ui, health)`. Do not have health call `SetUiBackdropBlur` directly or it will fight the menu's open/close.
- **Debug panel / screeneffect wiped by health:** live `HealthScreenEffectMapper.Apply` overwrites health channels every snapshot. The Screen Effects panel holds `SetDebugOverrideActive(true)` while open; `screeneffect` engages the same override until `screeneffect release` or panel close. Mappers must no-op Apply/Clear while override is active.
- **Sodium is screen-space, not per light:** the term greys the whole view while the viewer stands in a Normal-lit sodium room, including flashlights, fire and a lit hallway seen through the door, and it stops at the room boundary. A per-light version needs the station shader and is deferred. The strength is `LightProfile.Desaturate` in `LightProfiles.cs` (0.3 after the 2026-12-08 tuning; 0.6 washed the orange to brown-grey).
- **A screen effect wiped the gameplay grade:** a `ColorAdjustments` added with every parameter overridden at priority 100 replaces the gameplay profile's contrast and colour filter whenever it is active, which shows as a grade jump at a room's door once a long-lived term (sodium) keeps it on. Override only the parameters a frame drives (`overrideState` per parameter, set in `ApplyColorAdjustments`).
- **Map editor camera carried the player's damage overlay:** the editor camera is not the in-body camera, but health/atmos mappers kept writing intensities every snapshot. `MapEditorSubSystem` now toggles `SetGameplayFeedbackSuppressed`; suppressed frames zero *current* intensities and hide hit/blast/whiteout while keeping authored targets, so effects fade back after close. Do not clear targets on suppression. Hit 2026-11-04 (henkhooft/SS3D#126).

## Tests

- `ScreenEffectColorAdjustmentsTests` (EditMode) covers the per-parameter override: a saturation-only cue (shock, sodium) leaves contrast and the colour filter to the gameplay grade.
- `LightProfileTests` (EditMode) covers the sodium gate (`ViewSaturationOffset`: Normal only, other profiles and unknown ids none).
- `validate.sh --steps scenarios:NukeOps` (`NukeOpsScenarios`) checks the host client plays the detonation white-out.
- `LobbyLifecyclePilot.RunHealthRegressions()` runs a short host scenario for critical item drop/pickup refusal and recovery, blackout with Escape open, ghost FOV and respawn. The full sandbox pilot includes the same checks. Review `sandbox-blackout-menu.png`.

## Depends on / Used by

- **Depends on:** URP Volume stack on the player camera; [gravity](gravity.md) `StationGravity.InHeavyField` for `HeavyGravity` (one way: gravity never reads screen effects)
- **Used by:** [health](health.md) (local-owner snapshot + hit flash + `AtmosScreenEffectMapper` from Environment); [structural-destruction](structural-destruction.md) (blast flash); the lobby menu (UI backdrop blur); [rounds-lobby](rounds-lobby.md) (`RoundSubSystem` RPC plays the detonation white-out; round-end overlay waits on it); [tile](tile.md) map editor (`SetGameplayFeedbackSuppressed`); reads [area](area.md) lighting state and light profile for the sodium term; [ingame-console](ingame-console.md) debug commands

## Related docs

- Design (read-only): [Documents/design/main-hud.md](../../design/main-hud.md) §5
- Plan: [health_implementation_plan.md](../../plans/health_implementation_plan.md) (Phase 6 screen feedback shipped; vitals cluster still open)
- Effort: [2026-07_screen-space-effects.md](../../archive/architecture/2026-07_screen-space-effects.md); turf temp/fire via [2026-07_health-env-feel.md](../../archive/architecture/2026-07_health-env-feel.md)
- [2026-07_agent-first-composition](../2026-07_agent-first-composition.md)
