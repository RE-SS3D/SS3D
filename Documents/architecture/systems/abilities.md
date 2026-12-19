> Code paths: Assets/Scripts/SS3D/Systems/Abilities/, Assets/Scripts/SS3D/Systems/Entities/Observing/, Assets/Scripts/SS3D/Systems/Health/EvaGearAbilities.cs, Assets/Scripts/SS3D/Systems/Health/CarriedAbilities.cs, Assets/Scripts/SS3D/Systems/Inventory/Items/ICarriedAbilityProvider.cs
> Entry points: AbilitySubSystem, IAbilitySource, AbilitySlotModel, GhostJumpAbility, GhostJumpRules, EvaGearAbilities, CarriedAbilities
> Status: partial
> Verified: 2906240e2 — 2026-12-16

# Abilities

## Overview

The ability bar ([main-hud.md](../../design/main-hud.md) §8a): every verb the thing you control grants you goes on one bar of key-bound slots in the top-left corner, hidden while empty. Its abilities are a ghost's jump to a player ([observer.md](../../design/observer.md) §3, catalog U37) and the living's gear switches ([armor.md](../../design/armor.md) §6). Plan: [ghost-jump-ability-bar](../../plans/ghost-jump-ability-bar.plan.md).

**Built** (2026-12-07): the slot model, the client subsystem, the Ability 1–9 keys, the jump's rules, RPCs and rate limit, the Ghost.prefab recipe, and the bar and picker views (UI bible cards `ability-bar` and `ghost-jump`, approved by the owner); internals, magboots and the suit helmet as living abilities, with the locked state and abilities' own keys (2026-12-16). Not built: the picker's fade-in (waits for UiMotion).

