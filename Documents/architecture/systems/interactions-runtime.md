> Code paths: Assets/Scripts/SS3D/Systems/Interactions/
> Entry points: InteractionController, InteractionDiscovery, InteractionDispatch, RadialInteractionSubSystem, ArmedInteractionSubSystem
> Status: shipped
> Verified: 1e18e5ae4 — 2026-12-01

# Interactions (runtime)

## Overview

Client-side interaction routing: discovers available interactions from the current selection and player state, presents the three-tier radial menu, arms targeted interactions, and dispatches `InteractionIdentifier`-based requests to the server. Bridges [selection](selection.md) hover targets with the shared [interactions-framework](interactions-framework.md). Owns Help/Harm intent (`IIntentProvider`). Its owner update forwards arbitrated held-primary state to combat for the flamethrower; UI, Shift, armed mode and Help stop repetition. Harm-primary combat RPCs live on sibling [combat](combat.md) `CombatInteractionNetwork` — the controller only routes Harm primary to that behaviour.

**Intent gate:** unrestricted verbs (Drop, Open, MI, …) are **Help-default** via `InteractionPipeline.MatchesIntent`. Harm is combat-exclusive (`IIntentRestrictedInteraction`); primary never falls through to world verbs when a swing cannot start. Drop hotkey also requires Help.

Radial menu and armed overlay attach into `UiShellSubSystem`'s shared overlay layer (see [ui-shell](ui-shell.md)) instead of owning a private `UIDocument` — `RadialInteractionSubSystem`/`ArmedInteractionSubSystem` no longer require `[RequireComponent(typeof(UIDocument))]`; `RadialInteractionMenuView`'s open/close tween runs through the shared `PanelAnimator`.

### Player flow

1. `SelectionSubSystem` resolves hovered `Selectable`.
2. `InteractionController` builds viable list via `InteractionPipeline` + active hand/tool source.
3. Primary click: **Shift+Click** on another character → `TryRunSearchOnCharacterSelection` (Search petal path). Else throw mode (R) → `CombatInteractionNetwork.TryRunThrowPrimary` takes the click in either intent ([combat](combat.md)). Else **Ctrl+Click** → `TryHandleDragClick` (owner request 2026-12-04; Help and Harm alike, after throw mode and an armed interaction): lets go of the drag this body holds, else runs the viable `Drag` entry under the cursor through the same Discover/RPC path as the petal, else does nothing, so it can't turn into a pickup or an attack ([dragging](dragging.md)); a held Ctrl also stops a held firearm's auto-fire. Else Harm → `CombatInteractionNetwork.TryRunRangedFirePrimary` (held firearm) else `TryRunMeleeSwingPrimary` / then **return** (no Drop/Open fallback); Help → highest-priority unrestricted / Help-tagged interaction.
4. Targeted radial choices arm the cursor via `TryRouteRadialInteraction`; second click resolves the matching `InteractionEntry` by `GetGenericName()` and dispatches RPC.
5. Server re-validates gates (intent, stamina, ownership, permissions) then `InteractionSource.Interact`.
6. Observers run client FX; rejections use `TargetRejectInteraction` to roll back optimistic UI.

### Outline feedback

| Color | Meaning |
|-------|---------|
| Green | Target-bound interaction viable now (in range, intent, gates) |
| Yellow | Target-bound interaction discovered but not currently viable (e.g. out of range) |
| Blue (pending) | Instant interaction awaiting server confirm |
| Hidden | No hover, entity target, no source, or only source-only entries (e.g. Drop while holding) |

While the held item has an `IOutlineSourceExtension` (a construction tool or stack), only its own interactions and `IHeldItemInteraction`s (Add to stack) light green; other target interactions, such as a door's Open, show yellow ([interactions-framework](interactions-framework.md)). Flat meshes (floor tiles, plating: world bounds under 0.12 m tall) get a translucent tint in the outline colour instead of a hull, from the same shader with cull, offset and blend set as material properties.

Entities (`Human`, ghosts) are excluded from hover outlines; medical targeting will use dedicated UI.

Hover outlines ignore source-only discoveries such as `Drop` (see Pitfalls).

The player can turn every outline off (Display tab "Hover hints", or the Toggle Hints key, H by default): `InteractionOutlineView.SetState` reads `HoverHints.Enabled` ([selection](selection.md)) and draws nothing, hover and pending alike.

