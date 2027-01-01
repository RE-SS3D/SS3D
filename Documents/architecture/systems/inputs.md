> Code paths: Assets/Scripts/SS3D/Systems/Inputs/, Assets/Content/Systems/Input/
> Entry points: InputSubSystem, InputArbiter, InputInterface
> Status: partial
> Verified: d4c5dd89b — 2027-01-01

# Inputs

## Overview

Central input layer wrapping the Unity Input System. Two responsibilities:

1. **Arbitration** — which actions are live at any moment. State is *derived from a set of owned,
   self-releasing requests*, never from a shared counter. Callers push an `InputContext` or a
   suppression and receive an `IInputHandle`; disposing the handle removes exactly that request.
   `InputArbiter` recomputes each action's `enabled` flag from the live request set as the single
   writer, so dead keys, leaked input, and enabled/refcount desync are structurally impossible.
2. **Pointer authority** — `InputInterface.IsPointerOverInterface()` is the one place that answers
   "is the pointer over UI", spanning uGUI (`GraphicRaycaster`) and UI Toolkit (`panel.Pick`).
   It is also true while `InputTextEntryScope` holds a text-capture (compose / focused fields) so
   world clicks and selection clear for the whole typing session, not only when the cursor is over
   the field. Callers include interaction click gates and selection hover clearing (examine/outlines).

