> Code paths: Assets/Scripts/SS3D/Systems/Admin/, Assets/Scripts/SS3D/UI/AdminInspector/
> Entry points: AdminInspectorSubSystem, InspectorEngine, AdminActionLog, AdminInspectorUiSubSystem
> Status: partial
> Verified: e1c558906 — 2026-12-11

# Admin inspector

## Overview

An Administrator inspects one thing in the world (a door, a body, a crate, an item) and views and edits its state from one panel ([admin-tools.md](../../design/admin-tools.md) §5). Effort: [2026-12_admin-inspector](../2026-12_admin-inspector.md). Phases 1 to 6 are built: characters, containers, doors, tiles, items and, through the Generic kind, every other spawned object. It is reached by **Ctrl+Shift+click** and by the `inspect` console command.

**Server-described, client-drawn.** The server builds an `InspectSnapshot` for one tab: a header, sections of typed rows (toggle, choice, number, text, link, meter, action, search, cell, layer, tag) and, on the Log tab, the target's admin log lines. The client draws any snapshot with one renderer, so a new kind of thing is server work only. The **Overview** tab comes from the first `IInspectorKind` in `InspectorKinds.All` that matches (Character, Container, Door, Tile, Item, then Generic). The **All fields** tab comes from `InspectorFieldReader`. It reflects over every component on the target and its children and lists each `SyncVar<T>` (marked synced), each synced collection's count, and each public or `[SerializeField]` field of a simple type (marked server-only). A component shows at most 60 rows, a target 400.

**Edits name a row key.** An editable row or action carries a stable key (`item.delete`, `f:3:_autoCloseDelay`). `InspectorEngine.TryEdit` rebuilds the target's edit table, finds the key, bounds the value (`InspectEdit.TryTake`: a number is clamped and must be finite, a choice must be in range, text is cut to 128), reads the old value, applies, and logs. A field is editable only with `[AdminEditable(nameof(Setter), Min, Max)]` (`SS3D.Attributes`). The setter is a method on the same type that takes the field's value type and runs the real logic. A setter that is missing or takes the wrong type leaves the field read-only, with a warning.

**One admin log, with undo.** `AdminActionLog` keeps this round's admin actions: console commands (`CommandsController` writes through it) and inspector edits and actions. Each also writes the Serilog `AdminAction` line. An edit keeps the value it replaced. Undo works as a stack per row: the newest change still in effect is undone first, through the same setter, and the undo is logged as its own line, which can't be undone. Most actions (Jump to, Duplicate, Delete) can't be undone; one that returns an undo with its words (`InspectDone`) keeps it on its log line, and undo runs it without needing the row (a removed layer has none). A row the admin changed carries `UndoId`, the log line its undo arrow reverses. The log clears when a round starts `Preparing`.

**Sessions.** `AdminInspectorSubSystem` (on `NetworkSystemsHub.prefab`) keeps one session per admin connection: target, tab and the last snapshot's hash. Every RPC is `RequireOwnership = false` with `[AuthorityCheck(AuthorityKind.Admin)]`, re-checks the Administrator role, and takes from one `InspectorLimiter` (10 a second per connection). The `admin-inspector` clock channel (4 Hz) rebuilds each session's open tab and sends it only when its hash changed. A session ends on close, disconnect, losing the role, or the target despawning (`TargetClosed`, "X is no longer there").

**Characters.** `CharacterInspectorKind` matches a `Human`. Identity: the name (`Mind.CharacterName`), the job (`RoleSubSystem.ServerReassignJob`: role, counts, manifest) and the player. Health: State (Alive or Dead; Dead calls `ForceBrainDeath` and can't be undone), brute and burn as totals (`HealthAdmin`: a fall heals every zone by the same share, a rise is a chest hit through armor), toxin, oxygen debt and blood as percents (`HumanHealthController.SetPool`), Heal all, Gib and Explode (`BodyExplosion`). Control: godmode for that body (`EntityInvincibility.SetServerBody`), Take control (`MindSubSystem.SwapMinds` with the admin's body or ghost) and Bring here (`BodyMover.ServerTeleport`). Outfit: each inventory slot linking to its item, Dress as (`RoleSubSystem.ServerDressAs`) and Strip. A dead body can't be revived yet: its health rows only read, and godmode makes them read only too.

**Containers.** `ContainerInspectorKind` matches anything with a storage container (`HasUi`) of its own: lockers, crates, toolboxes, backpacks. The lid through `Locker`, `SupplyCrate` or `NetworkedOpenable` (open, locked, access read only), a storage item's Item section, then each container's contents as cells (× deletes, a click inspects), Add item (a search with a count), Tip out and Delete all.