Discover / `HasPoint` contract: [interactions-framework](interactions-framework.md) Overview + [2026-07_interaction-discover-contract](../../archive/architecture/2026-07_interaction-discover-contract.md).

### Hover cursors

The in-round pointer shows what a click would do to the item under it: an **open hand** when a plain click would pick it up (a viable `PickupInteraction` or `StackPickupInteraction`: in range, free hand, Help intent), a **closed hand** while Ctrl is held and a Ctrl+click would start dragging it (a viable `DragInteraction`, and this body isn't already dragging). Ctrl over anything that can't be dragged shows no hand, because that click does nothing. `HoverHandProbe` asks the pipeline the question the click asks (`InteractionPipeline.HasViableInteraction<T>`), about 10 times a second and only for a hovered `Item` (grab) or `IDragTarget` (drag), cached per selectable, source and Ctrl state. `InteractionController.HoverHand` exposes it (refreshed in `LateUpdate`, cleared while an armed interaction is on); `HoverHandRules.Resolve` is the pure rule and `GameCursorRules.Resolve` turns it into the cursor. The reticle wins: where the zone reticle is drawn over the world (Harm crosshair, Help with a medical item) the pointer is hidden and no hand shows. The pointer also shows a **placing cross** (Kenney's `resize_d_cross_diagonal`, four corner marks) in two cases, `PlaceCursor` on the controller: `Aim` while throw mode (R) is on or the drop key has been held long enough to aim the drop (`Hands.IsAimingDrop`), and `Hover` where a plain click would put the held item down (floor, table). Aim also hides the zone reticle (`MainHudView.ApplyZoneReticle`), so there is one marker, and it shows in Harm too, since throw mode works there; Hover obeys the reticle like the hands do. `HoverPlaceProbe` asks the click's own question: it runs the click's discovery and checks that the entry `DefaultIndex` picks is a `DropInteraction`, so a door's Open or a container's Store shows no cross. Both probes sit behind `HoverCursorTracker` (the controller's `HoverHand` and `PlaceCursor` properties), which also clears them while the pointer is over a panel or an interaction is armed, since a click then never reaches the world.

The hands (open, closed, and the pointing hand of a point's confirmation) and the cross are 32 px PNGs in `Assets/Art/Icons/Cursors/` with the glyph drawn at half size about the centre (owner request 2026-12-05: smaller than the dot-and-crosshair pair; `GLYPH_SCALE` in the bake tool, and the canvas stays 32 px because Unity stretches any other size), baked from the Kenney cursor-pack SVGs by `Tools/bake_game_cursors.py` (UI Toolkit imports an SVG as a vector image, which an OS cursor can't use) and held by `MainHudAssetCatalog` (`CursorHandOpen` / `CursorHandClosed` / `CursorHandPoint` / `CursorPlace`, optional: without them the pointer stays the dot).

**Confirmations** (owner requests: 2026-12-05 for the point, 2026-12-08 for the rest, "quick things but good feeling"): for a moment after the owner does something with the cursor, it shows that action's icon, ahead of the reticle's hiding and the hover hands and behind the throw or aimed-drop cross (`GameCursorRules.Resolve(confirm:)`, `ConfirmMode`). A **grab** (a pickup, a take out of a container, a drag's start) shakes the closed hand and a **let-go** (Ctrl+click releasing a drag) the open hand, for `CursorConfirmRules.ShakeSeconds` (0.3 s: two swings of at most 14°, dying out to upright). A **placing** (a drop, a store, a disposal, a throw's click, an aimed drop's release) closes the cross's corner marks in by up to `PressPixels` (2) whole pixels and back over 0.22 s. A **point** tilts the pointing hand ([inventory](inventory.md) Pointing). A click's kind comes from its verb's generic name (`CursorConfirmRules.ForInteraction`, called in `InteractionController.SendRunInteraction`), so a plain click, a Ctrl+click, a radial petal and an armed pick all confirm as the request is sent, before the server answers; the drag let-go, `CombatInteractionNetwork.TryRunThrowPrimary` and `DropAim`'s aimed release call `InteractionController.ConfirmCursor` themselves. `HoverCursorTracker.ConfirmPose` is the newer of its own last confirmation and the body's point click (`Hands.SecondsSincePointClick`), none over a panel; `MainHudView` passes its tilt and press on only while the resolved cursor is that confirmation's icon. An OS cursor can't be transformed, so `GameCursor` turns (`GameCursorRules.Rotate`, bilinear on premultiplied colour, so the edge keeps its colour) or presses (`CloseIn`, each quarter moved by whole pixels) the 32 px pixels about the hotspot into one reused texture, re-applied per whole degree or pixel.

### Cancellation

- **Cancel Interaction** (`<Keyboard>/backspace`) — `CmdCancelInteraction` for in-progress delayed interactions.
- **Intent toggle** is **F**, not Cancel — see [2026-07_default-input-scheme.md](../../archive/architecture/2026-07_default-input-scheme.md).
- Movement — `DelayedInteraction` auto-cancel via `CharacterMoveCheck` (melee uses entity root).
- Every cancel carries a `DelayedCancelReason` (Moved, KnockedDown, Hurt, MissingMaterials, Manual, Interrupted) to the owning client, shown on the progress ring. `CancelOnDamage` (default true, melee opts out) cancels through `IDamageNotifier`.

### Progress and held poses

`DelayedProgressRingSubSystem` (UI Toolkit, overlay layer) draws one ring per running delayed interaction or construction cell step, anchored to the target, with a cancel reason; it replaced the uGUI `LoadingBar`. While a delayed interaction whose clip is a held loop runs, the server holds it on the body (`SetServerHold`: `InteractionAnimation.Kneel` for floor work, defuse and CPR; `WallWork` for wall construction), see [entities](entities.md).

## Start here

- `Assets/Scripts/SS3D/Systems/Interactions/InteractionController.cs` — router plus server hand-action scheduling (the `.Animation.cs` partial: one pending hand action, effect at the clip's contact frame; tech-debt P4.1 moves it to a `HandActionScheduler`): primary-click policy, radial/armed, intent SyncVar, world/inventory/examine RPCs, delayed tracking; editor-only `RunInteractionForTesting` sends a named verb through `CmdRunInteraction` for scenarios
- `Assets/Scripts/SS3D/Systems/Interactions/InteractionDiscovery.cs` / `InteractionDispatch.cs` — shared discover/resolve helpers (client + server revalidation)
- `Assets/Scripts/SS3D/Systems/Interactions/InteractionOutlineDriver.cs` / `DelayedInteractionTracker.cs` — outline LateUpdate + active delayed refs
- `Assets/Scripts/SS3D/Systems/Interactions/HoverCursorTracker.cs` / `InteractionController.HoverHand.cs` — what the game cursor shows over the world: the tracker owns the two probes and the last confirmation, and the controller exposes `HoverHand`, `PlaceCursor`, `ConfirmPose` and `ConfirmCursor`
- `Assets/Scripts/SS3D/Systems/Interactions/CursorConfirm.cs` — the cursor's confirmations: which click gets which (`CursorConfirmRules.ForInteraction`) and the shake and press over time, pure
- `Assets/Scripts/SS3D/Systems/Interactions/HoverHand.cs` / `HoverHandProbe.cs` — open or closed hand under the pointer: pure rule and the cached 10 Hz probe
- `Assets/Scripts/SS3D/Systems/Interactions/PlaceCursor.cs` / `HoverPlaceProbe.cs` — the placing cross: pure rule, and the 10 Hz probe that checks a click would drop
- `Assets/Scripts/SS3D/Systems/Interactions/DelayedProgressRingSubSystem.cs` — progress ring presenter (`DelayedProgressFeedback.Presenter`)
- `Assets/Scripts/SS3D/Systems/Interactions/IWorldClickHandler.cs` — `InteractionController.WorldClickHandler` gets the primary click and Cancel before target interactions (the [construction](construction.md) hull-hole ghost registers itself)
- `Assets/Scripts/SS3D/Systems/Interactions/InteractionController.Animation.cs` — interaction clips, held loops (`SetServerHold`), `ServerBeginStepAnimation` for construction cell steps, and the replaceable actions that move items about the body (`BeginOwnerReplaceableAction`, `ServerRunReplaceableAction`); helpers `PendingHandAction` (server's one pending action), `OwnerActionGate` (the owner's mirror) and `InteractionFacing` (where the hand goes, turning toward it)
- `Assets/Scripts/SS3D/Systems/Interactions/RadialInteractionSubSystem.cs` — three-tier radial menu subsystem
- `Assets/Scripts/SS3D/Systems/Interactions/UI/RadialInteractionMenuView.cs` — radial menu UI (UI Toolkit)
- `Assets/Scripts/SS3D/Systems/Interactions/UI/RadialInteractionPetal.cs` — dynamic petal elements
- `Assets/Scripts/SS3D/Systems/Interactions/UI/ArmedInteractionOverlayView.cs` — reticle, chip, and target highlight overlay
- `Assets/Scripts/SS3D/Systems/Interactions/ArmedInteractionSubSystem.cs` — armed-mode interaction overlay
- `Assets/Scripts/SS3D/Systems/Interactions/InteractionOutlineView.cs` — hover and pending interaction outlines (exclude from pick via [selection](selection.md) rendering layers; clear on pickup)
- `Assets/Scripts/SS3D/Systems/Interactions/ArmedTargetEvaluation.cs` — armed target filtering
- `Assets/Art/Graphics/InteractionOutline.shader` — inverted-hull outline material for availability feedback; the hull is extruded in clip space by a fixed pixel width (`_OutlineWidth`, 2 px from `InteractionOutlineView`), so the line stays thin at any distance or object scale. On an airlock leaf the shell ends at the doorway like the leaf: `InteractionOutlineView` copies the leaf's doorway box rows into the shell's block ([furniture](furniture.md) `DoorwayClip`)

## Extension points

- New world interactions: implement in domain system via framework contracts; they appear automatically when source/target resolution succeeds.
- Shared discover/resolve logic: extend `InteractionDiscovery` / `InteractionDispatch` — do not grow `InteractionController` for list building or RPC match helpers.
- Radial menu tiers: implement `IInteractionTierProvider` on sources/targets.
- Armed mode: extend `ArmedTargetEvaluation` for new armed interaction categories.
- Character paperdoll open: `SearchInteraction` via `HandSearchExtension` (Discover/`CmdRunInteraction`); Shift+Click is only a shortcut — do not re-add overlay click bypasses.
- UI-started delayed takes (character examine): `InteractionController.RequestTakeFromCharacter` — do not force paperdoll slots through Discover/`CmdRunInteraction`.
- Inventory UI radial and use: `InteractionController.ShowInventoryItemInteractions(item)` (right-press on a HUD well or storage panel slot) and `TryUseHeldItem()` (click on the active hand, and the `E` key) both go through `InteractInHand` → `CmdRunInventoryInteraction` with the selected hand as source. `includeSourceOnly: false` hides the source's own verbs (Drop, Reload) for items that aren't the held one, and for use. One pending radial selection at a time (`SubscribeRadialSelection`).
- A hand action that a later one may cut short (inventory shuffling): `BeginOwnerReplaceableAction` on the owner and `ServerRunReplaceableAction` on the server, which lands the previous one at once with the same checks. World interactions stay one at a time. See [inventory](inventory.md).
- Harm primary combat: `CombatInteractionNetwork` on Human — see [combat](combat.md).
- Grab reach: `PickupInteraction` and `StackPickupInteraction` reach half as far as the hand's other verbs (`PickupInteraction.ReachScale` 0.5 of the 1.5 m horizontal reach; the 2 m vertical reach is unchanged), through `InteractionExtensions.RangeCheck(e, horizontalScale)`. Doors, containers and drag keep the full reach. The server revalidates through the same `CanInteract`, and the hover hand asks it too, so a click, the outline and the hand agree.
- Reach through walls: `InteractionExtensions.RangeCheck` fails when the hand-to-target segment crosses an `IReachBlocker` that isn't the target. `PlacedTileObject` blocks for `Wall` (walls, windows, girders) and `Door` generic types. Make a new solid structure block by giving it one of those types or its own `IReachBlocker`; don't add per-interaction wall raycasts. Wall mounts implement `IReachSurface` through `PlacedTileObject`: their tile is the wall's, so reach is measured to the wall face on the side they face.

## Pitfalls

- **Server refuses what the client offered (henkhooft/SS3D#192):** the server re-runs `CanInteract` against its own, lagging copy of the body with no margin. `CmdRunInteraction` logs a warning `Server refused <name> … : <reason>` (`InteractionPipeline.ExplainNotViable`: `NoSuchInteraction`, `CannotInteract`, `WrongIntent`, `SourceRefused`); for Drop it adds the LOS miss and the server/client eye delta. Read those numbers before tuning a margin (tech-debt P1.9, plan Decision 13). The client's eye in that RPC is for the log only.

- **Armed CPR labels drift at scaled resolutions:** raw mouse pixels are not UI Toolkit units. Armed/radial surfaces fill the overlay layer and convert via `InputInterface.ScreenToPanel` then into surface-local coordinates. Position chips after layout from their measured size, and keep them inside panel bounds. The terminal font lacks em-dash/arrow glyphs; armed captions use an ASCII separator.

- **Hover hints off must not stop `InteractionOutlineDriver` evaluating:** `HoveredHasInteraction` (read by the construction ghost, which hides while the click would go to the target) comes from the same cached outline state. The hint toggle therefore gates only the draw in `InteractionOutlineView.SetState`; skipping `Refresh` would bring the ghost back over a clickable target for players who turned outlines off.

- **Outline MissingReferenceException after destroying a wall/object:** outline MeshRenderers are children of source meshes; destruction can wipe them while `InteractionOutlineView` on the `Selectable` still lives. `SetState` / `SetRenderersEnabled` must prune Unity-null `Renderer` refs — do not assume `_entries` stay valid for the view's lifetime. Do not use `?.` on `InteractionOutlineView` — it ignores Unity fake-null.
- **Player builds silently omit hover outlines:** `InteractionOutlineView` uses `Shader.Find("Custom/InteractionOutline")` with no material/prefab reference. Editor finds it; player strips it (`Custom/InteractionOutline` absent from `SS3D_Data`). Symptom: clicks/MI still work (Selection pick shader is wired on the URP feature), but no green/yellow/blue hull. Keep the shader in **Always Included Shaders** (`GraphicsSettings`); warn if Find returns null.
- **Spawn NRE in `OnAwake` / `SubscribeToInput`:** if `CameraSubSystem.PlayerCamera` is null (hub before Game camera — see [chat-audio-screens](chat-audio-screens.md)), wiring `_controls` after the camera line leaves SubscribeToInput cascading. Resolve inputs first; tolerate a late camera.
- **`ArmedInteractionSubSystem` must not `Get<SelectionSubSystem>` in Awake.** Selection is a sibling on `NetworkSystemsHub`; Awake order can leave it unregistered, and FishNet also briefly enables scene copies before the hub exists. Lazy `TryGet` + null-safe enable/disable.
- **Outline on every hover while holding an item:** `Item` discovers Drop via `InteractionEntry.SourceOnly`. Outline LateUpdate must use `TryEvaluateOutlineInteractability` (no source discovery) or `FilterForOutline` — never treat full Discover as hover-available.
- **Outline LateUpdate GC:** do not call full `Discover`/`FilterAndSort` every frame for hover feedback. That path allocates lists, `targets.ToArray()`, and source-only entries (Drop) that outlines discard. Use `TryEvaluateOutlineInteractability` + reused target buffers; `CollectTargetsInto` must use `GetComponents(List)` (not the array overload); mutate `InteractionEvent.Target` / hit fields instead of `WithTarget`; throttle same-selectable re-eval (~10 Hz). Cache `CreateTargetInteractions` instances on hot targets (e.g. airlocks). Marker: `SS3D.Interactions.Outline`. Hit 2026-07-28 (~784 KB / 507 frames on Metastation).
- **Don't scale a cursor icon to animate it:** the baked glyphs are 1 px lines on a 32 px canvas. A bilinear shrink to 0.7 skipped pixels and broke the cross's corner marks into dots, and a supersampled one kept them whole but greyed them out. The placing press moves each quarter of the icon by whole pixels instead (`GameCursorRules.CloseIn`); a turn stays bilinear, since it doesn't thin the lines. Seen in a contact sheet of the real icons through the rules (a screenshot never shows the OS cursor). Hit 2026-12-08.
- **The hover cursors must not promise what the click refuses, or cost a `Discover` per frame:** `HoverHandProbe` has the outline driver's shape (reused target buffer and `InteractionEvent`, ~10 Hz, a component pre-filter before any discovery) and asks `HasViableInteraction<T>` with the intent, source and range the click uses. A new grab or drag verb that should show a hand goes through that call, not through a second copy of the rules. `HoverPlaceProbe` needs the whole viable list (Drop is source-only, and the click runs whichever entry is first), which allocates: it runs only with an item in hand, in Help, off a panel, at 10 Hz. Keep it that way.
- **Unresolved selection point:** when `TryResolveInteractionPoint` fails, build `InteractionEvent` without a point (`HasPoint = false`) — do not pass `Vector3.zero` into the four-arg ctor.
- **Entity body-part selectables vs NetworkObject root:** Client builds viable lists on the hovered child `Selectable`; `CmdRunInteraction` revalidates on the parent `NetworkObject.gameObject`, so `targetComponentIndex` often mismatches (`SyntheticTargetIndex` -2). Use `InteractionDispatch.TryResolveDispatchedInteraction` (exact id, then generic-name fallback) — do not require limb mesh contact for combat Hits.
- **`F` toggles Help/Harm** via arbitrated `InputSubSystem.ToggleIntent` (was hardcoded `C`, which
  also fired Cancel). Cancel delayed/armed interactions with **Backspace**. Defaults:
  [2026-07_default-input-scheme.md](../../archive/architecture/2026-07_default-input-scheme.md).
- **Armed overlay unstyled, chip stuck to the left edge:** `ArmedInteractionOverlay.prefab` referenced its `.uss` by local file id `…393` while the sheet imports as `…392`, so `_overlayStyleSheet` was null at runtime. Every overlay element fell into flow layout: the chip spanned the screen, clamped to the left margin, and the reticle ring had no border. Throw mode, which shares the sheet, made it visible. The reference is fixed and `ThrowRulesTests.OverlayStyleSheet_ResolvesOnTheArmedInteractionPrefab` guards it. Hit 2026-11-09.
- **Harm must not fall through to world verbs:** `HandleRunPrimary` always returns after the melee attempt in Harm — never resume the Help path when recovery blocks the swing. Unrestricted interactions are Help-default in `MatchesIntent`; Drop hotkey also checks Help.
- **Radial shows icons but petal clicks no-op after first close:** `Disappear` unsubscribes `InteractionSelected`/`CloseRequested` (avoids double-fire during hide). The UiShell-backed menu view is reused, so `ShowInteractionsMenu` must call `BindMenuViewHandlers` every open — otherwise the second hold-RMB session looks fine (icons populate) but petals never route. Not Addressables-related.
- **Hover outline and examine tooltip flicker at some angles:** the outline hull used to draw at `Geometry-1` with `ZWrite On`. The selection pick pass reuses scene depth after opaques, so where the expanded hull poked in front of the object's own surface the object failed its own pick, lost hover, hid the outline and regained hover next frame. `InteractionOutline.shader` now draws at `Geometry+1` with `ZWrite Off`; keep it from writing depth.
- **Reach cast only sees the Default layer:** wall and door solids sit on Default; the Walls layer holds only the vision-obstacle child boxes. The cast stops 5 cm short of each end and runs both ways, so an origin inside a wall still blocks. A blocker that is (or contains) the target never blocks, so walls and airlocks stay interactable from their own side. Many targets, airlocks included, aren't `IGameObjectProvider`s, so resolve a target's transform with `GetTargetTransform`, not `GetGameObject()` alone.
- **Wall mounts sit inside the wall's 1 m solid:** a mount shares its wall's tile and its colliders are centred there, so a picked point is 0.4 m inside the wall. Reach goes through `IReachSurface` to the face in the mount's `dir`, the side `BuildChecker` keeps free of walls. Measure that face from the tile's centre, never from the mount's transform: `WallMountStandoff` stands mounts in on the thinner dual-grid walls (still 1 m solids) and out on panelling. Measured from the transform, every mount on a dual-grid wall was out of reach, silently: its point ended 5.7 cm inside the solid, past the cast's 5 cm margin.
- **Use on a held item turns the body toward its own hand:** hands sit further out than `InteractionFacing.MinFacingDistance`. `BeginOwnerInteraction` skips the turn for a clipless interaction on an item the actor holds (`InteractionFacing.ActsOnHeldItem`).
- **Unsubscribe input without checking `IsOwner`:** when a session ends (leave to main menu), FishNet has already cleared ownership by the time a body's `OnDisable` runs. `InteractionController` and `HumanoidController` used to unsubscribe only `if (IsOwner)`, so the `Controls` actions (which outlive the body in `InputSubSystem`) kept calling the destroyed controllers, and every click after re-hosting logged an NRE (henkhooft/SS3D#215). Their subscribe/unsubscribe are idempotent, so `OnDisabled` unsubscribes unconditionally. A round-end despawn does not show this; only a session stop does. `RespawnScenarios.LeavingToMainMenu_LeavesNoInputCallbacksBehind` checks every action's callbacks for destroyed targets.
- **New interaction icons:** image assets belong under `Assets/Art/Icons/`; consult the [icon index](../../icon-index.md). The legacy interaction icon builder still targets `Assets/Art/Graphics/UI/Interactions/InteractionIcons/` and must be updated before using it for new images.

- **A held pose sticks after the step's item is used up:** a step that spends the last of a stack destroys its interaction source. Through the `IInteractionSource` interface the destroyed item is not C#-null, and its interaction list still holds the reference, so `DelayedInteractionTracker.TryRefreshServerEnded` never saw the end and the kneel stayed on. It now treats a Unity-null source as ended; keep that check if the tracker changes.
- **Flat meshes draw no hull outline:** the hull extrudes along screen-projected normals, and a floor's normals face the camera, so nothing drew. `InteractionOutlineView` gives flat meshes the fill material instead; a new outline mode must handle flat geometry too.
- **UI holding a despawned target:** the radial menu and examine overlay outlive their target, and through an interface a destroyed object isn't C#-null: `Component.gameObject` throws, and an `Actor` hands back its cached, destroyed GameObject. Code that keeps an event or target across frames (the radial menu, the armed overlay's label, the examine overlay) reads it with `GetGameObject()` / `GetGameObjectOrNull()` (`GameObjectProviderExtensions`), not `provider.GameObject`; new code should do the same. Older casts remain in server-side `CanInteract` / `Start`, which only see a live event. The radial menu closes once `RadialInteractionSubSystem.CanRunSelection` turns false. Hit by four players 2026-12-06; `DestroyedInteractionTargetTests` covers the lookups.

## Tests

- `Testing/ui/validate.sh --steps compile,interaction-overlay` checks radial/armed CPR overlay geometry at 1.5 and 0.75 panel scales and near screen edges, with screenshots.
- EditMode: `InteractionPipelineTests` (including `HasViableInteraction_*`), `InteractionDispatchTests`, `HoverHandRulesTests`, `PlaceCursorRulesTests`, `CursorConfirmRulesTests`, `GameCursorRulesTests`. Nothing exercises the probes against a real scene, and a screenshot doesn't include the OS cursor, so check by hovering an item (open hand), holding Ctrl over a draggable (closed hand), and, with an item in hand, hovering the floor and a table, holding Q, and pressing R (cross); then the confirmations: pick an item up (closed hand shakes), Ctrl+click a drag off (open hand shakes), and put an item down, throw it and release an aimed drop (cross presses in).
- PlayMode scenarios (`Assets/Scripts/Tests/PlayMode/Scenarios/`): `MedicalScenarios` (Bandage) and `AccessScenarios` (door) dispatch real verbs through `RunInteractionForTesting`, so the server revalidates range, intent and gates; run with `--steps scenarios:<category>`.

## Depends on / Used by

- **Depends on:** [interactions-framework](interactions-framework.md), [selection](selection.md), [player-control](player-control.md), [inputs](inputs.md)
- **Used by:** Nearly all player-facing gameplay actions; [combat](combat.md) Harm swing / intent

## Related docs

- Effort: [2026-07_interaction-controller-decomposition](../../archive/architecture/2026-07_interaction-controller-decomposition.md) — shipped (TECH_DEBT 1.9 interactions)
- Effort: [2026-07_interaction-discover-contract](../../archive/architecture/2026-07_interaction-discover-contract.md)
- Effort: [2026-07_interaction-system-hardening](../../archive/architecture/2026-07_interaction-system-hardening.md)
- Defaults: [2026-07_default-input-scheme.md](../../archive/architecture/2026-07_default-input-scheme.md)
- Plan: [radial_menu_implementation_5a83bdf9.plan.md](../../plans/radial_menu_implementation_5a83bdf9.plan.md)
- Plan: [interaction_system_improvements_9e14ae22.plan.md](../../archive/plans/interaction_system_improvements_9e14ae22.plan.md)
- Design (read-only): [Documents/design/main-hud.md](../../design/main-hud.md)