**Default key layout** (Space sprint while held, Caps sprint toggle, Shift examine, 2 intent, F shove, Backspace cancel, E = Use only):
[2026-07_default-input-scheme.md](../../archive/architecture/2026-07_default-input-scheme.md). See that doc before adding
bindings. Space-held run (owner, 2026-12-04) is newer than that doc, which lists only the Caps toggle. So is **Ctrl + click** = drag (what is under the cursor, or let go; `DragModifier`, rebindable since 2026-12-23, as Shift's `DetailedExamine` is), and **Alt + click** = open the container under the cursor (`OpenModifier`; owner, 2026-12-25). **2** toggles the intent and **F** shoves what is under the cursor, in Help or Harm (owner, 2026-12-12; `ToggleIntentKey` / `ShoveKey`, code-defined `System` actions; [combat](combat.md)); 2 was Ability 2's, which now has no default key, and the Controls tab's read-only Alt + click "Disarm" row went with it. **Ctrl + Shift + click** inspects, for Administrators only ([admin-inspector](admin-inspector.md)): `InspectClickInput` is armed by the inspector's host, and while it is held the host suppresses `<Mouse>/leftButton` and drag and search stand down; for anyone else the chord does nothing special. Its fixed row reads "Inspect (admin)". **Y**, **U** and **I** are quick equip, belt and backpack (`QuickEquipKey`, `QuickEquipBeltKey`, `QuickEquipBagKey`; [inventory](inventory.md)). **X twice** (Swap Hands) within `DoubleTapDetector.WindowSeconds` (0.3 s; `HumanoidCombatController.HandleSwapHands`; owner request 2026-12-06, on the intent key until 2026-12-12) is "use the other hand too" (`OtherHandRules.Next`): it puts the other hand on a gun held in one (any gun, a pistol included), aims a gun in each hand together (dual wield), or lets go of either ([combat](combat.md)). `HumanoidCombatController` reads Swap Hands, not `Hands`, which only offers `RequestSwapHands`. A first press that such a double could follow is held back for the window (`DoubleTapDetector.Press` answers `Held`, and `HumanoidCombatController.Update` acts on it through `TakeExpired` once the window runs out), so a double tap swaps zero times and a single press with a gun in hand swaps 0.3 s late. The late swap is away from the hand selected at the press: when that has already changed (a click on the other hand's well), it does nothing. With nothing for the other hand to do, X swaps at once, and 2 always toggles the intent at once. Arbitration model: [2026-07_input-arbitration.md](../../archive/architecture/2026-07_input-arbitration.md).

## Start here

- `Assets/Scripts/SS3D/Systems/Inputs/InputSubSystem.cs` — owns `Controls`, builds the context table,
  exposes `PushContext` / `SuppressMap` / `SuppressAction` / `SuppressBinding` and the code-defined
  `UiCancel` / `DetailedExamine` / `ToggleIntent` (2) / `Shove` (F, Gameplay only) / `OpenLocalSpeechCompose` / `ToggleDebugMenu` /
  `OpenBugReport` (F8, rebindable as "Report a Bug"; live in every context but Console, Dialog and TextEntry) /
  `ToggleRoundSummary` (Tab, collapses the round-end summary; Global, Gameplay, TileMenu and MapEditor;
  rebindable as *Round Summary*) /
  `ShowOocChat` (*Show OOC Chat*: held, recalls the OOC column) / `Point` (middle mouse, Gameplay only, rebindable under Interactions; `PointAim` polls its button through `HeldKey` and uses the action only as the context gate, see Pitfalls) /
  `ToggleHoverHints` (*Toggle Hints*: H, owner's request 2026-12-04;
  Gameplay and TileMenu; `PlayerSettingsSubSystem` subscribes and flips `ShowHoverHints`, so the key and the Display tab agree and it is saved) /
  `VoiceType` (*Voice Typing*: V, held; Gameplay only, polled by `VoiceTypingSubSystem`, which suppresses `ToggleRoundSummary` meanwhile because Tab picks the channel) /
  `Run` (Space, held; Gameplay and TileMenu, where Movement is live; `HumanoidController.IsRunning` polls it on the owner's body only, next to the Caps Lock `Movement/Toggle Run` toggle) / `AlternativeSnapLeft` and `AlternativeSnapRight` (1 and 3, Gameplay and TileMenu; `CameraFollow` acts on them only while the Display tab's "Alternative camera controls" is on, [chat-audio-screens](chat-audio-screens.md)) / `Metabolism` (M; Gameplay only, a rebindable Hotkeys row; `InteractionController` opens the menu of the body's own business at the cursor, Pee and Poop, [cleaning](cleaning.md). The asset's debug Swap Minds had M; it is erased at boot) / `Emotes` (Z; Gameplay only, a rebindable Chat row; opens the emote wheel, [chat-audio-screens](chat-audio-screens.md)) / `FallDown` (K; Gameplay only, a rebindable Hotkeys row; `FallDownAction` on the body asks the server, [entities](entities.md); the owner named J, which is Ability 1's) / `PourAmountUp` and `PourAmountDown` (unbound; Gameplay only, rebindable Hotkeys rows; `InteractionController.TryStepHeldAmount` steps the pour amount of the vessel in the selected hand, [substances](substances.md)) actions. *Show OOC Chat* is still an unbound
  row in the Controls tab until the input scheme picks a key ([ooc-column plan](../../archive/plans/ooc-column.plan.md)).
- `InputSubSystem.AbilityActions` — the `Abilities` map's *Ability 1–9* (digits, but J for Ability 1 and none for Abilities 2 and 3: 2 is the intent toggle and 1 and 3 the camera snaps), live in `Gameplay` only; `AbilitySubSystem` uses the slot of the same number ([abilities](abilities.md)).
- `Assets/Content/Systems/Input/Controls.inputactions` — asset bindings (keep in sync with generated
  `Controls.cs` when regenerating).
- `Assets/Scripts/SS3D/Systems/Inputs/HeldKey.cs` — whether an action's bound key is down, read from the device: the examine and drag keys held with a click, and Point. Follows rebinding; false while typing.
- `InputSubSystem.CameraStick` — a gamepad's right stick, left to right, with a deadzone (Gameplay and TileMenu); `CameraFollow` adds it to the rotate keys. The only gamepad binding; on a Steam Deck the rest comes from Steam Input as keys and mouse. Steam's virtual pad reaches a Linux editor as a `Gamepad` (checked 2026-12-23 with an emulated one).
- `Assets/Scripts/SS3D/Systems/Inputs/InputArbiter.cs` — pure resolution engine (unit tested).
- `Assets/Scripts/SS3D/Systems/Inputs/InputContext.cs` — the context enum (value = priority).
- `Assets/Scripts/SS3D/Systems/Inputs/ScreenProjector.cs` — hangs UI on a world point: `EachFrame(owner, place)` after bodies and camera have moved ([SS3D0018](analyzer-gate.md#ss3d0018)).
- `Assets/Scripts/SS3D/Systems/Inputs/InputInterface.cs` — unified pointer query + document registry.
- `Assets/Scripts/SS3D/Systems/Inputs/InputTextEntryScope.cs` — shared focus helper for text fields; holds `TextEntry` by default, or the context passed in (the console field holds `Console`).
- `Assets/Scripts/SS3D/Systems/Inputs/InputSubSystem.Keybinds.cs` — player rebinding ([2026-10_player-settings](../2026-10_player-settings.md) Phase 3): `BuildKeybindRows` (the Controls tab's fixed visible list; every other live binding becomes a hidden read-only row, so it is reserved), `Rebind`, override save/load/reset and `CaptureNextButton`. Pure conflict/swap rules: `KeybindRules.cs` (`KeybindRulesTests`).

## Extension points

- **Need input while some UI/state is active?** Add a value to `InputContext` (higher value = higher
  priority) and a matching `InputContextDefinition` entry in `InputSubSystem.BuildContexts()`. Push it
  from the owner and dispose on teardown.
- **Need to temporarily block a key/map?** Use `SuppressBinding` / `SuppressMap` / `SuppressAction`
  and dispose the handle when done. Prefer disposing in `OnDisabled`/`OnDestroyed` so a missed
  pointer-exit or early disable can never strand the suppression.
- **New runtime UI Toolkit panel that should block world clicks?** Call
  `InputInterface.RegisterDocument` in setup and `UnregisterDocument` in teardown — unless the document is a
  shared one owned by `UiShellSubSystem` ([ui-shell](ui-shell.md)), in which case register (idempotent) but don't
  unregister on your own surface's teardown, since other surfaces sharing that document still need it registered.
- **Need a one-off debug/UI chord without regenerating `Controls.cs`?** Add a code-defined action on
  `InputSubSystem`'s `System` map (see `UiCancel`, `ToggleIntent`, `OpenLocalSpeechCompose`,
  `ToggleDebugMenu`), include it in the contexts that should enable it, and subscribe to `performed`.
  Prefer a console command first for debug; hotkey panels are debt — [TECH_DEBT.md](../TECH_DEBT.md) §1.13.
- **Tab ownership:** `ToggleRoundSummary` owns Tab outside text entry; compose channel cycle owns it
  while drafting (Keyboard poll in `LocalSpeechBubbleController`, under `TextEntry`). Legacy `Other/Fade`
  and `Spawn Cans` Tab bindings, and unused `Other/Attack` + `Show Owner` (F, the shove's key now), are erased at startup.

### Conventions

- Never call `InputAction.Enable/Disable` directly; go through a context or suppression handle.
- A handle must be owned by exactly one object and disposed once; disposing is idempotent and
  order-independent, so out-of-order release across objects is safe.
- Do not bind debug views to gameplay letters (E/C/F/Q/X). Check the default scheme doc first.

## Pitfalls

- **"Is the Escape menu open?" is `IsContextPushed(InputContext.Menu)`**, with `ContextsChanged` to react. Ask whether a context is *pushed*, not whether it is active: a higher context (TextEntry while typing in the menu's chat) would otherwise flip the answer. Main HUD and the storage panel hide on it.
- **Debug tools get no key.** Register with `DebugTools.Get(DebugToolNames.X)` (`Invoked += …`, `IsOn = …` for a toggle) and the F1 debug window lists it (editor/dev builds only). A per-tool key would be reserved away from players and was the reason the old H/P/I/L/M/Y/F2–F6 keys were removed.
- **Key capture must keep its mask until the key is released.** `onAnyButtonPress` runs inside the press's own event; dropping the TextEntry context there re-enables actions in time for that same press to fire them (Escape closed the menu).
- **Rebind conflicts come from the context table.** Two rows conflict when some `InputContextDefinition` enables both (a bit per context in `KeybindRow.ContextMask`). Adding an action to a context therefore changes which keys players may share; Tile Creator conflicts with Movement/Camera (TileMenu runs them together) but not with Hotkeys/Interactions.
- **A new bound action is reserved automatically.** Anything not in `BuildKeybindRows`' visible list but with a binding (console, debug toggles, hacks) blocks players from taking its key. To make it rebindable, add it to the list; to free the key, unbind the action.
- **Key capture uses `InputSystem.onAnyButtonPress` under `InputContext.TextEntry`, not `PerformInteractiveRebinding`.** The latter needs the action disabled, which the arbiter would undo on its next recompute. Accepted: keyboard keys and mouse middle/forward/back; Escape cancels.
- **Bindings built in code have a new id at every launch**, so `LoadBindingOverridesFromJson` restores none of them. `RestoreOverridesByName` matches by action name and handles actions with one binding only: give a rebindable `System` action exactly one (`<Keyboard>/shift` covers both sides).
- **Don't read a modifier from `Keyboard.current`** for a gameplay click; ask `HeldKey` for the action, or rebinding misses it. Still raw: Shift that mirrors an aimed tool or steps a build variant back, and the inspector's Ctrl + Shift.
- **`HeldKey` ignores contexts.** It reads the device, so a masked action's key still reads as down (only typing makes it false). Ask the action's `enabled` too, as `DragClickInput`, `SearchClickInput`, the examine overlay and `PointAim` do. The examine and drag keys are live in MachineUI too, where the world can still be clicked.
- **A new default gives way to a saved key.** `LoadBindingOverrides` unbinds a row still on its default when the player had given that key to another row (`KeybindRules.YieldToRebinds`), so adding a key never puts two jobs on one press.
- **One key per action:** rebinding overrides the action's other plain bindings to empty (`ApplyBindingOverride(i, "")`), e.g. Square Drag loses right Shift.
- **A plain action on the middle button loses its press to the camera drag.** The camera's Mouse Rotation is a modifier composite of `middleButton` + `delta/x`, and `ShortcutKeysConsumeInputs` (on in `InputSystem.inputsettings`) gives the press to the composite once the mouse moves, so a `Button` action on `<Mouse>/middleButton` never fires for a click that drifts. `PointAim` reads the button through `HeldKey`, counts a release within `PointRules.ClickSlopPixels` of travel as a click, and asks the `Point` action only whether Gameplay is live (`enabled`). Don't call `Enable`/`Disable` on it.

- **`EventSystem.IsPointerOverGameObject()` + UI Toolkit:** the UITK `PanelRaycaster` reports the whole
  `UIDocument` as a hit, including `PickingMode.Ignore` layout roots. Fullscreen shells (map editor)
  then look like invisible UI and cancel world placement on mouse-up. `InputInterface` uses
  `panel.Pick` for UITK (honours Ignore) and only `GraphicRaycaster` hits for uGUI — never the
  parameterless `IsPointerOverGameObject()` shortcut.
- **Registered `UIDocument` root steals picks:** the document root defaults to `PickingMode.Position` and
  often fills the screen (Main HUD). Even with content `display:none` / Ignore children, `panel.Pick`
  hits the root. `RegisterDocument` forces the root to `Ignore`; content must opt in with Position.
- **UITK pick Y is top-left, mouse is bottom-left:** before `RuntimePanelUtils.ScreenToPanel` / `panel.Pick`,
  flip with `y = Screen.height - y` (or use `InputInterface.ScreenToPanel`). Skipping the flip maps the
  top of the screen onto bottom chrome (map editor Object Library) — an invisible full-width block in the
  upper half, while the lower UI appears click-through.
- **Every UITK `TextField` needs `InputTextEntryScope`:** `Global` always enables `TileCreator/ToggleMenu`
  (B = map editor) and `Other` (Escape), so an unscoped field types straight into keybinds. Also `Exit` when the
  view rebuilds or hides: a focused field removed from the panel gets no `FocusOut` (lobby shell/creator do both).
- **Escape owners:** `Other/Toggle Menu` = in-round lobby menu (`LobbyUiSubSystem`, `Menu` context);
  `UiCancel` = machine panel; armed interactions poll the key and win (the lobby menu skips while armed);
  the bug report dialog pushes `InputContext.Dialog` (every action off) and polls Escape / Ctrl+Enter itself.
- **Console context follows focus, not opening:** `DevConsoleHost` holds `InputContext.Console` through an `InputTextEntryScope` while anything in the panel has focus, and F12 (`Console/Open`, the map's only action) toggles the panel. A handle tied to opening would leave the console open over a live Gameplay context, or keep gameplay off while the world is clicked (T/B opened chat or the map editor, henkhooft/SS3D#154).
- **Regenerating `Controls.cs`:** re-apply Caps / Backspace (and startup erasures, including the retired F6 debug binding) if the generator
  restores old paths — asset + generated wrapper must match [2026-07_default-input-scheme.md](../../archive/architecture/2026-07_default-input-scheme.md).

## Tests

- EditMode: `Assets/Scripts/Tests/EditMode/InputArbiterTests.cs`, `InputKeyClashTests.cs` (code-bound keys such as 2 and F against the asset's play bindings),
  `Assets/Scripts/Tests/EditMode/InputInterfaceTests.cs`; rebinding conflicts/swaps and restoring saved overrides in `KeybindRulesTests.cs` and named debug registration in `DebugToolsTests.cs`.
- PlayMode: `scenarios:Controls` (`ControlsScenarios`): the right stick turns the camera; rebound Drag and Examine keys work, and survive a save and load.

## Depends on / Used by

- **Used by:** [player-control](player-control.md), [interactions-runtime](interactions-runtime.md),
  [machine-interface](machine-interface.md), [chat-audio-screens](chat-audio-screens.md),
  [tile](tile.md), [examine](examine.md), [ingame-console](ingame-console.md), [inventory](inventory.md),
  [entities](entities.md) (intent toggle), [rounds-lobby](rounds-lobby.md) (Escape menu, `Menu` context;
  round summary Tab), [ui-shell](ui-shell.md) (bug report F8, `Dialog` context), [cleaning](cleaning.md) and [interactions-runtime](interactions-runtime.md) (Metabolism, M)

## Related docs

- [2026-07_default-input-scheme.md](../../archive/architecture/2026-07_default-input-scheme.md)
- [2026-07_input-arbitration.md](../../archive/architecture/2026-07_input-arbitration.md)
- [INDEX.md](../INDEX.md)
