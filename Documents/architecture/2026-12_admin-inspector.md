> Implements: Documents/design/admin-tools.md §1 (every action logged), §2 (Administrator gate), §4 (omniscient examine), §5 (world intervention, the inspector)
> Touches systems: ingame-console, permissions, inputs, selection, interactions-runtime, ui-shell, machine-interface, health, inventory, roles, furniture, tile, area, atmospherics, electricity, networking
> Status: planned

**Progress:** Drawn and reviewed in the UI bible (`#gameplay/inspect`, 2026-12-11). No code yet. Phase order and the three decisions below are the owner's (2026-12-11).

# Admin inspector (Dec 2026)

An Administrator holds **Ctrl+Shift and clicks** anything in the world: a character, an item, a container, a door, a floor tile. One panel opens beside the mouse to see and change that thing's state. **Overview** has controls made for that kind of thing, **All fields** lists every field of every component, and **Log** lists what admins did to it, with undo. It is /tg/station's View Variables and player panel in one surface, in the machine menus' look. The look is the UI bible's `inspect` card (`Documents/plans/assets/ui-bible/`, `#gameplay/inspect`, `#pending/inspect`); this effort is how it is built.

## Starting state (2026-12-11, `98d9681d8`)

- **Authority.** `PermissionSubSystem.IsAtLeast(ckey, ServerRoleTypes.Administrator)` with `PlayerSubSystem.GetCkey(conn)`. A non-owner `ServerRpc` needs `[AuthorityCheck(AuthorityKind.Admin)]` (analyzer SS3D0002, `ServerRpcAuthorityAuditTests`). Precedents: `ItemSubSystem.cs:58`, `RoundAdminActions.cs:67`.
- **Admin actions today** are console commands (`IngameConsoleSystem/Commands/`: Heal, Kill, Hurt, Blood, Gib, Explode, Defib, Spawn, Door, Atmos, Access…). `CommandsController.LogAdminAction` writes one Serilog line per Administrator command. There is no browsable admin log and no undo anywhere. `EntityDebugMenu` (hold middle mouse, dev builds) is the only point-and-act tool.
- **No field registry.** About 189 `SyncVar<T>` fields, each with a hand-wired `OnChange`; nothing reflects over them. `RuntimeInspector` (third-party, client-local) is dormant.
- **Picking** is the GPU pick pass: `SelectionSubSystem.TryGetCurrentSelectable` returns the topmost `Selectable` only, and is cleared while the pointer is over UI. `SelectionTargetUtility.TryRaycastSelectable` turns it into a world point. Nothing lists everything under the cursor; the pile picker exists only in the bible.
- **Highlight:** `InteractionOutlineView.SetState(OutlineState…)`, driven every frame from hover by `InteractionOutlineDriver`.
- **Keys:** Ctrl+click drags (`DragClickInput`), Shift+click searches (`SearchClickInput`), Alt+click is held back for Disarm. Both are read in `InteractionController` (lines ~171, ~305). F1, F5, F7, F8 (bug report), F12 are taken; the inputs map rules out per-tool debug keys.
- **UI hosting:** `UiShellSubSystem` layers; a self-bootstrapping host `SubSystem` plus a per-surface catalog (`AbilityBarUiSubSystem`, `AbilityBarAssetPaths`, `AbilityBarAssetCatalog`, its Editor builder and one line in `UiCatalogRebuildAll`). Machine controls in `UI/MachineInterface/Components/` (`PanelSection`, `ToggleSwitch`, `SteelButton`, `StatusBadge`, `NumericStepper`, `MachineWindow`); `UiSelect` for dropdowns; no shared segmented control or search field. `CharacterExamineWindowView.PositionNearCursor` places a window by the mouse. `PanelDragManipulator` lives in the map editor assembly.
- **Network host:** networked subsystems sit on the `NetworkSystemsHub` prefab, appended by a tier-B recipe (`FloorLiquidHubRecipe` is the model). Request/reply to one client is hand-written per feature (`GhostJumpAbility`: owner `ServerRpc`, rules with a refusal, `TargetRpc` result, `GhostJumpLimiter` 4/s).
- **Domain APIs** (what each kind needs, and what is missing) are listed per phase below.

## Decisions