- **Sources register themselves.** An `IAbilitySource` on what the local player controls calls `AbilitySubSystem.Register` while its client owns it (`OnStartClient`, `OnOwnershipClient`) and `Unregister` when it stops or loses ownership. So the bar follows death, respawn, reconnect and round end through the sources' own lifecycle, and `Systems/Abilities` never depends on `Systems/Entities` (a G4 folder cycle otherwise). This replaces the plan's "gathers sources on the local entity".
- **Slots:** grant order, fixed, at most 9; slot *n* on key *Ability n+1*. A slot is available, active (panel open or switch on) or locked (faded; `IsLocked`). A switch (`IAbilitySwitch`, a marker on an `IAbilitySource`: an item you turn on) is green while on and its name says On or Off; a panel ability open is a light fill. No cooldown or charge states yet. A source's `Hotkey` (an `InputAction` of its own) is bound while it is registered and printed on the slot in place of the slot's key.
- **Gear switches:** `EvaGearAbilities` on the Human root holds one source (an `IAbilitySwitch`) per switch of `EvaGearController` and, for the body the local client owns, registers each while its gear is worn (`InternalsAvailable`, `MagbootsAvailable`, `HelmetAvailable`), active while on, locked while `!CanSwitch`. It polls each frame, so death and mind swaps drop the slots with ownership. A use is the controller's existing owner-only ServerRpc.
- **Carried-item switches** (2026-12-19, [meson-vision](../../plans/meson-vision.plan.md)): `CarriedAbilities` on the Human root draws one slot per `ICarriedAbilityProvider` item sitting directly in one of the body's containers (hand, pocket, belt, worn; never inside a bag) whose `OffersAbilityIn(container type)` says yes. The T-ray scanner is the first (`fov.md` §6b). It follows `HumanInventory`'s content events and rebuilds only then, polls ownership and `CanUseArms` each frame like `EvaGearAbilities`, and a press is the owner-only `CmdToggle(NetworkObject)`: the server finds the item in this body's containers again, checks the provider, the container type and the arms, then calls `ServerToggleAbility`. Meson goggles have no switch (on while worn, owner 2026-12-19).
- **Names:** `AbilityBarView.ShowNames`, set each frame from `SearchClickInput.IsModifierHeld`: a slot's name shows only while examine (Shift) is held, for the living and a ghost alike (owner, 2026-12-16).
- **Keys:** the `Abilities` map in `Controls.inputactions` (digits, but J for Ability 1 and none for Abilities 2 and 3, since 2 is the intent toggle (owner, 2026-12-12) and 1 and 3 are the alternative camera's snaps; `AbilitySlotModel.DefaultKeyLabel` prints the same, and `InputKeyClashTests` checks the two never share a key), enabled only in the `Gameplay` input context, so text entry, the console, menus, machine screens and the map editor (which reads 1–5 itself) never fire a slot. Listed under **Abilities** in the Controls tab.
- **The use is a request.** Pressing the ghost jump's slot opens the picker and sends an owner-only `CmdRequestRoster`; the server answers by TargetRpc to that ghost's owner only. A pick sends `CmdJump(objectId)`; the server looks the target up again among its own players (`GhostJumpRoster.Gather`), checks it (`GhostJumpRules.CheckTarget`), moves the ghost with `HumanoidGhostController.ServerTeleport` and answers with an outcome the client turns into "Jumped to X" or "X is no longer there".
- **Who is listed:** spawned players (living, Downed and critical among them, and ghosts; observers by account) and player corpses still in the world (`CorpseOwner`, added by `Human.Kill` because the ghost takes the mind away). Mindless bodies are never listed. One row per object, living beating ghost beating corpse. Antagonists get their own group and tag only while `ServerSettings.RespawnEnabled` is off; while it's on they read as crew with the cover job Assistant (Civilian), since a blank job would single them out. A dead player is one row, their body; their ghost shows only once the body is gone.
- **Rate limit:** a `RequestLimiter` (`SS3D.Core`) of `GhostJumpAbility.MaxRequestsPerSecond` (4) requests per second per client over list and jump requests together; over the limit is dropped without an answer; cleared on disconnect.
- **Server-granted abilities (roles, items, borg modules) are a named seam, not built.** A second kind of `IAbilitySource` registers from the client when the server grants it; the bar needs no change for an ability that only acts on `Activate()`. An ability with a panel of its own does: `AbilityBarUiSubSystem` finds the ghost jump by type to bind its picker. A panel hook on `IAbilitySource` is the follow-up when a second panel ability arrives (independent review of PR #1670).

## Start here

- `Assets/Scripts/SS3D/Systems/Abilities/AbilitySubSystem.cs`: client registry, key binding, `KeyLabel`; bootstrapped by `SystemsBootstrap` after `InputSubSystem`
- `Assets/Scripts/SS3D/Systems/Abilities/AbilitySlotModel.cs`, `IAbilitySource.cs`, `IAbilitySwitch.cs`, `AbilityDefinition.cs` (ScriptableObject: id, name, description, a `VectorImage` icon or a `Sprite`)
- `Assets/Scripts/SS3D/Systems/Entities/Observing/GhostJumpAbility.cs`: the ghost's source; RPCs, client roster snapshot, `RosterReceived`, `ResultReceived`
- `Assets/Scripts/SS3D/Systems/Entities/Observing/GhostJumpRules.cs`: pure rules (who may use it, roster groups and order, the antagonist gate, target check, landing, result lines); `GhostJumpRoster.cs` turns the server's players into candidates; `CorpseOwner.cs`; the rate limit is the shared `Assets/Scripts/SS3D/Core/RequestLimiter.cs`; `GhostRosterClient.ReceivedCount` for tests
- `Assets/Scripts/SS3D/UI/MainHud/Abilities/`: `AbilityBarUiSubSystem` (client host on the Hud layer, self-bootstrapped; hides under the MachineUI, MapEditor and Menu input contexts; while the picker is open Escape closes it instead of opening the menu), `AbilityBarView` (top-left zone pushed down; rebuilds slots only when the abilities change, so a flipped switch keeps its hover; `ShowNames` puts `ability-dock--names` on the dock, which the USS needs before it shows a name), `GhostJumpPickerView` (under the bar), catalog `AbilityBarAssetCatalog` (umbrella UI catalog rebuild), USS `Assets/Content/Systems/UI/MainHud/Abilities/AbilityBar.uss` over `ui-tokens.uss`
- `Assets/Scripts/SS3D/Systems/Health/CarriedAbilities.cs`: carried items' switches; recipe `Systems/Entities/Editor/CarriedAbilitiesPrefabSetup.cs` (Human Run All); the T-ray's definition `Assets/Content/Systems/Abilities/TRay.asset` (lorc/radar-sweep.svg) comes from `MesonVisionPrefabSetup`
- `Assets/Scripts/SS3D/Systems/Health/EvaGearAbilities.cs`: the living's switches as sources; recipe `Systems/Entities/Editor/EvaGearAbilitiesPrefabSetup.cs` (Human Run All aggregators) creates `Internals`, `Magboots` and `SuitHelmet` under `Assets/Content/Systems/Abilities/`
- `Assets/Scripts/SS3D/Systems/Entities/Editor/GhostJumpPrefabSetup.cs`: tier-B recipe on the Human Run All aggregators; creates `Assets/Content/Systems/Abilities/GhostJump.asset` (lorc/teleport.svg) and puts `GhostJumpAbility` on Ghost.prefab
- `ghostjump [target]` (`GhostJumpCommand`) shares `GhostJumpRules` (refusal, landing) and still jumps to the station spawn with no target

## Extension points

- **A new ability:** an `AbilityDefinition` asset (vector `Icon`, or `Sprite`) plus an `IAbilitySource`, the component itself or an object it holds, that registers with `AbilitySubSystem` while the local player controls it, added to its prefab by a tier-B recipe. Its use goes through its own owner-only ServerRpc, checked on the server. Never a button of its own (owner, 2026-12-07).
- **A new carried item with a switch:** implement `ICarriedAbilityProvider` on the item (`AbilityDefinition`, `IsAbilityOn`, `OffersAbilityIn`, `ServerToggleAbility`); `CarriedAbilities` picks it up with no change. Keep the state on the item (a SyncVar), so a handover keeps it.
- **A new gear switch** on `EvaGearController`: a definition on `EvaGearAbilities`, its recipe line and one `Switch` there. Another item's switch implements `IAbilitySwitch`, so the bar draws it green while on.

## Pitfalls

- **Every client observes every `Human`,** so roster data must go by TargetRpc to the asking ghost only, never a SyncVar or ObserversRpc: a living client must never learn who is an antagonist ([observer.md](../../design/observer.md) §1).
- **`EntitySubSystem` is over the class-size cap,** so the corpse list is read from `SceneRegistry<CorpseOwner>`, not a new accessor on the partial.
- **A remote ghost's jump holds** (plan risk 1 did not happen): `ServerTeleport` moves the server copy and sends the owner a TargetRpc; `mppm:ghost-jump` checks both for 2 s. A 1 m jump cost a 27.7 ms worst frame on the MPPM clone (2026-12-07).
- **The offline preview body must lose a new source too.** A component on `Human.prefab` that `[RequireComponent]`s a `NetworkBehaviour` blocks `OfflineHumanoid.StripNetworking` from removing it, and the lobby preview then threw every frame (`EvaGearAbilities`, 2026-12-16). List it there before the `NetworkBehaviour`s; `OfflineHumanoidTests` goes red otherwise.
- **`ICarriedAbilityProvider` lives in `Systems/Inventory`, `CarriedAbilities` in `Systems/Health`:** Inventory → Abilities and Health → Inventory/Abilities are one-way; putting either in `Systems/Abilities` would make Abilities use Inventory, and `SystemsFolderCycleTests` would go red.
- **A picker row drew as a white block:** rounded corners plus `overflow: hidden` on a UI Toolkit element (MainHud.uss has the same note). Hit 2026-12-07 (`scenarios:GhostJump` screenshot).
- **`mppm:ghost-jump` fails on a pre-existing death bug:** killing a remote client makes it log two `MissingReferenceException`s from FishNet's reconcile on the `HumanoidLivingController` that `Human.RpcDestroyComponents` destroyed. Not caused by the jump; no other MPPM scenario kills a remote client. Filed as RE-SS3D/SS3D#1669. Its own checks (`GhostJumpHeld`, `ServerSawGhostHold`, `NoRosterOnLivingClient`) pass.

## Tests

- PlayMode `MesonScenarios` (`scenarios:Meson`): a pocketed T-ray scanner's slot switches it through the server and leaves once it is bagged; use in hand switches it too. EditMode: `MesonVisionTests` (where a T-ray scanner offers its switch, that it starts off), `GhostJumpRulesTests`, `GhostJumpRequestLimitTests` (the jump's `RequestLimiter` budget), `AbilitySlotModelTests`, `AbilityBarViewTests` (a switch's on, locked and name, that a flip keeps the slot, and that names need Shift). The console path: `ConsoleToolScenarios.GhostJump_RefusedAlive_JumpsToStationAndStays`.
- `scenarios:GhostJump` (`GhostJumpScenarios`): the slot, the list with the ghost's corpse, the picker and its search, a jump that lands and holds, a despawned target refused, the bar hidden under the Escape menu, an observer alone gets the empty list, Ability 1–9 off under TextEntry, MapEditor and Menu. Saves `artifacts/ui/ghost-jump-{bar,picker,line}.png` outside batchmode.
- `mppm:ghost-jump` (`GhostJumpAutomation`): a remote client dies, asks for the list three times, jumps to the host and holds 2 s on its screen and the server; the living host never gets a list.

## Depends on / Used by

- Depends on: [inputs](inputs.md) (the Abilities map), [entities](entities.md) (ghosts, minds, `EntitySubSystem.SpawnedPlayers`, `IsObserver`), [gamemodes-roles-traits](gamemodes-roles-traits.md) (`RoleSubSystem.TryGetRole`, `IsOperative`), [rounds-lobby](rounds-lobby.md) (`ObserveRules.StationLoaded`, `ServerSettings.RespawnEnabled`).
- Used by: the HUD's ability bar ([ui-shell](ui-shell.md)).

## Related docs

- [main-hud.md](../../design/main-hud.md) §8a, [observer.md](../../design/observer.md) §3
- [ghost-jump-ability-bar plan](../../plans/ghost-jump-ability-bar.plan.md); the UI bible's `#pending/ability-bar` card
