> Code paths: Assets/Scripts/SS3D/Systems/Abilities/, Assets/Scripts/SS3D/Systems/Entities/Observing/
> Entry points: AbilitySubSystem, IAbilitySource, AbilitySlotModel, GhostJumpAbility, GhostJumpRules
> Status: partial
> Verified: c7ae1f998 — 2026-12-07

# Abilities

## Overview

The ability bar ([main-hud.md](../../design/main-hud.md) §8a): every verb the thing you control grants you goes on one bar of key-bound slots, hidden while empty. Its first and only ability is a ghost's jump to a player ([observer.md](../../design/observer.md) §3, catalog U37). Plan: [ghost-jump-ability-bar](../../plans/ghost-jump-ability-bar.plan.md).

**Built so far (blind lane):** the slot model, the client subsystem, the Ability 1–9 keys, the jump's rules, RPCs and rate limit. **Not built yet:** the bar and picker views (UI Toolkit, after the owner approves the UI bible's `ability-bar` and `ghost-jump` cards), the Ghost.prefab recipe that adds `GhostJumpAbility`, the scenario and the MPPM check. Until the recipe runs, no ghost has the ability and the bar stays empty.

- **Sources register themselves.** An `IAbilitySource` on what the local player controls calls `AbilitySubSystem.Register` while its client owns it (`OnStartClient`, `OnOwnershipClient`) and `Unregister` when it stops or loses ownership. So the bar follows death, respawn, reconnect and round end through the sources' own lifecycle, and `Systems/Abilities` never depends on `Systems/Entities` (a G4 folder cycle otherwise). This replaces the plan's "gathers sources on the local entity".
- **Slots:** grant order, fixed, at most 9; slot *n* on key *Ability n+1*. A slot is available, or active while its ability's panel is open. No unavailable, cooldown or charge states yet.
- **Keys:** the `Abilities` map in `Controls.inputactions` (digits 1–9), enabled only in the `Gameplay` input context, so text entry, the console, menus, machine screens and the map editor (which reads 1–5 itself) never fire a slot. Listed under **Abilities** in the Controls tab.
- **The use is a request.** Pressing the ghost jump's slot opens the picker and sends an owner-only `CmdRequestRoster`; the server answers by TargetRpc to that ghost's owner only. A pick sends `CmdJump(objectId)`; the server looks the target up again among its own players (`GhostJumpRoster.Gather`), checks it (`GhostJumpRules.CheckTarget`), moves the ghost with `HumanoidGhostController.ServerTeleport` and answers with an outcome the client turns into "Jumped to X" or "X is no longer there".
- **Who is listed:** spawned players (living, Downed and critical among them, and ghosts; observers by account) and player corpses still in the world (`CorpseOwner`, added by `Human.Kill` because the ghost takes the mind away). Mindless bodies are never listed. One row per object, living beating ghost beating corpse. Antagonists get their own group and tag only while `ServerSettings.RespawnEnabled` is off; while it's on they read as crew with no job.
- **Rate limit:** `GhostJumpLimiter`, 4 requests per second per client over list and jump requests together; over the limit is dropped without an answer; cleared on disconnect.
- **Server-granted abilities (roles, items, borg modules) are a named seam, not built.** A second kind of `IAbilitySource` registers from the client when the server grants it; the bar needs no change.

## Start here

- `Assets/Scripts/SS3D/Systems/Abilities/AbilitySubSystem.cs`: client registry, key binding, `KeyLabel`; bootstrapped by `SystemsBootstrap` after `InputSubSystem`
- `Assets/Scripts/SS3D/Systems/Abilities/AbilitySlotModel.cs`, `IAbilitySource.cs`, `AbilityDefinition.cs` (ScriptableObject: id, name, description, `VectorImage` icon)
- `Assets/Scripts/SS3D/Systems/Entities/Observing/GhostJumpAbility.cs`: the ghost's source; RPCs, client roster snapshot, `RosterReceived`, `ResultReceived`
- `Assets/Scripts/SS3D/Systems/Entities/Observing/GhostJumpRules.cs`: pure rules (who may use it, roster groups and order, the antagonist gate, target check, landing, result lines); `GhostJumpRoster.cs` turns the server's players into candidates; `GhostJumpLimiter.cs`; `CorpseOwner.cs`; `GhostRosterClient.ReceivedCount` for tests
- `ghostjump [target]` (`GhostJumpCommand`) shares `GhostJumpRules` (refusal, landing) and still jumps to the station spawn with no target

## Extension points

- **A new ability:** an `AbilityDefinition` asset plus a component implementing `IAbilitySource` that registers with `AbilitySubSystem` while the local player controls it, added to its prefab by a tier-B recipe. Its use goes through its own owner-only ServerRpc, checked on the server. Never a button of its own (owner, 2026-12-07).
- **Internals and Magboots** move onto the bar in their own PR (plan owner answer 4).

## Pitfalls

- **Every client observes every `Human`,** so roster data must go by TargetRpc to the asking ghost only, never a SyncVar or ObserversRpc: a living client must never learn who is an antagonist ([observer.md](../../design/observer.md) §1).
- **`EntitySubSystem` is over the class-size cap,** so the corpse list is read from `SceneRegistry<CorpseOwner>`, not a new accessor on the partial.
- **Unproven: a remote ghost's own position update may snap it back after a jump** (plan risk 1). `ServerTeleport` sends a TargetRpc so the owner moves too; `mppm:ghost-jump` is the check.

## Tests

- EditMode: `GhostJumpRulesTests`, `GhostJumpLimiterTests`, `AbilitySlotModelTests`. The console path: `ConsoleToolScenarios.GhostJump_RefusedAlive_JumpsToStationAndStays`.
- To come (rig lane): `scenarios:GhostJump`, `mppm:ghost-jump`, `visual`.

## Depends on / Used by

- Depends on: [inputs](inputs.md) (the Abilities map), [entities](entities.md) (ghosts, minds, `EntitySubSystem.SpawnedPlayers`, `IsObserver`), [gamemodes-roles-traits](gamemodes-roles-traits.md) (`RoleSubSystem.TryGetRole`, `IsOperative`), [rounds-lobby](rounds-lobby.md) (`ObserveRules.StationLoaded`, `ServerSettings.RespawnEnabled`).
- Used by: the HUD's bar view once ported ([ui-shell](ui-shell.md)).

## Related docs

- [main-hud.md](../../design/main-hud.md) §8a, [observer.md](../../design/observer.md) §3
- [ghost-jump-ability-bar plan](../../plans/ghost-jump-ability-bar.plan.md); the UI bible's `#pending/ability-bar` card