1. **Ctrl+Shift+click opens it** (owner, 2026-12-11). No F-key: F8 is the bug report, and the inputs map forbids per-tool keys. Ctrl+Shift is the one free modifier pair. `InspectClickInput.IsChordHeld()` (in `Systems/Inputs`, so `Interactions` can read it without a folder cycle) is checked first in `InteractionController`: with both held, drag and search stand down. For anyone below Administrator the chord does nothing special, and the click falls through as it does today. A fixed keybind row reads "Inspect (admin): Hold Ctrl+Shift + click".
2. **All fields shows everything and edits only marked fields** (owner, 2026-12-11). The server reflects over every `NetworkBehaviour` on the target and its children: each `SyncVar<T>` (marked synced), each `SyncList` (its count, plus items), and each `[SerializeField]` primitive, enum or string (marked server-only). All are read-only unless the field carries `[AdminEditable(nameof(Setter), Min, Max)]` (new, in `SS3D.Attributes`). The setter is a server method that runs the real logic, so an edit can't leave a door open with its panels shut. Reflection is cached per type. A component lists at most 60 rows and a target 400, with a "more" line.
3. **Overview is described by the server and drawn by one generic client renderer.** Each kind has a server-side `IInspectorKind` (`Matches(target)`, `Build(target, InspectBuilder)`). The builder emits sections of typed rows: toggle, choice, number, text, pick-from-list, link (another thing), meter, action button (with `Danger`), item cells, layer list, search-to-add. Every editable row carries a stable string key (`door.bolted`) and its server setter. The client never knows what a door is, so adding a kind is server-only work. Rejected: per-kind client views (each kind would be two PRs and two places to drift).
4. **Kinds are picked in order:** Character, then Container, then Door, then Tile, then Item, then Generic. The last two always match. Generic shows name, prefab, position and parent, plus Jump to and Delete. The **Here** row is built on the client: the topmost `Selectable`, then further `Selectable`s on the same camera ray (`Physics.RaycastAll`, at most 4, de-duplicated by root `NetworkObject`), what holds or contains it, and last the tile under the hit point (`ITileQueryService.WorldToTile`). A chip sends a new open request.
5. **Targets on the wire are `InspectTarget { Kind (Object|Tile), int ObjectId, TileCoord }`.** The server resolves `ObjectId` through `ServerManager.Objects.Spawned` and climbs nested body parts to their root, as `CmdRunInteraction` does. A tile coord is bounds-checked against the map (TECH_DEBT §1.19).
6. **One session per admin, live while open.** `AdminInspectorSubSystem : NetworkSubSystem` on the hub keeps `{conn → target, tab, signature}`. A 4 Hz server tick rebuilds the open tab's payload and sends it only when its hash changes (`TargetSnapshot`). Only the open tab is built: Fields can be large. The session ends on close, disconnect, losing the admin role, or the target despawning (`TargetClosed(Gone)`, "X is no longer there"). Rejected: hooking every SyncVar's `OnChange` (there is no registry, and a missed hook goes stale silently).
7. **Edits name a row key, not an index.** `CmdEdit(string key ≤64, InspectValue)`: the server rebuilds the kind's edit table, finds the key, clamps the value to the row's bounds, reads the old value, applies, logs and pushes a fresh snapshot. Actions (`character.gib`) use the same path with no value. Every inspector `ServerRpc` is `RequireOwnership=false` with `[AuthorityCheck(AuthorityKind.Admin)]`, re-checks the role, and shares one limiter (10 a second per connection, `InspectorLimiter` after `GhostJumpLimiter`). Asking twice for Gib, Explode and Delete is a client courtesy only.
8. **One admin log, with undo.** `AdminActionLog` (server, round-scoped, new in `Systems/Admin/`) takes `{time, admin ckey, target ref and name, key, label, old text, new text, undo}`. It also writes the existing Serilog `AdminAction` line, which moves here from `CommandsController.LogAdminAction` so console commands and the inspector share one log. Undo puts the old value back through the same setter and logs itself as a new line. Spawn, delete, gib and explode can't be undone. The Log tab shows the target's lines; the admin panel's round log (admin-tools §6–§7) reads the same store later. Persisting it across rounds is not in this effort.
9. **The outline** is a new `OutlineState.Inspected` that `InteractionOutlineDriver` leaves alone while an inspector override is held, so hover can't repaint it. A tile gets a flat quad outline at its cell.
10. **Character edits change the character, not its paperwork**, as /tg/'s View Variables does: a new name changes `Mind.CharacterName`; the ID card and crew record keep theirs and are inspected and edited on their own. Health's **State** offers Alive (revive and heal what killed them) and Dead (kill). Critical shows but can't be picked: it follows from damage.
11. **Where code lives.** Server: `Systems/Admin/Inspector/` (session, kinds, fields, log) depends on the domains, never the other way round. New domain setters (revive, set job, bolts…) live in their own domain. The attribute is in `SS3D.Attributes`. Client: a new `UI/AdminInspector/` with its own asmdef referencing `SS3D.UI.Shell` and `SS3D.UI.MachineInterface`. `PanelDragManipulator` moves to `SS3D.UI.Shell` first (TECH_DEBT's widget consolidation note).

## Phases

Each phase is one PR off `develop`, run through `update-system-docs` before merge. Phases 1–2 build the inspector for every object (Generic and Item kinds, All fields, Log); 3–6 add the owner's kinds in the owner's order.

### Phase 1 — Server core

- [ ] `AdminInspectorSubSystem` on the hub via a tier-B recipe (`AdminInspectorHubRecipe`, after `FloorLiquidHubRecipe`, on the bootstrap Run All aggregator). **Protocol-Bump: yes.**
- [ ] RPCs: `CmdOpen(InspectTarget)`, `CmdSetTab(byte)`, `CmdEdit(key, InspectValue)`, `CmdUndo(int entryId)`, `CmdClose()`; replies `TargetSnapshot`, `TargetRefused(reason)`, `TargetClosed(reason)`. Authority, re-check, limiter and bounds as Decision 7.
- [ ] `InspectSnapshot` DTOs (header, sections, rows, fields, log), FishNet-serializable structs. `InspectBuilder` and `IInspectorKind`. Generic and Item kinds; Item has Duplicate (spawn the same item id beside it) and Delete (`Item.Delete()`).
- [ ] Field reflection (Decision 2), the `[AdminEditable]` attribute and its setter binding, with first users `AirLockOpener._autoCloseDelay` and `BasicPowerConsumer.PowerNeeded`.
- [ ] `AdminActionLog` with undo. Console commands log through it.
- [ ] A console command `inspect <target>` that prints the snapshot as text (a test seam, and useful headless).

### Phase 2 — Client panel

- [ ] `InspectClickInput` and the `InteractionController` stand-down; the fixed keybind row.
- [ ] Here-stack builder (Decision 4); `OutlineState.Inspected` and the tile quad.
- [ ] `AdminInspectorUiSubSystem` (self-bootstrapping host on `UiLayer.Hud`), `AdminInspectorAssetPaths` / `AssetCatalog` / builder plus the `UiCatalogRebuildAll` line; `AdminInspector.uss` on `ui-tokens.uss`, ported from the bible's `new.css` inspector block.
- [ ] `AdminInspectorView`: header, Here chips, tabs, scroll body (viewport `overflow: hidden`, rows `flex-shrink: 0`), footer. One renderer per row type, from the machine controls plus small new parts (segmented choice, compact switch, link chip, search with results). Opens by the mouse (`PositionNearCursor`), drags by its header, stays on screen. Rebuilds a section only when its signature changes.
- [ ] Search sources are local assets: items from the Items `AssetDatabase`, tiles from `MapEditorCatalogSo`. Only the chosen id goes to the server, which re-validates it.
- [ ] Escape closes it (field focus first, then panel; `SuppressAction(ToggleMenu)` while open). `InputTextEntryScope` on the search and number fields. Links open the other thing in the same panel, with a back arrow (a client-side history stack).

### Phase 3 — Character

What exists: `HumanHealthController` (`ApplyDamage` brute and burn by zone, `ApplyTreatment`, `RestoreSystemicPools`, `RestoreOrgans`, `SetBloodVolumeRatio`, `ForceBrainDeath`, `Snapshot`), `HumanGibbing.TryServerGib`, the explode path in `ExplodeCommand`, `Mind.CharacterName`, `MindSubSystem.SwapMinds`, `HumanInventory.TryGetTypeContainer`, `ItemSubSystem.SpawnItemInContainer`, `RoleSubSystem.LoadoutEquipmentOf(job)`, `Ragdoll.ServerKnockdown`.

- [ ] New domain calls: `HumanHealthController.ServerRevive()` (heal, restart heart and brain); toxin and oxygen setters in `HealthSimulation`; `RoleSubSystem.ServerReassignJob(entity, job)`; `RoleSubSystem.ServerDressAs(entity, job)` and a strip-all; per-entity godmode (today `EntityInvincibility` is per connection); a real freeze (no movement, no actions) that survives knockdown; `AdminTeleport` for a character (bring here, jump to), following how `GhostJumpAbility` moves a body.
- [ ] Character kind: Identity (name, job, player link to the admin panel), Health (state, brute, burn, toxin, oxygen, blood; Heal all, Gib, Explode), Control (freeze, godmode, take control), and the Outfit tab (every `ContainerType` slot with its item, the job outfit, a search to replace a slot). Replacing deletes the old item.
- [ ] Brute and burn show totals. Lowering one heals across zones in proportion (`ApplyTreatment`); raising it adds to the chest (`ApplyDamage`).
- [ ] **Version-Bump: minor** (the first complete kind).

### Phase 4 — Container

What exists: `AttachedContainer` (`Items`, `AddItem`, `RemoveItem`, `Dump`, `Purge`, `CanContainItem`, `Size`), `Locker.ServerSetOpen`, `Locker.IsLocked`, `NetworkedOpenable.SetOpenState`, `SpawnItemInContainer`.

- [ ] Container kind: lid, locked, access tags; contents as cells (× deletes, a click inspects the item); Add item with a count, refused with a reason when it doesn't fit; Tip out; Delete all.
- [ ] No weld row until lockers and crates can be welded (the bible draws one).

### Phase 5 — Tile

What exists: `TileChunk.GetTileLocations`, `IConstructionService.TryPlaceTile(replaceExisting)` and `TryClearTile`, `AreaSubSystem.TryGetAreaForTile` and `TryPaintArea`, `AtmosSimulation` reads plus `SetTemperature`, `TryAddMolesAtTemperature`, `TryRemoveMoles`, `HoldCell`, `ServerExposeHeat`.

- [ ] Tile kind: layers top to bottom (swap from the map editor catalog, remove); Clear tile; Spawn here. Air: pressure (scales the moles), temperature, mix; Normal air, Vacuum, Ignite. Area: pick an area (`TryPaintArea` on one tile).
- [ ] Undo for a layer re-places the old tile object. A tile edit while the map editor has the cell open is refused with a reason.

### Phase 6 — Door

What exists: `AirLockOpener` (`IsOpen`, `ServerDebugHoldOpen`, `ServerCloseFromInteraction`, `IsWelded`, `ServerSetWelded`, `IsBolted`, `IsPowered`), `MachineWiring` (bolts, lamps, `ServerAct`), `AirLockAccessGate.ResolveRequiredAccess`, `AreaSubSystem.TryGetEffectiveApcForDevice`.

- [ ] New domain calls: `MachineWiring.ServerSetBolted(bool)` (an admin override, logged; it ignores wire state), emergency access on the airlock, a per-door required-access setter on `AirLockAccessGate`.
- [ ] Door kind: position, bolted, welded, emergency access, close delay; powered (read-only) with a link to its APC; the wiring lamps (read-only); access tags (needs any / all).
- [ ] No integrity row until airlocks carry a `BreakableDevice`.

### Later (not this effort)

- Kinds for APCs, SMES and other machines; until then they get Generic plus All fields.
- Several panels pinned at once; a world mark on things an admin changed (the bible card's open questions 3 and 4).
- The admin log persisted across rounds and browsed in the admin panel (admin-tools §6–§7).

## Tests

Per the [testing philosophy](2026-11_testing-philosophy.md):

- **EditMode:** field formatting for each value type and the row and component caps; `[AdminEditable]` binding (missing setter, wrong type, bounds clamp); edit-key resolution and stale keys; the log's undo order (undo of an undo, refusing undo of a spawn); the limiter; Here-stack de-duplication; kind matching order; a non-admin connection refused by every RPC.
- **PlayMode:** open, edit and undo on a door and a crate in a hosted round.
- **Remote client** (`--steps mppm:<scenario>`, new scenario `admin-inspector`): a remote admin opens a crate, adds an item and sees the live update; a remote non-admin's forged `CmdEdit` is refused and logged; the target despawning closes the remote panel.
- **Visual** (`--steps visual`) for Phase 2 onwards, compared against the bible card.

## Risks

- **Fields tab size.** A character has many components. The caps and the open-tab-only rule bound it; measure the payload in Phase 1 and lower the caps if a snapshot passes 16 KB.
- **Teleporting a body.** The player's movement may be owner-authoritative, so a server warp can be undone by the owner's next update. Phase 3 checks how `GhostJumpAbility` moves bodies before building `AdminTeleport`.
- **Reflection on IL2CPP.** Reading private generic `SyncVar<T>` fields by reflection must survive stripping. Phase 1 adds a `link.xml` entry if a player build loses them, and the Phase 1 PR runs a Windows build.
- **Class size.** `InteractionController` grows by a guard only. The kinds stay one class each.

## Docs this effort changes

- `Documents/design/admin-tools.md` §5 gets the inspector (this effort's design change).
- New map `systems/admin-inspector.md` (stub at Phase 1). The INDEX admin-tools row's Architecture cell points here. `inputs.md` gets the chord.
- The bible's `inspect` card and pending card move from "drawn" as phases port them.
