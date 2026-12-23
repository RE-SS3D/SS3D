> Implements: Documents/design/admin-tools.md §1 (every action logged), §2 (Administrator gate), §4 (omniscient examine), §5 (world intervention, the inspector)
> Touches systems: ingame-console, permissions, inputs, selection, interactions-runtime, ui-shell, machine-interface, health, inventory, roles, furniture, tile, area, atmospherics, electricity, networking
> Status: in-progress

**Progress:** Drawn and reviewed in the UI bible (`#gameplay/inspect`, 2026-12-11). Phases 1–6 and the bible pass are built, landed as three PRs: the server core (Phase 1, RE-SS3D/SS3D#1768), the client panel (Phase 2 and every row type's drawing, RE-SS3D/SS3D#1776), and the screens (Phases 3–6: Character, Container, Tile, Door). Left open: Freeze and Revive (Phase 3, their own steps) and the items under Later. Map [admin-inspector](systems/admin-inspector.md). Phase order and the three decisions below are the owner's (2026-12-11).

# Admin inspector (Dec 2026)

An Administrator holds **Ctrl+Shift and clicks** anything in the world: a character, an item, a container, a door, a floor tile. One panel opens beside the mouse to see and change that thing's state. **Overview** has controls made for that kind of thing, **All fields** lists every field of every component, and **Log** lists what admins did to it, with undo. It is /tg/station's View Variables and player panel in one surface, in the machine menus' look. The look is the UI bible's `inspect` card (`Documents/plans/assets/ui-bible/`, `#gameplay/inspect`, `#pending/inspect`); this effort is how it is built.

## Starting state (2026-12-11, `98d9681d8`)

- **Authority.** `PermissionSubSystem.IsAtLeast(ckey, ServerRoleTypes.Administrator)` with `PlayerSubSystem.GetCkey(conn)`. A non-owner `ServerRpc` needs `[AuthorityCheck(AuthorityKind.Admin)]` (analyzer SS3D0002, `ServerRpcAuthorityAuditTests`). Precedents: `ItemSubSystem.cs:58`, `RoundAdminActions.cs:67`.
- **Admin actions today** are console commands (`IngameConsoleSystem/Commands/`: Heal, Kill, Hurt, Blood, Gib, Explode, Defib, Spawn, Door, Atmos, Access…). `CommandsController.LogAdminAction` writes one Serilog line per Administrator command. There is no browsable admin log and no undo anywhere. `EntityDebugMenu` (hold middle mouse, dev builds) is the only point-and-act tool.
- **No field registry.** About 189 `SyncVar<T>` fields, each with a hand-wired `OnChange`; nothing reflects over them. `RuntimeInspector` (third-party, client-local) is dormant.
- **Picking** is the GPU pick pass: `SelectionSubSystem.TryGetCurrentSelectable` returns the topmost `Selectable` only, and is cleared while the pointer is over UI. `SelectionTargetUtility.TryRaycastSelectable` turns it into a world point. Nothing lists everything under the cursor; the pile picker exists only in the bible.
- **Highlight:** `InteractionOutlineView.SetState(OutlineState…)`, driven every frame from hover by `InteractionOutlineDriver`.
- **Keys:** Ctrl+click drags (`DragClickInput`), Shift+click searches (`SearchClickInput`), Alt+click is free (its Disarm placeholder went when the shove took F, 2026-12-12). Both are read in `InteractionController` (lines ~171, ~305). F1, F5, F7, F8 (bug report), F12 are taken; the inputs map rules out per-tool debug keys.
- **UI hosting:** `UiShellSubSystem` layers; a self-bootstrapping host `SubSystem` plus a per-surface catalog (`AbilityBarUiSubSystem`, `AbilityBarAssetPaths`, `AbilityBarAssetCatalog`, its Editor builder and one line in `UiCatalogRebuildAll`). Machine controls in `UI/MachineInterface/Components/` (`PanelSection`, `ToggleSwitch`, `SteelButton`, `StatusBadge`, `NumericStepper`, `MachineWindow`); `UiSelect` for dropdowns; no shared segmented control or search field. `CharacterExamineWindowView.PositionNearCursor` places a window by the mouse. `PanelDragManipulator` lives in the map editor assembly.
- **Network host:** networked subsystems sit on the `NetworkSystemsHub` prefab, appended by a tier-B recipe (`FloorLiquidHubRecipe` is the model). Request/reply to one client is hand-written per feature (`GhostJumpAbility`: owner `ServerRpc`, rules with a refusal, `TargetRpc` result, a 4/s rate limit).
- **Domain APIs** (what each kind needs, and what is missing) are listed per phase below.

## Decisions

1. **Ctrl+Shift+click opens it** (owner, 2026-12-11). No F-key: F8 is the bug report, and the inputs map forbids per-tool keys. Ctrl+Shift is the one free modifier pair. `InspectClickInput.IsChordHeld()` (in `Systems/Inputs`, so `Interactions` can read it without a folder cycle) is checked first in `InteractionController`: with both held, drag and search stand down. For anyone below Administrator the chord does nothing special, and the click falls through as it does today. A fixed keybind row reads "Inspect (admin): Hold Ctrl+Shift + click".
2. **All fields shows everything and edits only marked fields** (owner, 2026-12-11). The server reflects over every `NetworkBehaviour` on the target and its children: each `SyncVar<T>` (marked synced), each `SyncList` (its count, plus items), and each `[SerializeField]` primitive, enum or string (marked server-only). All are read-only unless the field carries `[AdminEditable(nameof(Setter), Min, Max)]` (new, in `SS3D.Attributes`). The setter is a server method that runs the real logic, so an edit can't leave a door open with its panels shut. Edits are clamped to bounds, a clamped subset of /tg/'s View Variables (which edits anything freely): airlock auto-close 0.5–60 s, power draw 0–1,000 kW, an item's stack 1 to its max ([admin-tools.md](../design/admin-tools.md) §5). Reflection is cached per type. A component lists at most 60 rows and a target 400, with a "more" line.
3. **Overview is described by the server and drawn by one generic client renderer.** Each kind has a server-side `IInspectorKind` (`Matches(target)`, `Build(target, InspectBuilder)`), found by type: no list of kinds is edited to add one (TECH_DEBT §1.33). The builder emits sections of typed rows: toggle, choice, number, text, pick-from-list, link (another thing), meter, action button (with `Danger`), item cells, layer list, search-to-add. Every editable row carries a stable string key (`door.bolted`) and its server setter. The client never knows what a door is, so adding a kind is server-only work. Rejected: per-kind client views (each kind would be two PRs and two places to drift).
4. **Kinds are picked in order:** Character, then Container, then Door, then Tile, then Item, then Generic, by each kind's `Order` (`InspectorKinds.All` sorts the kinds it discovers by type). The last two always match. Generic shows name, prefab, position and parent, plus Jump to and Delete. The **Here** row is built on the client: the topmost `Selectable`, then further `Selectable`s on the same camera ray (`Physics.RaycastAll`, at most 4, de-duplicated by root `NetworkObject`), what holds or contains it, and last the tile under the hit point (`ITileQueryService.WorldToTile`). A chip sends a new open request.
5. **Targets on the wire are `InspectTarget { Kind (Object|Tile), int ObjectId, TileCoord }`.** The server resolves `ObjectId` through `ServerManager.Objects.Spawned` and climbs nested body parts to their root, as `CmdRunInteraction` does. A tile coord is bounds-checked against the map (TECH_DEBT §1.19).
6. **One session per admin, live while open.** `AdminInspectorSubSystem : NetworkSubSystem` on the hub keeps `{conn → target, tab, signature}`. A 4 Hz server tick rebuilds the open tab's payload and sends it only when its hash changes (`TargetSnapshot`). Only the open tab is built: Fields can be large. The session ends on close, disconnect, losing the admin role, or the target despawning (`TargetClosed(Gone)`, "X is no longer there"). Rejected: hooking every SyncVar's `OnChange` (there is no registry, and a missed hook goes stale silently).
7. **Edits name a row key, not an index.** `CmdEdit(string key ≤64, InspectValue)`: the server rebuilds the kind's edit table, finds the key, clamps the value to the row's bounds, reads the old value, applies, logs and pushes a fresh snapshot. Actions (`character.gib`) use the same path with no value. Every inspector `ServerRpc` is `RequireOwnership=false` with `[AuthorityCheck(AuthorityKind.Admin)]`, re-checks the role, and shares one limiter (10 a second per connection: a `SS3D.Core.RequestLimiter`, the one the ghost jump uses at 4 a second). The role is checked before the limiter, so a non-admin never spends budget; `CmdClose` only frees the caller's own session and isn't limited. Asking twice for Gib, Explode and Delete is a client courtesy only.
8. **One admin log, with undo.** `AdminActionLog` (server, round-scoped, new in `Systems/Admin/`) takes `{time, admin ckey, target ref and name, key, label, old text, new text, undo}`. It also writes the existing Serilog `AdminAction` line, which moves here from `CommandsController.LogAdminAction` so console commands and the inspector share one log. Undo puts the old value back through the same setter and logs itself as a new line. Spawn, delete, gib and explode can't be undone. The Log tab shows the target's lines; the admin panel's round log (admin-tools §6–§7) reads the same store later. Persisting it across rounds is not in this effort.
9. **The outline** is a new `OutlineState.Inspected` that `InteractionOutlineDriver` leaves alone while an inspector override is held, so hover can't repaint it. A tile gets a flat quad outline at its cell.
10. **Character edits change the character, not its paperwork**, as /tg/'s View Variables does: a new name changes `Mind.CharacterName`; the ID card and crew record keep theirs and are inspected and edited on their own. Health's **State** offers Alive (revive and heal what killed them) and Dead (kill). Critical shows but can't be picked: it follows from damage.
11. **Where code lives.** Server: `Systems/Admin/Inspector/` (session, kinds, fields, log) depends on the domains, never the other way round. New domain setters (revive, set job, bolts…) live in their own domain. The attribute is in `SS3D.Attributes`. Client: a new `UI/AdminInspector/` with its own asmdef referencing `SS3D.UI.Shell` and `SS3D.UI.MachineInterface`. `PanelDragManipulator` moves to `SS3D.UI.Shell` first (TECH_DEBT's widget consolidation note).

## Phases

Each phase is one PR off `develop`, run through `update-system-docs` before merge. Phases 1–2 build the inspector for every object (Generic and Item kinds, All fields, Log); 3–6 add the owner's kinds in the owner's order.

### Phase 1 — Server core

- [x] `AdminInspectorSubSystem` on the hub via a tier-B recipe (`AdminInspectorHubRecipe`, after `FloorLiquidHubRecipe`, on the bootstrap Run All aggregator). **Protocol-Bump: yes.**
- [x] RPCs: `CmdOpen(InspectTarget)`, `CmdSetTab(byte)`, `CmdEdit(key, InspectValue)`, `CmdUndo(int entryId)`, `CmdClose()`; replies `TargetSnapshot`, `TargetRefused(reason)`, `TargetClosed(reason)`. Authority, re-check, limiter and bounds as Decision 7.
- [x] `InspectSnapshot` DTOs (header, sections, rows, fields, log), FishNet-serializable structs. `InspectBuilder` and `IInspectorKind`. Generic and Item kinds; Item has Duplicate (spawn the same item id beside it) and Delete (`Item.Delete()`).
- [x] Field reflection (Decision 2), the `[AdminEditable]` attribute and its setter binding, with first users `AirLockOpener._autoCloseDelay` and `BasicPowerConsumer._powerConsumption` (setter `SetPowerNeeded`).
- [x] `AdminActionLog` with undo. Console commands log through it.
- [x] A console command `inspect <target>` that prints the snapshot as text (a test seam, and useful headless).

Built differently from the list above (2026-12-11):

- There is no bootstrap Run All aggregator; `AdminInspectorHubRecipe` stands alone like `FloorLiquidHubRecipe` and was run once in batch mode. The type is in `HubComponentTypes`.
- Tile targets didn't resolve in this phase: the Tile kind brought them in Phase 5, with the bounds check of Decision 5.
- Generic's **Jump to** ships here, through the ghost's existing teleport: `HumanoidGhostController.ServerTeleport`, landing per `GhostJumpRules.Landing`. It is disabled outside a ghost. It sits in `GenericInspectorKind.ObjectSection`, so every kind gets it, and `InspectSubject` carries the admin's connection for it.
- Generic's **Delete** goes through the owner of the despawn: a tile object comes off the tile map (`IConstructionService.TryClearTile`; the cell frees, atmos and the neighbours hear, and its contents and mounts go with it; refused when the map can't clear it), anything else loses its contents (`ItemLifecycle.ServerDeleteContents`) before `ServerManager.Despawn`. It is disabled for anything holding a subsystem (the hub). PlayMode `AdminInspectorDeleteScenarios` deletes the test room's dividing wall and checks the cell is free and passes air.
- **Kinds are found by type**, not listed: `InspectorKinds.All` scans the `SS3D.Systems` assembly for public, non-abstract `IInspectorKind`s with a parameterless constructor, sorted by `Order`, then type name. A new kind is a new file (TECH_DEBT §1.33).
- **One shared `RequestLimiter`** (`SS3D.Core`) replaces the per-feature limiters: the inspector's 10 a second and the ghost jump's 4. `AdminInspectorSubSystem.Admit` is the static gate (role, then budget), tested in EditMode.
- The logic is split from the network: `InspectorEngine` builds snapshots and applies edits and undos; the subsystem only admits, limits and sends. EditMode tests drive the engine.
- Undo is a stack per row: once the newest change to a row is undone, the one before it can be. The log is shared, so any admin can undo another admin's change.
- An int `[AdminEditable]` field is clamped to ±2,000,000,000 as well, so the default float bounds can't wrap it.
- `AirLockOpener` sits at the 900-line class-size cap, so its setter came in line-neutral.
- Still open from this phase: the snapshot payload measurement (Risks) and the Windows build, both with Phase 2's first PlayMode round.

### Phase 2 — Client panel

- [x] `InspectClickInput` and the `InteractionController` stand-down; the fixed keybind row.
- [x] Here-stack builder (Decision 4); `OutlineState.Inspected`. The tile quad moved to Phase 5.
- [x] `AdminInspectorUiSubSystem` (self-bootstrapping host on `UiLayer.Hud`), `AdminInspectorAssetPaths` / `AssetCatalog` / builder plus the `UiCatalogRebuildAll` line; `AdminInspector.uss` on `ui-tokens.uss`, ported from the bible's `new.css` inspector block.
- [x] `AdminInspectorView`: header, Here chips, tabs, scroll body (viewport `overflow: hidden`, rows `flex-shrink: 0`), footer. One renderer per row type, from the machine controls plus small new parts (segmented choice, compact switch, link chip, search with results). Opens by the mouse (`PositionNearCursor`), drags by its header, stays on screen. Rebuilds a section only when its signature changes.
- [ ] (Moved to Phase 4, its first user.) Search sources are local assets: items from the Items `AssetDatabase`, tiles from `MapEditorCatalogSo`. Only the chosen id goes to the server, which re-validates it.
- [x] Escape closes it (field focus first, then panel; `SuppressAction(ToggleMenu)` while open). `InputTextEntryScope` on the search and number fields. Links open the other thing in the same panel, with a back arrow (a client-side history stack).

Built differently from the list above (2026-12-11):

- **No guard in `InteractionController`**, which is over the 900-line cap. While the chord is armed and held, the host suppresses the `<Mouse>/leftButton` binding (as the radial menu does) and `DragClickInput`/`SearchClickInput.IsModifierHeld` read false, so no interaction runs and drag and search stand down. The host reads the click itself.
- **No tile quad and no tile chip** yet: tile targets resolve with the Tile kind (Phase 5), so both come with it.
- **Search is not built.** No row type uses it until Container's Add item (Phase 4), so the search field and its item and tile sources come with their first user.
- **The panel's parts are its own**, styled from the bible's compact parts (switch, segmented choice, value field, link chip), not the machine controls: the bible draws compact versions, and the machine controls bring the diegetic tokens. Long choices use the shell's `UiSelect`.
- **The header drag is the panel's own** (left/top, kept on screen), not `PanelDragManipulator`, which moves by translate and has no reset for reopening at the mouse. The map editor and the SMES terminal share that one, in `SS3D.UI.Shell`.
- **Row undo.** A row carries `UndoId`, the log line its arrow reverses, so Overview and All fields can undo without the Log tab (a field on `InspectRow`; Protocol-Bump).
- **Jump to** came in Phase 1 (server side); this phase draws it in the footer.
- **A gone target keeps the panel open** on "X is no longer there", with back and close, instead of closing it.
- **All fields has a filter** over field names and folds per component (the bible's filter row).
- Payload measured: a body's All fields snapshot is 12.4 KB (48 components, 201 of 1024 fields), under the 16 KB limit (PlayMode `AdminInspectorScenarios`).
- Still open: the `mppm:admin-inspector` scenario, the visual check against the bible card (both need the Editor open), and the Windows build.

### Phase 3 — Character

What exists: `HumanHealthController` (`ApplyDamage` brute and burn by zone, `ApplyTreatment`, `RestoreSystemicPools`, `RestoreOrgans`, `SetBloodVolumeRatio`, `ForceBrainDeath`, `Snapshot`), `HumanGibbing.TryServerGib`, the explode path in `ExplodeCommand`, `Mind.CharacterName`, `MindSubSystem.SwapMinds`, `HumanInventory.TryGetTypeContainer`, `ItemSubSystem.SpawnItemInContainer`, `RoleSubSystem.LoadoutEquipmentOf(job)`, `Ragdoll.ServerKnockdown`.

- [x] New domain calls, each in its domain: `HumanHealthController.SetPool(SystemicPool, value)` (replaces `SetBloodVolumeRatio`; `HealthSimulation.WithPool`); `HealthAdmin` (Heal all, brute and burn totals); `RoleSubSystem.ServerReassignJob(entity, job)` and `ServerDressAs(entity, job)`; per-body godmode (`EntityInvincibility.SetServerBody`); the explode path as `StructuralDamage/BodyExplosion`. Bring here uses `BodyMover.ServerTeleport`.
- [x] Character kind (`CharacterInspectorKind`, Order 100): Identity (name, job, player), Health (state, brute, burn, toxin, oxygen debt, blood; Heal all, Gib, Explode), Control (godmode, take control, bring here), Outfit (every slot with a link to its item, Dress as a job, Strip).
- [x] Brute and burn show totals. Lowering one heals every zone by the same share (`ApplyTreatment`); raising it is a chest hit (`ApplyDamage`), so worn armor takes its share.
- [ ] Freeze (no moving, no actions, survives a knockdown): a new body state through the body timeline, its own step after this phase (owner's decision, 2026-12-11).
- [ ] Revive a dead body: death disposes the body's hands, inventory and movement on every machine and moves the player to a ghost, so it needs death reworked first. Its own effort (owner's decision, 2026-12-11).
- [x] The slot search (replace one slot's item): built in Phase 4 as Put on.
- [x] **Version-Bump: minor** (the first complete kind), in the Phase 3 commit.

Built differently from the list above (2026-12-11):

- **State is Alive or Dead, and only kills.** A body that isn't dead shows a two-way choice; Dead calls `ForceBrainDeath` and can't be undone from the panel. Critical, cardiac arrest and Downed show in the header status; Heal all brings any of them back. A dead body's health rows only read.
- **No `ServerRevive`, no strip-all in `RoleSubSystem`.** Heal all is `HealthAdmin.ServerHealAll` (what the `heal` command does), and Strip is the kind's own loop over the inventory's containers.
- **Toxin and oxygen are one setter.** `HumanHealthController` is over the class-size cap, so `SetBloodVolumeRatio` became `SetPool(pool, value)` at the same size; `HealthSimulation.WithPool` keeps each pool in range. The panel shows pools as percents (toxin and oxygen debt up to 200, critical at 75).
- **Godmode makes the health rows read only.** A body under godmode refuses damage and pool changes, so the rows say "Godmode is on" instead of failing. Per-body godmode is server-side only: the owner's own movement still floats in space.
- **The explode path moved to `StructuralDamage/BodyExplosion`.** The console commands depend on `Systems/Admin`, so the inspector can't call `ExplodeCommand` without a folder cycle.
- **Take control** (`MindSubSystem.TryServerTakeControl`) puts the admin in the body; whoever was in it becomes a ghost there, as /tg/ (owner, 2026-12-21; until then the two swapped). **Bring here** puts a standing body on the walkable tile nearest a metre in front of the admin (`StationBoundsRescue.TryFindWalkableDeck`); a body lying down is refused. Both are disabled on the admin's own body.
- **The Outfit tab is a section** of Overview: the tab bar is the same for every kind. Dress as keeps the ID, PDA, pockets and hands, and isn't undoable (the old clothes are deleted). Job changes the role, job counts and crew manifest, not the ID's access.
- **Player is text,** not a link: the admin panel has no per-account page to link to yet.
- Not in this phase: Make antagonist, Send to lobby and Follow, which the bible card draws.

### Phase 4 — Container

What exists: `AttachedContainer` (`Items`, `AddItem`, `RemoveItem`, `Dump`, `Purge`, `CanContainItem`, `Size`), `Locker.ServerSetOpen`, `Locker.IsLocked`, `NetworkedOpenable.SetOpenState`, `SpawnItemInContainer`.

- [x] The search row from Phase 2 (`InspectRowType.Search`, `InspectSearchField`): a field over this client's Items `AssetDatabase` (`InspectItemCatalog`; tiles from `MapEditorCatalogSo` come in Phase 5); only the picked id and a count go to the server, which checks the id against its own database (`InspectItems.Resolve`) and bounds the count.
- [x] Container kind (`ContainerInspectorKind`, Order 200): the lid (open, locked, the access it asks for), contents as cells (`InspectRowType.Cell`: × deletes, a click inspects the item), Add item with a count (up to 20), refused with a reason when it doesn't fit, Tip out, Delete all.
- [x] No weld row until lockers and crates can be welded (the bible draws one).
- [x] **Protocol-Bump: yes** (two row types).

Built differently from the list above (2026-12-12):

- **Lids come in three kinds,** each driven through its own call: `Locker` (`ServerSetOpen`, new `ServerSetLocked`, only when `Lockable`), `SupplyCrate` (`ServerOpen`/`ServerClose`, refused while locked; new `ServerAdminSetLocked`, refused while open) and `NetworkedOpenable` (`SetOpenState`). Locking needs no ID.
- **Access reads only.** `AttachedContainerLock`'s required access and a supply crate's lock access show as text. Editing access comes with the Door kind's per-door setter (Phase 6), which needs the same any/all control.
- **A storage item is a container first.** Container (200) comes before Item (500), so a toolbox or backpack shows its contents and keeps the Item section (`ItemInspectorKind.ItemSection`).
- **Cells show an icon, not the item's render.** The render (`Item.ItemSprite`) is made from a spawned item; the panel has only an id. Cell pictures are left for later.
- **Refusals carry their reason.** A kind throws `InspectRefusedException` and the engine answers the admin with its message ("Backpack doesn't fit in contents", "No item \"x\"") instead of "X failed", and logs no warning. The Character kind's refusals use it too.
- **Put on** (the Character kind's slot search) spawns the item first, since a slot's filter reads the item's traits and they exist only once it is spawned. It goes in the worn slot whose filter takes it, replacing what is there (deleted only once the new one is on), else in an empty hand.
- **Add item spawns a stack as one item** of that count (up to its stack size), and other items one by one, stopping at the first that doesn't fit ("only 3 of 5 fit").

### Phase 5 — Tile

What exists: `TileChunk.GetTileLocations`, `IConstructionService.TryPlaceTile(replaceExisting)` and `TryClearTile`, `AreaSubSystem.TryGetAreaForTile` and `TryPaintArea`, `AtmosSimulation` reads plus `SetTemperature`, `TryAddMolesAtTemperature`, `TryRemoveMoles`, `HoldCell`, `ServerExposeHeat`.

- [x] Tile targets resolve (`TryResolve`; `TileInspectorKind.IsOnMap`: a coordinate within ±100000, on the loaded map, with a chunk covering it); the Here row's tile chip (the tile under the first hit, last in the row) and the tile's outline, both from Phase 2.
- [x] Tile kind (`TileInspectorKind`, Order 400): layers top to bottom as `Layer` rows (swap from the tile catalog, remove); Clear tile; Spawn here. Air (`TileInspectorAir`): pressure (scales the moles), temperature, mix; Normal air, Vacuum, Ignite. Area: pick an area (`TryPaintArea` on one tile).
- [x] Undo for a layer re-places the old tile object (`InspectTiles`, through `TileMap.RecordRemovals`).
- [x] **Protocol-Bump: yes** (the `Layer` row type).

Built differently from the list above (2026-12-12):

- **No refusal while the map editor has the cell open.** The map editor holds no cell: each of its edits is one command applied at once, with its own undo stack. An inspector edit and a map editor edit to the same cell are two changes in turn, and either's undo puts back what it took away where its slot is free.
- **Actions can bring their own undo.** An action returns `InspectDone`: its log words and, optionally, an undo that the log keeps on its line (`AdminActionLog.RecordAction(…, undo)`). Undo runs it without the row, since a removed layer has none; a refused undo stays undoable. Layer swap, remove, Clear tile, Normal air and Vacuum undo this way; pressure, temperature and area are value rows and undo through their setters.
- **One Add row, not a + on each empty layer.** The bible draws an empty Furniture row; with fourteen layers that is fourteen rows. The tile lists what stands on it, then one Add row whose search covers every layer; the pick goes on its own layer, refused when that layer is taken ("swap it").
- **The tile catalog is the tile assets, not the map editor's catalog asset.** `InspectTileCatalog` lists this client's `TileObjectSo`s of the row's layer, named by the palette's words (`MapEditorCatalog.PaletteLabel`). The catalog asset only lives on the map editor's subsystem, and the server checks the name against its own tile assets anyway. Building is checked as the map editor checks it (`TryPreviewTile`), and the refusal says why.
- **A floor or plating stands for its tile.** A click on bare floor hits the floor object; its Here chip is the tile's, so the panel opens on the tile (as the bible's tile scene does). Walls, doors and machines stay objects, with the tile last.
- **The outline is the map editor's selection overlay** (`MapEditorSelectionOverlay`, new style `Inspected`): a red cell with a curtain, drawn over walls.
- **Ignite** heats the cell to 1000 K through `ServerExposeHeat`, so it catches only with oxygen and plasma, and is refused with that reason otherwise.
- Not in this phase: the bible's Lights switch in the Area section.

### Phase 6 — Door

What exists: `AirLockOpener` (`IsOpen`, `ServerDebugHoldOpen`, `ServerCloseFromInteraction`, `IsWelded`, `ServerSetWelded`, `IsBolted`, `IsPowered`), `MachineWiring` (bolts, lamps, `ServerAct`), `AirLockAccessGate.ResolveRequiredAccess`, `AreaSubSystem.TryGetEffectiveApcForDevice`.

- [x] New domain calls: `MachineWiring.ServerSetBolted(bool)` (`WireBoard.SetBolted`: an admin override that ignores wire state and power); emergency access and a per-door required-access setter on `AirLockAccessGate` (`ServerSetEmergencyAccess`, `ServerSetRequiredAccess(mask, needsAll)`, `ServerClearRequiredAccess`); `IdAccessSubSystem.CheckAccess(…, needsAll)`.
- [x] Door kind (`DoorInspectorKind`, Order 300): position, bolted, welded, emergency access, close delay; powered (read-only) with a link to its APC; the wiring's state line and lamps (read-only); access tags (`Tag` rows: × removes, Add access searches the levels) with Needs (any one / all).
- [x] No integrity row until airlocks carry a `BreakableDevice`.
- [x] **Protocol-Bump: yes** (the `Tag` row type).

Built differently from the list above (2026-12-12):

- **An admin's access is the door's own, this round.** The gate keeps it in server fields beside the room's: editing a tag copies what the door asked for and changes the copy, so the door stops following its room until **Use the room's access**. It isn't saved with the map; the map editor's room access stays the way to change it for good. Tag changes, Add access and Use the room's access each undo to the access the door had.
- **Needs any one exists only for an admin's access.** Rooms ask for all of their levels, as before; `CheckAccess` takes `needsAll` (default true), and only a door an admin set to Any one passes it false.
- **Emergency access lets anyone with a body through,** ID or not (/tg/'s emergency access). It lives on the gate, so a door without one has no row.
- **Open holds the door open** (`ServerDebugHoldOpen`, no close timer) until an admin or a hand shuts it. Bolts and welds refuse both positions with their reason, and an unpowered door won't open. The bolts move whatever the wires say; the next pulse of the bolt wire works on what the admin left.
- **Access tags are their own row type** (`Tag`), drawn as the bible's pills, so they wrap in one row. The add is a search row over the 17 access levels by name, below the tags, rather than the bible's + pill.
- **Lamps are text rows** ("Lit", "Lit, amber", "Dark"), with the wiring's state line above them, not the bible's Status lights switch: the lamps follow the wires, so an admin changes them through the wires.
- Not in this phase: the bible's Draw row (the door's power draw).

### Bible pass

The owner checked the panel against the bible (2026-12-12): the colours and parts didn't match, and items had no pictures. Every screen was redone to the card:

- [x] `AdminInspector.uss` rewritten from the bible's `n-insp` parts and the machine skin: the 460 px card, Disket labels on Kode values, the segmented white-plate tabs and choices, `panel-section` sections with a rule under the head, `steel-button` buttons with icons (primary white plate, danger red), bars in their tone, pill chips and tags. New tokens: `--ui-section`, `--ui-hud-well-hover`, and the category colours `--ui-cat-power`, `--ui-cat-atmos`, `--ui-cat-medical`, `--ui-cat-trade`.
- [x] The badge and section icons take their category's colour (`insp-cat--<category>`); the status is a tag with an icon.
- [x] Every icon in the bible's set (`gameplay/dress.js`) is mapped: Heroicons, plus game-icons for door, bolt, damage types, crate, hatch, pipe and the rest.
- [x] A footer under the body holds what the bible puts there on every tab: Jump to, Bring here, Duplicate, then Delete pushed right (`InspectSnapshot.Foot`, `InspectBuilder.Foot`).
- [x] Rows carry an icon and a tone (`InspectRow.Icon`, `InspectRow.Tone`; `WithIcon`, `WithBar`, `AsPrimary`): links draw their thing's icon and an arrow, damage rows a bar coloured by how hurt, meters their tone.
- [x] Cells and worn slots draw the item's own picture (`Item.ItemSprite` of the spawned object, `InspectItemPictures`); the box glyph when there is none. The outfit is the bible's slot grid (`Slot` rows), not links.
- [x] Log lines have a time column, an Undo button with its icon and an Undone tag; the search's hits sit in a box with a white Add plate on hover.
- [x] **Protocol-Bump: yes** (`InspectRow.Icon`, `Tone`, the `Primary` flag; `InspectSnapshot.StatusIcon`, `Foot`).

Built differently from the bible:

- **Duplicate is for items only**, and there is no Follow: the footer shows what the kind offers.
- **No rename pencil** beside the name, and Player stays text.
- **Search hits show a glyph, not the item's render:** an unspawned prefab has no picture until one is rendered.

### Later (not this effort)

- Kinds for APCs and other machines (the SMES has one, `SmesInspectorKind`); until then they get Generic plus All fields.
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
- **Teleporting a body.** Settled in Phase 3: `BodyMover.ServerTeleport` writes the server's own step and the owner snaps to it at the next reconcile. A body lying down is refused, since its bones are the owner's.
- **Reflection on IL2CPP.** Reading private generic `SyncVar<T>` fields by reflection must survive stripping. Phase 1 adds a `link.xml` entry if a player build loses them, and the Phase 1 PR runs a Windows build.
- **Class size.** `InteractionController` grows by a guard only. The kinds stay one class each.

## Docs this effort changes

- `Documents/design/admin-tools.md` §5 gets the inspector (this effort's design change).
- New map [admin-inspector](systems/admin-inspector.md) (partial; panel since Phase 2). The INDEX admin-tools row's Architecture cell points here. `inputs.md` gets the chord.
- The bible's `inspect` card and pending card move from "drawn" as phases port them.
