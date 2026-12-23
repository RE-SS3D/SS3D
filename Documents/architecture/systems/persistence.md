> Code paths: Assets/Scripts/SS3D/Data/Persistence/, Assets/Scripts/SS3D/Systems/Persistence/
> Entry points: PersistenceSubSystem, IPersistenceContributor, EnvelopePersistenceStore, IPersistentSetup, ObjectSetup
> Status: partial
> Verified: df4829f3d — 2026-11-14

# Persistence

## Overview

Layered contributor-based disk persistence for station templates and server meta. `PersistenceSubSystem` orchestrates ordered save/load via `IPersistenceContributor` implementations and wraps payloads in versioned `PersistenceEnvelope` files. Station templates split tilemap structure, area metadata (including authored and APC-less flags), and authored spawn markers; server meta currently covers admin permissions (imported from `Config/permissions.txt`, or the tracked `permissions.default.txt` when no live file exists yet), append-only round history JSONL and the lobby server name/MOTD (`ServerMeta/server-info`, owned by `RoundSubSystem`). `ServerMeta/` also holds JSONL written by other domains: `reset-health` (round observability), `bugs` and `bug-screenshots/` (bug reports). Round-config map pools and round snapshots are planned.

## Start here

- `Assets/Scripts/SS3D/Data/Persistence/PersistenceEnvelope.cs` — envelope wrapper and schema version (7: spawn points carry patrol beacons' names, [bots](bots.md); 6: disposal pipe ends, [disposal](disposal.md); 5: the supply crate is a tile object, `ItemToFurnitureMigration` places older item entries; 4: floor paint; 3: object setup); `IsNewerThanThisBuild` flags a map a newer build saved, which still loads with a warning (`PersistenceSubSystem.LastLoadWasNewerVersion`)
- `Assets/Scripts/SS3D/Data/Persistence/IPersistentSetup.cs` / `SavedSetupEntry.cs` / `ObjectSetup.cs` — authored object setup ([object-setup-persistence](../2026-11_object-setup-persistence.md)): components capture sparse JSON (null at the prefab default) into each placed object's `setup` list; `ObjectSetup.Restore` applies it and reports what it couldn't. `ISetupRecordRoot` (on `Item`) stops a capture at a stored item, whose setup travels in its container's contents. `ISetupScope` lets an object name others its interface changes (air alarm → room vents)
- `Assets/Scripts/SS3D/Data/Persistence/EnvelopePersistenceStore.cs` — JSON file I/O via `LocalStorage`
- `Assets/Scripts/SS3D/Data/Persistence/PersistencePaths.cs` — `StationTemplates/`, `ServerMeta/` (permissions, round-history, server-info, reset-health, bugs), legacy `Tilemaps/`; `OfficialMaps` and `UserMaps` resolve per build (player: `Maps/Official/` and `StationTemplates/`; Unity Editor: the repo's `StationTemplates/` and gitignored `UserMaps/`)
- `Assets/Scripts/SS3D/Data/Persistence/StationMaps.cs` — official and user map storage ([map lifecycle](../2026-12_map-lifecycle.md) Phase 2). Map names are references: an official map's file name (or manifest `id`) means the official map; `user:<name>` is a user map that shares an official name; any other name is a user map. User maps are found in `UserMaps`, then unlisted files in the official folder, then legacy `Tilemaps/`. `SaveTarget` is copy-on-write in a player build (an official map saves as `user:<name>`), in place in the Unity Editor. `Listings` labels a user copy "Firststation — your copy", plus "· based on an older official version" once the official file's sha256 differs from its lineage
- `Assets/Scripts/SS3D/Data/Persistence/MapLineage.cs` — the `lineage` chunk (`baseId`, `baseSha256`, `baseGameVersion`): stamped from the file's bytes when an official map loads, read from the file when a user map loads, written into user maps only (never an official file). No schema bump, as `map-info`
- `Assets/Scripts/SS3D/Systems/Persistence/PersistenceSubSystem.cs` — orchestrator, lifecycle events; station restore resets world-readiness epoch and notifies `TileMapLoaded` after contributors + deferred area flood; large templates use `LoadStationTemplateAsync` (time-sliced place + bulk mutation mute). Successful saves/loads raise `StationTemplateSaved` / `StationTemplateLoaded` (the map editor's save point); a second restore is refused while one runs, and saves fail after a partial restore until a full load succeeds. `CaptureStationTemplateJson` returns the current map as JSON without writing (bug-report bundles)
- `Assets/Scripts/SS3D/Data/Persistence/MapManifest.cs` — the official map list, `StationTemplates/maps.json` ([map lifecycle](../2026-12_map-lifecycle.md)); a release ships it as `Maps/Official/official.json` with each file's `sha256` and every earlier revision's (`revisions`), which `Load` prefers. Each official map's `id`, file, display name and class (`station`, `dev`, `retired`), and the server's `default`. A file it doesn't list is a user map. `ListStationTemplates` never lists the manifest or the updater placeholder (`IsPlaceholder`) and `SaveStationTemplate` refuses its name; `ListStationMaps` returns `MapListing`s (reference, label, class) ordered stations, dev maps, user maps, which the admin's map picker and the editor's Load list show. `DevMapsPreference` (PlayerPrefs `ShowDevMaps`) hides dev maps from lists, never from `-map=`. `MapManifestTests` and `Tools/maps/test_manifest.py` fail when a committed map file has no entry
- `Assets/Scripts/SS3D/Data/Persistence/MapFileSharing.cs` — map sharing: `TryExport` zips the map a reference names into `Data/Exports/<name>.zip` (a user copy carries its lineage); `ImportDroppedArchives` unpacks zips dropped into the user maps folder (run by `ListStationTemplates`; name clashes get ` (2)`; processed zips move to `ImportedZips/` inside it); `Reveal` opens the OS file manager
- `Assets/Scripts/SS3D/Systems/Persistence/TileMapPersistenceContributor.cs` — tilemap + items chunk
- `Assets/Scripts/SS3D/Systems/Persistence/MapInfoPersistenceContributor.cs` — map tags chunk (`map-info`, load order 5: after the tilemap load clears `TileMap.Tags`; e.g. `experimental_walls`, see [tile](tile.md); `DualGridMapConversion` writes it into the dual-grid copy of a template). Optional, so no schema bump: older builds skip it, and drop it if they save over the map
- `Assets/Scripts/SS3D/Systems/Persistence/AreaPersistenceContributor.cs` — area metadata chunk
- `Assets/Scripts/SS3D/Systems/Persistence/SpawnPointPersistenceContributor.cs` — spawn markers chunk (`spawn-points`, load order 110)
- `Assets/Scripts/SS3D/Systems/Tile/SpawnPoints/SavedSpawnPointRecord.cs` — spawn DTO payload
- `Assets/Scripts/SS3D/Systems/Persistence/GasMarkerPersistenceContributor.cs` — gas markers chunk (`gas-markers`, load order 115)
- `Assets/Scripts/SS3D/Systems/Persistence/LiquidPersistenceContributor.cs` — liquid placed in the map editor ([liquids](liquids.md), Floating balls; `liquids`, load order 116). Optional, so no schema bump, as `map-info`; a liquid this build lacks is listed with the skipped objects
- `Assets/Scripts/SS3D/Systems/Persistence/GasCloudPersistenceContributor.cs` — gas clouds placed in the map editor ([map-editor-substances](map-editor-substances.md); `gas-clouds`, load order 117). Optional like `liquids`; a gas this build lacks is listed with the skipped objects
- `Assets/Scripts/SS3D/Systems/Persistence/PermissionsPersistenceContributor.cs` — admin permissions chunk
- `Assets/Scripts/SS3D/Systems/Persistence/RoundHistoryStore.cs` / `RoundHistoryEntry.cs` — append-only round history JSONL and its row
- `Assets/Scripts/SS3D/Systems/Persistence/LegacyTileMapMigrator.cs` — flat tilemap JSON → envelope
- `Assets/Scripts/SS3D/Systems/Persistence/LegacyPermissionsMigrator.cs` — `permissions.txt` → payload
- `Assets/Scripts/SS3D/Data/Persistence/SavedPermissionsPayload.cs` — permissions envelope DTO
- `Assets/Scripts/Tests/EditMode/PersistenceFrameworkTests.cs` — envelope round-trip, legacy tilemap migration, load order
- `Assets/Scripts/Tests/EditMode/SpawnPointAuthoringTests.cs` — spawn registry / DTO / command invertibility
- `Assets/Scripts/Tests/EditMode/ServerMetaPersistenceTests.cs` — permissions migration and round-history append
- `Assets/Scripts/Tests/EditMode/MapFileSharingTests.cs` — export / dropped-zip import
- `Assets/Scripts/Tests/EditMode/StationMapsTests.cs` — name resolution, copy-on-write targets, copy labels and the lineage chunk

## Extension points

- Authored areas: tile chunk `areaIds` are restored as saved when area records carry `authored`; APC-less records carry `noApc`. `ambienceProfileId` and `lightProfileId` are optional room overrides; a save without them loads as the department default. The area payload also stores a map-level `authored` flag so deleting all rooms does not regenerate them on load; legacy flat saves carry `hasAuthoredAreas` through migration. Missing flags keep legacy APC flood defaults. See [area-authoring](area-authoring.md).

- New domain: implement `IPersistenceContributor`, add it to `PersistenceSubSystem.CreateBuiltInContributors()` or call `RegisterContributor` at startup; implement its `DeserializePayload` to read its own DTO (Persistence knows only the interface).
- Station template save/load: `SaveStationTemplate` (its `savedAs` overload returns the reference written, which differs from the name asked for when a player build saves an official map as the user's copy) / `LoadStationTemplate` / `LoadMostRecentStationTemplate`. `StationTemplateSaved` and `StationTemplateLoaded` carry the reference actually written or read.
- Chunks no contributor reads (metadata a newer build added) are carried from the last load and written back unchanged on save, after the contributors' chunks, so an older build doesn't strip them; only New Map forgets them (`ForgetCarriedStationChunks`); every other load replaces them with the new file's. Unknown *fields* inside a known chunk are still dropped. `MapRoundTripTests` re-saves every official map through the contributors' payload types and `BuildEnvelope` and fails on any content change; `PersistenceSubSystem_CarriesAnUnreadChunkUntilNewMap` checks the carry through the subsystem itself.
- Server meta: `LoadServerMeta` (owned by `PersistenceSubSystem.OnStart` when server), `SaveServerMeta` (on `UserPermissionsChangedEvent`).
- Round history: `AppendRoundHistory` — hooked from `RoundSubSystem.ProcessEndRound` with the fixed `RoundOutcome`: mode, map, player count, duration, `trigger`, `winner`, `operativeCkeys` and `fallbackMap` (true only when P2's Extended fallback ran).
- **Deferred:** round snapshot contributors (Phase 2) and player meta.
- **Gap against [persistence-save.md](../../design/persistence-save.md) §4:** of the server settings, only the name, message of the day and OOC mute are saved (`SavedServerInfo`, `ServerSettingsService`). Mode, map, round length, player cap and late join go back to their start-up values on a restart.

- Object setup (schema 3): implement `IPersistentSetup` on the component that owns the settable state; capture only what a player sets, return null at the prefab default, make `RestoreSetup(null)` mean "back to default" and calling it twice harmless. Keys must be unique per object (`ObjectSetupAuditTests`). Setup only: never charge, damage or live simulation (Q22). Shipped maps carry the current `schemaVersion`; `asset_ids.py` stamps it.

- A placed tile object also saves `yaw`, the degrees it is turned off `dir` (furniture and machines the map editor turned; items save a full rotation). No schema bump: absent reads 0, so every older map loads square; a build that predates the field loads a new map facing `dir` and loses the turn if it re-saves.
- Placed tile objects and items (schema 2) save `id`, the prefab's `ObjectAssetReference.Id`, beside the name; loading resolves by id, then by name through `RenamedTileObjects` (`SavedAssetLookup`). A map file written outside the game (`Tools/map_import/`, fixtures) gets its ids from `python3 Tools/map_import/asset_ids.py <files>`; `SavedAssetLookupTests.ShippedMaps_StoreAnIdMatchingEachName` fails on a shipped map without them.

## Pitfalls

- **Station template restore blocks FishNet if sync:** MetaStation-scale `TileMap.Load` without yields freezes Host. Play Mode / Map Editor use `LoadStationTemplateAsync` → `LoadRoutine` + `BeginBulkMutation`. Sync `LoadStationTemplate` remains for EditMode tests only. Hit 2026-07-28.
- **No `Data/Maps/Official` logs `No station templates found to load`.** Fresh Unity player builds have no maps; releases ship the station and dev maps with `official.json` in `Data/Maps/Official/` next to the binary (`Tools/maps/manifest.py package`; legacy `Tilemaps/` no longer ships, though the game still reads one an install kept) (see [data-codegen](data-codegen.md) Paths pitfall / [CI develop-release](../2026-07_ci-develop-release-pipeline.md)). Smoke and load tests seed the same path when staging.
- **A map name with `user:` is not a file name.** Settings, `-map=`, the editor's current map and autosave names carry references; only `StationMaps` turns one into a path, so `user:` never reaches a file name (Windows forbids `:`).
- **Contributor registration vs LoadServerMeta:** register built-in contributors in `OnAwake`, not `OnStart`. Hub spawn can run other systems' `OnStartServer` before Unity `Start`; LoadServerMeta itself runs from Persistence `OnStart` after all Awakes, so `PermissionSubSystem` is already registered for restore. Do not call `LoadServerMeta` from Tile or other domains.
- **Missing spawn chunk leaves stale markers:** tilemap restore calls `TileMap.Clear`, which clears `TileSubSystem.SpawnPoints`. Do not remove that clear — templates without `spawn-points` must start empty.
- **Setup restore must run after the spawn:** FishNet calls `OnStartServer` inside `ServerManager.Spawn`, and a valve's `OnStartServer` sets its prefab default. `PlacedTileObject.Create` / `PlacedItemObject.Create` restore setup right after `Spawn` returns; restoring before it is silently overwritten. Confirmed in FishNet source and `MapEditorScenarios.SavedSetup_WinsOverTheValvesStartingState` (2026-11-14).
- **Station restore epoch:** `RestoreStationTemplate` calls `WorldReadinessSubSystem.NotifyStationTemplateRestoreBeginning` directly (Persistence is hub-spawned; WorldReadiness is DDOL — do not rely on OnBeforeRestore subscription alone).

## Depends on / Used by

- **Depends on:** [data-codegen](data-codegen.md) (`LocalStorage`), [permissions](permissions.md), [tile](tile.md), [area](area.md), [rounds-lobby](rounds-lobby.md), [gamemodes-roles-traits](gamemodes-roles-traits.md) (`CurrentGamemodeName` for round history)
- **Used by:** [tile](tile.md) (save/load backend), [permissions](permissions.md) (import/export), [rounds-lobby](rounds-lobby.md) (round-end history)

## Related docs

- Plan: [persistence_architecture_design_2fe61864.plan.md](../../plans/persistence_architecture_design_2fe61864.plan.md), [spawn_point_authoring.plan.md](../../archive/plans/spawn_point_authoring.plan.md)
- Effort: [2026-07_spawn-point-authoring](../../archive/architecture/2026-07_spawn-point-authoring.md)
- Effort: [2026-07_session-world-lifecycle](../../archive/architecture/2026-07_session-world-lifecycle.md)
- Design (read-only): [persistence-save.md](../../design/persistence-save.md) (the four-layer spec this system implements); [round-config.md](../../design/round-config.md) (blocks map pool contributor); [creative-mode.md](../../design/creative-mode.md) §9