**Doors.** `DoorInspectorKind` matches an `AirLockOpener`. Door: position (Open holds it open; bolts and welds refuse), bolted (`MachineWiring.ServerSetBolted`, whatever the wires say), welded, emergency access and the close delay. Power and lights: powered, the APC that feeds it (a link), the wiring's state line and lamps, read only. Access: the levels the door asks for as tags (× removes one, Add access searches the levels by name), Needs (any one or all) and who set it. An admin's access is the door's own for this round (`AirLockAccessGate.ServerSetRequiredAccess`), until Use the room's access; each change undoes to the access before it.

**Tiles.** A target is an object or a tile (`InspectTarget.ForTile`); `TryResolve` takes a tile only on the loaded map with a chunk over it (`TileInspectorKind.IsOnMap`), and a tile subject has no root object, so only `TileInspectorKind` (Order 400) matches and All fields is empty. Layers: what stands on the tile, top layer first, as `Layer` rows (swap from the layer's tiles, × removes), then one Add row over every layer, Clear tile and Spawn here. `InspectTiles` places and clears through the construction service, checks building as the map editor does (`TryPreviewTile`, whose reason it shows), records what it takes away (`TileMap.RecordRemovals`, with setup) and returns an undo that puts it back where the slot is free. Atmosphere (`TileInspectorAir`): pressure (scales the cell's moles), temperature, the mix, Normal air, Vacuum and Ignite. Area: the room, from every room, painted on this one tile (`AreaSubSystem.TryPaintArea`).

**Search and cells.** A `Search` row is drawn by `InspectSearchField` over the catalog its Hint names (`InspectCatalogs`): this client's Items database (`InspectItemCatalog`), its tile assets of a layer (`InspectTileCatalog`) or the access levels; a pick sends only the item id and a count, which `InspectItems.Resolve` checks against the server's database. A `Cell` row is a thing held: consecutive cells share a grid. A kind refuses with a reason by throwing `InspectRefusedException`; the engine answers with its message.

