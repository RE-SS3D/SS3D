> Code paths: Assets/Scripts/SS3D/Systems/Stamina/
> Entry points: StaminaController, StaminaFactory
> Status: partial
> Verified: b8fc0bbd6 — 2026-12-30

# Stamina

## Overview

Phase **7a-core** rewrite per [stamina.md](../../design/stamina.md) and health plan Phase 7a. Fast exertion pool with health-modulated regen (heart/lungs/blood), carried-weight encumbrance from [inventory](inventory.md) `HumanInventory.CarriedWeight`, sprint drain in the movement step, and push-past-empty → `HumanHealthController.ApplyOxyDebt`. **No permanent stamina bar** — obsolete `StaminaBarView` / PlayerCanvas bar purged.

Actions are **not** hard-locked at zero (`CanCommenceInteraction` / `CanContinueInteraction` always true). Sprint (M1m): only gait above walk drains (`SprintExertion.DrainFraction`, 0.4 stamina/s at run, so a full pool lasts about 25 s), scaled by the share of the step the body really moved (`BodyExertion.DrainFraction`), and regen pauses until 1 s after the last sprint drain. The drain runs in the server's movement step (`StaminaController.StepSprint`, [body network](body-network.md) P4.3); the owner predicts it with `PredictedExertion`, which each movement reconcile resets to the server's pool (`BodyMoveReconcile.Exertion`), so its step reads the same speed. Movement reads `StepExertionPenalty` (the pool on the server, the prediction on a client owner) through `SprintExertion.MovementSpeedFactor` — full speed down to 25 % stamina, then a ramp to 0.55× at empty — in `HumanoidLivingController`; the same factor drives `LocomotionPlaybackRate` (animator `LocoRate`), so exhausted feet slow on every peer. The linear penalty feeds combat performance (combat plan Phase 4): `RangedWeaponProfile.ExhaustionSpreadDegrees` widens the ranged accuracy cone and `MeleeHitInteraction.ComputeExertionTimeMultiplier` (up to 1.6x) lengthens melee windup/recovery. Ranged fire and melee swings both drain via `StaminaController.ServerDepleteStamina` (`RangedWeaponProfile.StaminaCost` / `MeleeWeaponProfile.StaminaCost`). Block stamina drain and dedicated winded screen FX are still deferred (block itself has no interaction yet — combat plan Phase 6, optional).

Posture scales regen ([health parity plan](../../archive/plans/health-gitbook-parity.plan.md) slice 4b): Downed ×1.75, standing still ×1.25, moving ×1.0, and a timed knockdown gets no bonus so the taser follow-up window holds (`StaminaPosture.RegenScale`).

Going without a drug the body needs slows regen by a tenth a stage (`Addiction.StaminaRecovery`, from `HealthSnapshot.Withdrawal`, [health](health.md)).

## Start here

- `Assets/Scripts/SS3D/Systems/Stamina/StaminaController.cs` — networking, modifiers, overdraw → oxy
- `Assets/Scripts/SS3D/Systems/Stamina/Stamina.cs` / `IStamina.cs` — pool math
- `Assets/Scripts/SS3D/Systems/Stamina/StaminaFactory.cs` — defaults
- `Assets/Scripts/SS3D/Systems/Stamina/StaminaPosture.cs` — posture regen scale and `StillnessTracker` (pure, EditMode-tested)
- `Assets/Scripts/SS3D/Systems/Stamina/SprintExertion.cs` — sprint drain, regen delay and movement slowdown curve (pure, EditMode-tested in `SprintExertionTests`)
- `Assets/Scripts/SS3D/Systems/Stamina/PredictedExertion.cs` — the owner's predicted exertion between reconciles (pure, `PredictedExertionTests`); `BodyExertion` in `Entities/Humanoid/BodyExertion.cs` wires it into the step
- `Assets/Scripts/SS3D/Systems/Health/HumanHealthController.cs` — `ApplyOxyDebt` / `ApplyOxyRelief`
- `Assets/Scripts/SS3D/Systems/Stamina/StaminaPersonalAudioMapper.cs` — stamina → personal breathing intensity

## Extension points

- Combat drains: melee swings and ranged fire both call `ServerDepleteStamina` via their profile's `StaminaCost` ([combat](combat.md)); block drain still deferred (no block interaction exists yet).
- Compact HUD indicator near vitals: Main HUD / Phase 6 — do not revive `StaminaBarView`.
- Personal breathing cue: [audio](audio.md) via `StaminaPersonalAudioMapper` (`PersonalAudioSubSystem.SetStaminaBreathingIntensity`), driven from `StaminaController.SyncCurrentStamina`'s `IsOwner` gate — max-merged with health labored breathing.

## Pitfalls

- **Do not reintroduce a permanent stamina bar** on PlayerCanvas — design forbids permanent chrome; oxy/exhaustion feedback rides health screen-effects + future vitals.
- **Regen delay is sprint-only:** `StepSprint` resets the regen timer; combat `ServerDepleteStamina` does not, so swings and shots do not pause regen. Change both together if that rule widens, and `PredictedExertion.Step` with them: the owner's prediction must follow the server's pool tick for tick.
- **Movement slowdown is not the linear penalty:** reticle bloom and melee timing scale with `ExertionPenalty` from the first point spent; movement must go through `SprintExertion.MovementSpeedFactor`, or the "sluggish at half stamina" feel returns.
- **Stillness is the server's transform, never a client velocity:** `StillnessTracker` measures the planar path the server's transform travels per 0.5 s window, still below 0.1 m/s. Since body network state P4.2 the server steps a body's walk itself, so this is the server's own root. `HumanoidBodyStateMachine`'s velocity is client-fed; don't use it for regen. A body counts as moving until its first full window.
- **Modifier refresh is server-tick:** organ function is read each server update, and `CarriedWeight` twice a second (weighing goes through every bag, so a pick-up shows in the pool within 0.5 s) — clients see synced `CurrentStamina` / `ExertionPenalty` SyncVars.

## Tests

- `Testing/ui/validate.sh --steps compile,editmode`: `StaminaTests` (pool math, posture scale, stillness tracker), `SprintExertionTests` (drain fraction, regen delay, slowdown curve), `PredictedExertionTests` (the prediction follows the server's pool, replays from a reconciled tick), `StaminaPersonalAudioMapperTests`.
- `Testing/ui/validate.sh --steps mppm:server-walking`: the honest walk's run must drain the server's pool, and the owner's predicted peak must match the server's within 0.01.

## Depends on / Used by

- **Depends on:** [health](health.md), [inventory](inventory.md), [entities](entities.md) (`Ragdoll.IsKnockdownTimed` for posture regen), [audio](audio.md) (`PersonalAudioSubSystem`)
- **Used by:** [interactions-runtime](interactions-runtime.md) (`Hand` gates — currently always allow), [combat](combat.md) (swing/fire drains + exertion feedback into windup/cone), movement controllers, Main HUD ranged reticle bloom (`ReticleReadout.Bloom01`)

## Related docs

- Design (read-only): [stamina.md](../../design/stamina.md), [inventory-storage.md](../../design/inventory-storage.md) §10, [armor.md](../../design/armor.md) §4
- [health_implementation_plan.md](../../plans/health_implementation_plan.md) Phase 7a
- [health-gitbook-parity.plan.md](../../archive/plans/health-gitbook-parity.plan.md) slice 4b (posture)
- [INDEX.md](../INDEX.md)
