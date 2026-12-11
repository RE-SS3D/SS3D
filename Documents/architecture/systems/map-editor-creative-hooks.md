> Parent map: [tile.md](tile.md)
> Code paths: Assets/Scripts/SS3D/Systems/Tile/MapEditor/, Assets/Scripts/SS3D/Systems/Tile/SpawnPoints/
> Status: partial
> Verified: cf0add59d — 2026-12-11

# Map Editor — creative mode extension hooks

## Overview

Reserved extension points shipped with map editor v1 for [creative-mode.md](../../design/creative-mode.md) Phase 2. The Scripts tab's four sub-tabs (Spawn Points, Rooms, Starting Air, Creatures) have authoring UI; the remaining reserved hooks are unselected.

Opening the editor takes no `WorldSimSuspension` scope (tech-debt P2.2, plan Decision 10: only map load, clear and import do), but an admin or the host opening it pauses the round through the systems views' admin pause (atmos, power, [creatures](npcs.md) and the round clock; [map-editor-systems-views](map-editor-systems-views.md), Pause and step). It calls `ApplyEditorVisualSuppression`: health/atmos/hit/blast screen feedback is hidden and the atmos fullscreen passes plus wind streaks stop drawing. Closing restores both; the static atmos flag is also cleared in `OnDestroyed` so a scene unload cannot latch it.

Unsaved-change tracking (A4): `MapEditorUndoStack` keeps revision-based save points through undo/redo,
branches and the bounded history. Successful persistence saves/loads set the template identity
(`EditingTemplateName`) and save point; a failed save keeps the edits unsaved, and a new empty map
starts unsaved. Round stop uses this to prompt or autosave before unloading; see [rounds-lobby](rounds-lobby.md).

Object setup ([object-setup-persistence](../2026-11_object-setup-persistence.md)): saved maps keep each object's device settings, locks and container contents. Delete, move and replace undo carry the setup (`RemovedTileRecord.Setup`, `ClearResult.Setup`); the Dropper asks the server for the picked object's setup (`RpcCaptureDropperSetup`), and later places of that asset carry it in `MapEditorCommandDto.Setup` until a palette pick clears it (`MapEditorSetupCopy`, 64 KB cap per submit, refused not truncated). The server knows who has the editor open (`RpcSetEditorOpen`); for them, an interaction step (`ServerInteractionSteps`), a machine-panel control or an inventory move that changes a placed object's setup becomes a `SetObjectSetupCommand` they own (`MapEditorSetupTracker`), so Stop prompts and undo reverts it. Locker lock/unlock skip the ID check for them. Sandbox rules and the rate limit look inside a copy's nested contents.