**The panel.** `AdminInspectorUiSubSystem` (self-bootstrapping, on the shell's Hud layer) arms `InspectClickInput` while the local player is an Administrator. With Ctrl+Shift held it suppresses the world's left-click binding, so `DragClickInput`/`SearchClickInput` stand down and no interaction runs; the click opens the panel by the mouse on the topmost `Selectable`. The **Here** row (`InspectHere`) adds the other things on the camera ray, what contains the top one and, last, the tile under the first hit: one chip per root network object, at most four. A floor or plating is the tile's chip, so a click on bare floor opens the tile. Links and chips switch the panel in place and push `InspectHistory` for the back arrow. The panel (`AdminInspectorView`) rebuilds only sections whose rows changed, and never one holding a focused field, an open list or a Danger button waiting for its second click. Escape leaves a field first, then closes the panel; `ToggleMenu` is suppressed while it is open. The open thing keeps a red outline (`InteractionOutlineView.SetInspected`) that hover can't repaint; an open tile is a red cell (`MapEditorSelectionOverlay`, style `Inspected`).

## Start here

- `Systems/Admin/Inspector/AdminInspectorSubSystem.cs`: the RPCs (`CmdOpen`, `CmdSetTab`, `CmdEdit`, `CmdUndo`, `CmdClose`), replies (`TargetSnapshot`, `TargetRefused`, `TargetClosed`), the tick, `TryResolve` (climbs a nested object to its root), and the client API (`Open`, `Edit`, `Undo`, events, `Current`)
- `Systems/Admin/Inspector/InspectorEngine.cs`: `Snapshot`, `TryEdit`, `TryUndo`, `Signature`; no network, so tests drive it
- `Systems/Admin/Inspector/InspectTypes.cs`: the wire types (`InspectTarget`, `InspectSnapshot`, `InspectSection`, `InspectRow`, `InspectValue`, `InspectRefusal`)
- `Systems/Admin/Inspector/InspectBuilder.cs`: `InspectBuilder`, `InspectSectionBuilder` (one method per row type) and `InspectEdit` (a row's server side)
- `Systems/Admin/Inspector/IInspectorKind.cs`: the kind interface, `InspectSubject`, `InspectorKinds.All`; kinds `CharacterInspectorKind.cs`, `ContainerInspectorKind.cs`, `DoorInspectorKind.cs`, `TileInspectorKind.cs` (with `TileInspectorAir.cs`), `ItemInspectorKind.cs`, `GenericInspectorKind.cs`
- `Systems/Admin/Inspector/InspectTiles.cs`: a tile layer placed, swapped or cleared, and its undo
- `Systems/Admin/Inspector/InspectItems.cs`, `InspectRefusedException.cs`: a picked item id checked and spawned into a container; a refusal with its reason
- `Systems/Health/HealthAdmin.cs`, `Systems/StructuralDamage/BodyExplosion.cs`: the Character kind's whole-body health edits and the explode path, shared with the console
- `Systems/Admin/Inspector/InspectorFieldReader.cs`: All fields, `FieldPlan` (per-type reflection cache, `[AdminEditable]` binding)
- `Systems/Admin/AdminActionLog.cs`: the round's admin log and undo
- `Systems/IngameConsoleSystem/Commands/InspectCommand.cs`: `inspect <target|#id> [overview|fields|log]`
- `Editor/Bootstrap/AdminInspectorHubRecipe.cs`: adds the subsystem to the hub
- `UI/AdminInspector/AdminInspectorUiSubSystem.cs`: the client host (chord, click, Here, history, Escape, outline, network events)
- `UI/AdminInspector/AdminInspectorView.cs`, `InspectRowRenderer.cs`, `InspectPanelParts.cs`: the panel, one renderer per row type, and the stateless parts (footer, Log lines, signatures); styles `Content/Systems/UI/AdminInspector/AdminInspector.uss` (catalog `AdminInspectorAssetCatalog`, rebuilt by `UiCatalogRebuildAll`)
- `UI/AdminInspector/InspectHere.cs`: the Here row and the back history
- `UI/AdminInspector/InspectSearchField.cs`, `InspectItemCatalog.cs`, `InspectTileCatalog.cs`: the search row and the local item and tile lists it searches
- `UI/AdminInspector/InspectLayerRow.cs`: a tile's layer row (swap, ×, the search under it)
- `UI/AdminInspector/InspectItemPictures.cs`: an item's picture for a cell or worn slot (`Item.ItemSprite` of the client's spawned copy)
- `Systems/Inputs/InspectClickInput.cs`: the chord, readable from Interactions

## Extension points

- **A new kind of thing:** a class implementing `IInspectorKind` with an `Order` below Item's 500 (a tile subject has no root: check `subject.Root != null` first), listed in `InspectorKinds.All`. Build sections with `InspectSectionBuilder`; give each editable row a key `<kind>.<what>` and a setter that calls the domain's real server method. End with `GenericInspectorKind.ObjectSection`.
- **Make a field editable:** `[AdminEditable(nameof(SetX), Min = …, Max = …)]` on it, plus a public `SetX(T)` that applies it properly. Supported value types: bool, int, float, an enum, string. First users: `AirLockOpener._autoCloseDelay`, `BasicPowerConsumer._powerConsumption`.
- **A new icon:** a kind names icons by word (`cube`, `box`, `user`, `door`…), on a section, a status or a row (`WithIcon`). Add the word to `Ui.Icons` and its `.insp-icon--<word>` rule to the USS, from `Assets/Art/Icons/`; an unknown word draws the cube.
- **A footer button:** add it to `builder.Foot` (the same on every tab); `ToFront()` puts it first. Danger buttons go right.

## Pitfalls

- **Domain code must not reference `Systems/Admin`.** The inspector depends on the domains, never the reverse (`SystemsFolderCycleTests`). A domain exposes setters; the kind in `Systems/Admin/Inspector/` calls them. The console commands depend on Admin, so a kind can't call a command's helper either: move it to its domain, as `BodyExplosion` was.
- **A setter or action that the domain refuses throws `InspectRefusedException`.** `InspectEdit.Write` returns nothing, so a refusal is an exception; the engine answers with its message and logs nothing. Any other exception is logged as a warning and answered "X failed". Better still, hide the row when it can't work (godmode makes health rows read only).
- **An admin's door access isn't saved.** It lives in `AirLockAccessGate`'s server fields for the round; a map save keeps the room's access. Change a room's access in the map editor to make it last.
- **An undo can't trust the slot.** Another admin or the map editor may have built there since. `InspectTiles` puts a removed object back only where its slot is free or still holds what the change placed, and refuses ("Something else stands there now") when none goes back.
- **An unspawned item prefab has no traits.** `Item.Traits` is a synced list filled on spawn, so a slot filter (`Filter.CanStore`) refuses every prefab. Put on spawns the item before choosing its slot.
- **A brute or burn rise lands short on an armored body.** It is a chest hit through `ApplyDamage`, and worn armor absorbs its share; the row then shows the lower total.
- **A field key is `f:<component index>:<field>`.** The index is the component's place in `GetComponentsInChildren`. If the target's components change between the snapshot and the edit, the key may name another component. The edit then fails on a missing field or applies to a field with the same name.
- **`nameof(Setter)` is not a reference.** On IL2CPP with stripping a setter used nowhere else could be removed. Windows builds are Mono with default stripping; a stripped player build would need a `link.xml` entry.
- **Actions run inside the edit RPC.** An action that despawns its target (Delete) ends the session on the next push, with "X is no longer there". The panel stays open on that line, with back and close.
- **Snapshots can arrive late.** After a tab click or a link, a snapshot for the old tab or target may still come. The host drops any whose tab isn't the one asked for, or whose target is the one it left.
- **An item picture needs the client's copy.** A cell or slot draws `Item.ItemSprite` of the spawned object it links to; batch mode, or an object this client hasn't spawned, gets the box glyph.
- **The world click is suppressed by binding, not by a guard.** `InteractionController` is over the class-size cap, so the chord holds `<Mouse>/leftButton` through `InputSubSystem.SuppressBinding` (as the radial menu does) from the frame after Ctrl+Shift goes down.

## Tests

- EditMode `AdminInspectorTests`: undo order (stack per row, undo of an undo, actions), the limiter, value bounds, `[AdminEditable]` binding (a game type, missing setter, wrong type, unsupported type), field listing and caps, edits through the engine (clamp, enum, stale key, a setter that throws), the signature, kind order, Generic's rows, and the text format.
- EditMode `AdminInspectorClientTests`: the Here row (roots, skips, cap), the history, and the view drawing every row type and rebuilding only a changed section.
- PlayMode `AdminInspectorContainerScenarios`: on a toolbox, Add item with a count, a cell's ×, a backpack and an unknown id refused with their reasons, Tip out, Delete all on an empty one; Put on wearing two jumpsuits in turn and a crowbar in a hand.
- EditMode: the search's value bounds, the Search and Cell builder rows (`AdminInspectorTests`); the catalog's ranking and the view's search field and cell grid (`AdminInspectorClientTests`).
- PlayMode `AdminInspectorDoorScenarios`: on the test room's Security airlock, bolts dropped and undone, the position refused while bolted, open and shut, a weld refused while open; an Engineering ID refused, let through by emergency access, by Engineering added with Needs any one, and by Security's tag removed; Use the room's access and its undo.
- EditMode: Tag rows, access levels by name only, the gate's admin access (`AdminInspectorTests`); an admin's bolts over a cut wire (`WireBoardTests`).
- PlayMode `AdminInspectorTileScenarios`: a tile off the map refused; on a floor near the body, swap and × each undone back to the old floor, a wire offered for the floor and an unknown name refused; pressure, Vacuum and its undo, Normal air; Spawn here with a count.
- EditMode: the Layer row's swap and × edits, an action's own undo (refused, then once), the catalog names, a tile taken only by the Tile kind (`AdminInspectorTests`); the Here row's tile chip and the tile catalog's layer filter (`AdminInspectorClientTests`).
- PlayMode `AdminInspectorCharacterScenarios`: on a combat dummy, Strip, brute and burn up and down, toxin and blood, Heal all, godmode making the rows read only, State Dead; on the host, Job and Dress as, and Take control and Bring here refused on the admin's own body; Bring here moving a dummy beside the admin.
- EditMode `SystemicPoolSetTests`: `HealthSimulation.WithPool` sets one pool and keeps its range.
- PlayMode `AdminInspectorScenarios`: an airlock's close delay edited from All fields, clamped, undone twice and logged; an item duplicated, then deleted, ending the session; a body's All fields snapshot under 16 KB (12.4 KB, 48 components; its Overview 2 KB, 2026-12-11).
- Not yet: the `mppm:admin-inspector` scenario (a remote non-admin's forged edit refused) and a visual check of the panel, which need the Editor open.

## Depends on / Used by

- **Depends on:** [permissions](permissions.md) (Administrator role), [players](players.md) (ckey of a connection), [inventory](inventory.md) (items, containers, slots), [health](health.md), [gamemodes-roles-traits](gamemodes-roles-traits.md) (jobs, outfits), [furniture](furniture.md) (lockers, airlocks), [machine-interface](machine-interface.md) (the airlock's wiring), [id-access](id-access.md) (access levels and checks), [cargo](cargo.md) (supply crates), [tile](tile.md) (layers, the construction service, the selection overlay), [atmospherics](atmospherics.md) (a cell's air), [area](area.md) (rooms), [entities](entities.md) (minds, godmode, the body mover), [structural-destruction-explosives](structural-destruction-explosives.md) (explode), the networking hub, `SimulationClock`, [rounds-lobby](rounds-lobby.md) (round start clears the log), [ui-shell](ui-shell.md) (Hud layer, `UiSelect`), [inputs](inputs.md) (the chord, suppression, text entry), [selection](selection.md) (the topmost thing), [interactions-runtime](interactions-runtime.md) (the outline), observer (Jump to moves the admin's ghost)
- **Used by:** [ingame-console](ingame-console.md) (`inspect`, and every admin command's log line)

## Related docs

- Design: [admin-tools.md](../../design/admin-tools.md) §1 (logging), §5 (the inspector)
- Drawing: UI bible, gameplay surface "Admin inspector"