Select-tool Settings panel (owner, 2026-12-13; [creative-mode](../../design/creative-mode.md) §3): a plain Select click on a placed object opens `ObjectSettings/MapEditorObjectSettingsPanel` on the editor's `hud-layer`. It asks the server by FishNet broadcast (`ObjectSettingsRequest`, keyed by NetworkObject id) and `MapEditorObjectSettingsServer`, a self-made `DontDestroyOnLoad` runner like `GibRunner` (broadcasts need no NetworkBehaviour, and `MapEditorSubSystem` is at its size cap), answers with each `IEditableSetup` component's `[SetupField]` fields (`SetupFields.Describe`, base class first). An `ObjectSettingsEdit` sets one field from text (`SetupFields.TrySet`, clamped to the attribute's range) and runs `ApplyEditedSetup` inside `MapEditorSetupTracker.Run`, so it is an undo step and saves; the server refuses anyone it doesn't know has the editor open. The open panel re-reads every 1.5 s so undo shows. Editable today: atmos ports (`AtmosPortControllerBase`, per-subclass fields; a pump shows only its regulation's target), air alarm mode (dispatched to the room, as its panel does), canister, locker, floor bolts, the filter (`DescribeSetup` overridden to show one switch per gas while the save keeps the bitmask), `SmesController` (switches, rates, charge %), `FuelPowerGenerator` (on, through its own toggle; the panel refuses an unanchored one, a load doesn't) and `AirlockSetup` (on every airlock prefab: approach off leaves `AirLockProximityService`, so the door opens only when used; open and bolted go through the door's own hold-open, close or unpowered pry and `MachineWiring.ServerSetBolted`, bolts raised before the door moves; save key still `airlockApproach`).

## Start here

Spawn Points authoring (**Scripts → Spawn Points**):

- Catalog: `spawn:job:{RoleName}` / `spawn:antag:{Category}` (`MapEditorSubcategory.SpawnPoints`, flagged `SandboxRestricted`). The palette lists only `MapEditorSpawnCatalog.MarkerAntagonists` (Nuclear Operatives); the enum keeps Traitor and Malf AI so old records still load
- Registry: `TileSubSystem.SpawnPoints` (`SpawnPointRegistry`); one marker per tile
- Persist: `SpawnPointPersistenceContributor` (`spawn-points` station-template chunk)
- Effort: [2026-07_spawn-point-authoring](../../archive/architecture/2026-07_spawn-point-authoring.md)

Creatures (**Scripts → Creatures**): `spawn:creature:{id}` entries, stored as spawn points (`SpawnPointKind.Creature`) with the same commands, pins and save chunk, so Delete in either sub-tab clears both. [npcs](npcs.md) `NpcMapMarkers` spawns them. A fallback that wants any crew marker must use `SpawnPointRegistry.TryGetAnyCrewSpawn`, never `Records[0]`.

Gas markers authoring (**Scripts → Starting Air**, [atmos-machinery](../../plans/atmos-machinery.plan.md)):

- Catalog: `gas-marker:{Kind}` through `MapEditorGasMarkerCatalog`: gas source, line fill, room air
- Registry: `TileSubSystem.GasMarkers` (`GasMarkerRegistry`); one marker per tile, whatever its kind. `GasMarkerRecord` holds kind, position, line, pressure and gas fractions, and is the saved, wire and command shape alike. Unlike spawn points it syncs to clients (`TileSubSystem.GasMarkers.cs`), so remote editors see pins and can delete
- Persist: `GasMarkerPersistenceContributor` (`gas-markers` station-template chunk)
- Form: `UI/MapEditorGasMarkerView.cs`. Picking a kind opens it on `MapEditorViewModel.GasMarkerDraft`, which placement reads, so placing needs no Apply. Select opens a placed marker with **Apply to marker**; Dropper copies one into the draft. The Move tool doesn't move markers
- Pins: `MapMarkerEditorView` draws spawn and gas markers under the Scripts layer
- Runtime: [atmospherics](atmospherics.md) `AtmosGasMarkers`

Liquids (**Upper → Liquids**, owner 2026-12-11): click a floor tile and the picked liquid floats over it as a ball, bigger the more there is. It falls and spills when the editor's pause lifts ([map-editor-systems-views](map-editor-systems-views.md), Pause and step): on closing the editor, Resume or Step. In a round nobody paused, as on a sandbox server, every ball falls when anyone closes the editor. A ball that fell stays part of the map: the Liquids tab shows it faint, where it can be erased, added to or picked with Dropper, and it doesn't spill again in that round.

- Catalog: `liquid:{reagentId}` (`Liquids/MapEditorLiquidCatalog.cs`). The entries are the running station's liquid reagents, those with floor colours of their own first, so the tab is empty outside play
- Amount: `MapEditorViewModel.LiquidLitres`, 1 to 50 L, on the slider beside the view tools (`UI/MapEditorLiquidForm.cs`). Dropper takes a ball's main liquid and its litres
- One ball a tile. Placing on a ball adds to it and mixes, up to 50 L. A tile with no floor takes none
- Commands: `PlaceLiquid`, `ClearLiquid` (`Liquids/LiquidCommands.cs`). Undoing a place takes out only what it put in; what has spilled stays on the floor for the round. `MoveCells` carries the balls on its cells (`CellMarkers`), and one that moved spills again where it landed
- Persist: `LiquidPersistenceContributor` (`liquids` station-template chunk): each ball's tile, reagent ids and litres. A round that starts on the map spills them in its first step; a map loaded with the editor open floats them. A new map has none
- The tile layer reaches liquids through `IMapEditorLiquids` (`MapEditorLiquids.Current`), which `FloorLiquidSubSystem` implements, so it doesn't depend on them (`SystemsFolderCycleTests`). The balls themselves: [liquids](liquids.md), Floating balls

Area metadata: `MapEditorArea.cs` adds `MapEditorPermissions.TryAuthorize`-gated inspect/apply RPCs and server undo/redo; `UI/MapEditorAreaView.cs` edits the selected room. Names, department tags and explicit access masks persist through the existing area contributor. Room editing is selected through **Scripts → Rooms**. Its palette uses the standard Construct/Select/Dropper/Delete toolbar; New room is a distinct + palette entry, with numbered room names and creation/first stroke grouped in undo. Scripts markers default off and follow entry/exit of the Scripts category. `MapEditorAreaOverlay` renders the synced area membership with the gizmo color palette (one mesh per chunk; Resources shader). Areas is off by default in Layer View Mode, enabled by Scripts → Rooms across its existing toolbar tools and hidden on other tabs/editor close. Room and layer controls reuse `MapEditorView.SwitchRow`. Department mode previews read-only access bits and retains the custom override. Areas also shows UI Toolkit room-name labels anchored on a tile near each room center; names sync through a buffered snapshot and refresh on rename/undo. Room strokes start on the raw left-button press and end on its release (the `Place` action is release-only, so reading it painted only the release tile), with Shift for a rectangle read live, as tile drags do; `MapEditorRoomPaintScenarios` guards it. Painted boundaries, APC-less room creation and reversible line/rectangle strokes are implemented and manually accepted by the owner in the editor ([area-authoring](area-authoring.md)); release dogfood remains A2.5.

Systems views (Atmos and Power: network colours, badges, Select tracing with live numbers, problem markers shared with Map Check, admin pause and step, Room air): child map [map-editor-systems-views](map-editor-systems-views.md). Code in `MapEditor/SystemsView/`, `MapEditorSystemsView*.cs`, `MapEditorSystemsOverlay.cs`, `MapEditorRoomAirOverlay.cs` and `UI/MapEditorSystems*.cs`; the domain halves live in [atmospherics](atmospherics.md) and [electricity](electricity.md).

Sharing (A5): the Save popover's **Save & Export** saves, then zips the template into `Data/Exports/` on the server's disk (`RpcExportMap` → `MapFileSharing.TryExport`). On a host it opens the file manager with the zip selected and copies its path to the clipboard; a remote client only gets a toast, because the file is on the server. The Load popover's **Open Maps Folder** opens `StationTemplates/` (host only); zips dropped there import on the next list. A Load reports objects this build doesn't have (`TileMap.LastLoadSkipped`). Testers' guide: `Builds/TESTERS.md`, shipped in the release zips.

Open build: only a server launched with `-sandbox` uses `OpenBuildMapEditorAuthorizer` (anyone not Restricted may edit, without becoming admin); every other server is admin-only (`MapEditorPermissions.CreateDefault`). The standalone `-openbuild` switch was removed in tech-debt P1.11. For those non-admin "sandbox players" (`MapEditorPermissions.IsSandboxPlayer`), `MapEditorRateLimiter` throttles edits (4000-operation burst, 400/s refill; `RpcExecuteCommands` and `RpcMoveObject` share one budget). They may only undo or redo when the newest history entry is their own (history entries record their owner's client id), and they can't delete maps or overwrite maps saved by someone else this session (`MayReplaceMapFile`).

Sandbox lockdown ([2026-11_sandbox-server](../2026-11_sandbox-server.md)): `-sandbox` is the one open-build mode. With `MapEditorPermissions.PersistenceAllowed` off (`ServerSettings.MapPersistence`), Save, Export, Load, Delete, New Map and the round-end autosave are refused for everyone. `MapEditorSandboxRules` refuses spawn-point commands and the nuke/disk assets to sandbox players (also on move), but not gas markers, and `RpcSetInvincible` refuses them. On open the server sends a `MapEditorCapabilities` TargetRpc; the view hides Save/Load, the Player Invincible switch, every `SandboxRestricted` sub-tab (Spawn Points, Creatures; `MapEditorCatalog.IsShown`, so opening Scripts lands on Rooms) and denied palette entries (`MapEditorCatalog.HideSandboxDenied`). Ghosts may edit (the open check only asks for a spawned entity).

Save validation uses `Tile/Validation/MapValidationService` for the server's selected mode after saving. It also carries the systems views' problems (pipes and power, [map-editor-systems-views](map-editor-systems-views.md) **Problems**): each domain's pure analyzer is the one source for both Map Check's rows and the view's markers. `MapValidator` names palette locations through `MapEditorSubTabs.PathOf` ("Scripts → Spawn Points"); `MapEditorCatalogMappingTests` fails if a sub-tab label is hard-coded in its strings. An issue may carry `EntryKey` (missing spawns, nuclear checklist, missing air alarm, scrubber, vent or APC, an atmos device in a room with no power); Map Check then shows **Show in palette**, which searches `MapEditorCatalog.SearchTermFor(key)` and opens that sub-tab. The key constants live on `MapValidator` and `MapEditorPaletteSearchTests` checks each is in the palette.
Incomplete maps remain saveable; errors and soft warnings open an author-only scrollable Map validation popover
(with no timed dismissal). Unknown job markers, markers without plenum flooring, and devices that cannot do their job are soft warnings: vents or scrubbers with no air alarm (a room with none, or a device outside every room), vents, scrubbers or gas pumps with no pipe on a line they attach to on their own tile, an air alarm facing no room, a room with vents but no scrubbers or the reverse, a painted room whose devices have no APC, a room with more than one APC, a line fill with no pipe on its line, and a gas source or room air marker outside a sealed room (`AtmosRoomFlood`). "Room" means an [area](area.md): one APC's flood fill bounded by walls and doors, or a painted room on an authored map. It is not always one physical room, and APC default names repeat, so these warnings carry a position.
The same policy blocks round Start; see [rounds-lobby](rounds-lobby.md). Validation does not implement job-to-spawn assignment.

## Extension points

| Hook | Location | v1 default | Phase 2 use |
|------|----------|------------|-------------|
| `IMapEditorAuthorizer` | `MapEditor/Authorizers/` | `AdminMapEditorAuthorizer`; `OpenBuildMapEditorAuthorizer` only with `-sandbox` | Builder role in creative-mode session |
| `MapEditorPlacementMode` | `MapEditorPlacementMode.cs` | `Normal` | `CreativeInstant` skips construction ladder |
| `MapEditorSaveTarget` | `MapEditorSaveTarget.cs` | `LocalTemplate` | `RoundConfigPool` when round-config lands |
| Scripts → Rooms | `MapEditorAreaPainting.cs`, `UI/MapEditorAreaView.cs` | Standard Construct / Select / Dropper / Delete for rooms | Rich region selection / stamps |
| `MapEditorCatalogSo` filter profiles | not yet in code | full catalog | `CreativeStructural` palette subset |
| Scripts → Spawn Points | `MapEditor/MapEditorSpawnCatalog.cs`, `Tile/SpawnPoints/` | **shipped** (authoring + save) | Runtime job→point resolution; round-config coverage |

Data contracts for Phase 2 vertical slice (per creative-mode §10):

1. Gamemode pool entry — empty antag categories, Builder job-list override
2. `MapEditorCommandService` with `PlacementMode.CreativeInstant`
3. Save via `IMapEditorPersistence` (`MapEditor/Persistence/MapEditorPersistence.cs`) targeting round-config map pool (blocked on persistence Phase 1b)

## Pitfalls

- **The Settings panel sees nothing on the Rooms tab:** Rooms (and an open paint tab) takes its own clicks (`TakesOwnInput`), so the Select tool, and with it the panel, doesn't run there. Scenarios open Machines first. Hit 2026-12-13.
- **A UI element added outside `map-editor-root` gets no editor styles:** the stylesheet sits on the view's root, not on the document's `overlay-root`. Add panels under `hud-layer`, which also hides with the UI. Hit 2026-12-13.
- **Invincibility outlived the session:** `EntityInvincibility` holds its flags in statics, and only a remote client's disconnect cleared them, so the host's own flag carried into the next session in the same process and the next editor PlayMode run (domain reload off). Hits then did nothing, with no error: `NukeOpsScenarios.SquadDownedThenCritical_RoundGoesOn` failed after `scenarios:MapEditor` with 40 M4 rounds leaving the operative Healthy. `MapEditorSubSystem.OnStopServer` now calls `EntityInvincibility.ResetAll()` and `OnStopClient` clears the client mirror. Staying invincible after closing the editor is still per session (owner decision). The editor pushes its Invincible setting on the first opening of a session; that "sent" flag is `EntityInvincibility.EditorSettingSent`, so `ResetAll()` clears it too and the next opening protects its builder again. PlayMode scenarios share one session, so `ScenarioFixture` calls `ResetAll()` before each one: a map-editor scenario left the next one's hits doing nothing (`MedicalScenarios`, 2026-12-11). Hit 2026-11-17.
- **A command that changed nothing must not undo anything:** tile, item and move commands implement `IReportsChange`. A refused place or move and an empty clear report `Changed == false`; `MapEditorCommandService.Execute` then returns false and pushes no undo step, and their `Revert` does nothing (before tech-debt P2.4, undoing a blocked place cleared whatever blocked it, and a blocked move deleted the source). `TryClearTile` reports success on an empty slot, so tile clears read the recorded removals instead; `TryClearItem` reports whether it removed one. `RpcMoveObject` toasts "Can't move that there." on a refusal.
- **In-world changes land a frame after their RPC:** `InteractionSource.Interact` only queues an interaction; its `Start` runs the next time the source updates (`UpdateInteractions`). Snapshotting setup around `CmdRunInteraction` saw no change and recorded nothing. Track around the step itself (`ServerInteractionSteps.Wrap`, installed only while someone has the editor open). Hit 2026-11-14.
- **No in-world interaction with the editor open:** the MapEditor input context masks Interactions, so setup is set while playtesting (editor closed) and caught by the next save; the editor-open tracking and lock bypass only fire through server paths today. An in-editor Use tool is a follow-up. Owner decision 2026-11-14.
- **A new item is missing from the library with no error:** the palette and saved maps only see assets under `Content/Data/TileMap/Resources`, so a prefab with an `ObjectAssetReference` but no `ItemObjectSo` works in play and cannot be placed. An item missing from the baked `MapEditorCatalog.asset` is inferred at runtime without its asset path, so it lands in Items › Misc, not its folder's sub-tab, until the catalog is regenerated. `AssetAudit.TileMapTests` checks this for `Items/Weapons/` only. Hit 2026-11-06 (C4, X4, energy weapons).
- **A form test sees no edits outside a live panel:** UI Toolkit fields raise `ChangeEvent` only when attached to a panel, so `view.Build(new VisualElement())` passes the build and silently drops every edit. Host the view in an `EditorWindow`, as `GasMarkerAuthoringTests` and `MapEditorAreaViewTests` do. Hit 2026-11-05.
- **The gas marker form closes itself off its sub-tab:** `RebuildGrid` closes it whenever the sub-tab isn't Starting Air, and any view model change can rebuild. A test must select Starting Air first or the form is gone by the next query. Hit 2026-11-05.
- **Room form shows blank labels / default white controls:** runtime panels do not inherit the Editor theme; the room form needs an explicit font, text colors and field/input styles in `MapEditor.uss`. Use stacked labels and bounded scrolling; toolbar tools need baked icon references.

## Tests

- EditMode `MapEditorObjectSettingsTests` (field reading, parsing and clamping, every airlock prefab has `AirlockSetup`); PlayMode `MapEditorObjectSettingsScenarios` (Select click opens the vent's panel, edits reach the vent and undo; an airlock leaves the proximity service and undo brings it back).
- `MapValidationTests`: shared requirements, nonblocking warnings, room device checks, the systems views' issues as warnings with Locate under every v1 id, repair and scrollable literal-text save report.
- `MapEditorCommandRevertTests`: save points across undo/redo, branches, the history limit and new-map/load resets; undo ownership for sandbox players.
- `GasMarkerAuthoringTests`: registry, refused records, save round trip, undo, placement gate, Map Check wording and the form. `AtmosGasSupplyTests`: mixes, holding, room air and the flood.
- `MapEditorLiquidTests`: adding to a ball and undoing it, a full ball, erase and undo, undo after a fall, only what was added falling again, the save round trip, refused requests, the tab's entries, and what clients are sent.
- `MapEditorPaletteSearchTests`: palette-wide search (tab order, Scripts, sandbox, department), `OpenSubTab`, last-tab round trip and fallbacks, Map Check entry keys.
- `SandboxServerTests`: sandbox profile, persistence gate, capabilities, denylist and catalog filter.
- `MapFileSharingTests`, `MapLoadSkippedSummaryTests`, `MapEditorRateLimiterTests`, `AdminTokensTests`: export/import round trip, load-loss summary text, edit throttling, admin-name tokens.
- `ObjectSetupPersistenceTests`: sparse capture, save round trip, schema 2 maps, load-loss reporting, undo of delete/move, Dropper copy, editor-user undo steps, newer-schema toast, sandbox nested refusal. `MapEditorScenarios`: restore after `OnStartServer`, a valve turned by hand with the editor open, nested locker contents. `ObjectSetupAuditTests`: setup keys unique per object.
- Systems views: see [map-editor-systems-views](map-editor-systems-views.md#tests).
- `MapEditorAreaViewTests`: room drafts survive toast/undo-state refresh; department defaults and explicit access submit distinct masks; read-only department previews preserve custom overrides; Areas follows the Rooms category across its standard tools; overlay meshes preserve tile positions and gizmo colors. Run `Testing/ui/validate.sh --steps compile,editmode`; release dogfood remains A2.5.

## Related docs

- Known design deltas: [REVIEW_2026-10 — Known delta](../../design/REVIEW_2026-10.md#known-delta-revised-design-vs-code) — rows: area, creative-mode (area fields, per-gamemode fit check, item placement)
- Parent: [tile](tile.md); child: [map-editor-systems-views](map-editor-systems-views.md)
- Design (read-only): [creative-mode.md](../../design/creative-mode.md)
