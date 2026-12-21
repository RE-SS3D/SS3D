> Implements: Documents/design/creative-mode.md §9; Documents/design/persistence-save.md §3; Documents/design/round-config.md §2
> Touches systems: persistence, tile, map-editor-creative-hooks, rounds-lobby, networking-session (updaters), ci (develop-release), tools
> Status: in-progress

**Progress:** investigation done 2026-12-19 against `14d105d89`; owner decisions taken the same day (below). Phases 0 and 1 built 2026-12-19 (see [Phase 1 as built](#phase-1-as-built)); phases stack on this branch; Part 1 (phases 0 + 1) is PR #1902. Phase 2 built 2026-12-19 on top (see [Phase 2 as built](#phase-2-as-built)), rebased onto `develop` 2026-12-20 as PR 2; unplaytested. Phase 3 built 2026-12-19 on top of Phase 2, local until PR 2 merges (see [Phase 3 as built](#phase-3-as-built)). Phase 4 built 2026-12-21 on top of Phase 3, also local (see [Phase 4 as built](#phase-4-as-built)). Serves [map-authoring.md](../milestones/map-authoring.md) A6 (adopted maps ship in every release).

# Map lifecycle: ownership, distribution and collaboration (Dec 2026)

A station map is a JSON station template that the in-game Map Editor writes. Contributors without Unity or Git build maps in release builds, while programmers change the same maps on `develop` almost daily. About 60 of the 69 commits that touched `Builds/Game/Data/StationTemplates/` landed between 2026-11-08 and 2026-12-18, most of them feature PRs adding machinery, beacons or dual-grid walls. Today every handover is reconciled by hand. This effort gives maps a lifecycle with five parts:

- who owns each file
- which files ship where
- what a working copy was based on
- how two edits of one map combine
- what the updater may delete

It reuses the envelope, the release manifest, the updater's hash rule and the registry merge-driver pattern that already exist.

## Current state

What the code does at `14d105d89`. Each problem area from the brief is marked **partly solved**, **small fix** or **architectural**.

| Area | Today | Gap | Kind |
|---|---|---|---|
| Schema versioning | `PersistenceEnvelope.schemaVersion` = 8 with a history comment. A newer file loads with a warning. | The number never selects a migration. Migrations are content-driven at load (`SavedAssetLookup` by prefab GUID, `RenamedTileObjects`, `ItemToFurnitureMigration`, grating→plenum), and a file is only fixed when someone re-saves it. Shipped maps are restamped by hand. `Tools/map_import/asset_ids.py` still says `SCHEMA_VERSION = 7`. Unknown chunks and fields are dropped on re-save. | partly solved + small fix |
| Map identity | The filename. | No id, display name, author or base revision. `SavedTileMap.mapName` is always `UnnamedMap` at runtime. `createdAt` is rewritten on every save. | architectural |
| Instance identity | Tile objects are keyed by cell, layer (from the asset) and `dir` on cardinal layers. Areas have a `ushort id`. | Items, spawn points, gas markers and liquids are keyed only by float position. No object has a per-instance id. | workable for merge (see [Semantic diff](#semantic-diff-and-merge)) |
| Serialization | Minified `JsonUtility`; each chunk is a JSON string inside the envelope. Tile order is deterministic; item order is insertion order. | Every map is one line (Firststation is 2.7 MB), so two edits to one map always conflict in git, and a PR diff is unreadable. Re-saving is not byte-identical (`createdAt`, `gameVersion`). | architectural (tooling, not format) |
| Discovery | `ListStationTemplates()` lists every file in `StationTemplates/` and `Tilemaps/`. | No classification. `disposaltest` and the legacy `Tilemaps/teststation` appear in the admin picker. The default map (`classic-ministation`) and `BugReportSubSystem.ShippedMaps` are hardcoded. | small fix |
| Editor save | Save and Save As write `StationTemplates/<name>.json` with overwrite on. | A release-build edit overwrites the bundled map in place. Nothing records what it started from. | architectural |
| Distribution | `develop-release.yml` `seed_cwd_data` copies both folders whole and asserts three names. | No include filter: dev maps ship in stable releases. | small fix |
| Test isolation | Fixtures live in `Testing/fixtures/stations/`, which nothing packages. | Works. It covers automated fixtures only, not manual dev maps. | solved |
| Updater | `.ss3d-release.json` holds the sha256 of every shipped map file. For each map in the old install: if it is unchanged it gets refreshed. If it was edited and the new release ships that name, it is moved aside as `<map> (local copy).json`. Anything else is kept. | A retired official map that was never edited is dropped, which is correct. A user-edited one is kept under the official name forever. "(local copy N)" files pile up, and nothing records their base. Nightlies can't be installed through the updater, and moving from a nightly to the latest stable can be a downgrade. | partly solved |
| Clients | Clients never read map files: the tilemap replicates from the server. | Map files matter only to a host, a server or a mapper. Distribution changes can't break joining a server. | n/a |
| Validation | Map Check and the pre-countdown check (`MapValidator`) run on a loaded map. EditMode tests scan shipped maps for current schema, ids and placement. | No CI check reads a map PR's *content* change. | small fix + tooling |
| Integration | By hand. Commit `e3aaf812d` reconciled two Firststations cell by cell. `fab2edb2f` merged only one chunk. | No diff or merge tool. Replacing a file with a stale working copy silently reverts upstream work. | architectural |

## Design principles

1. **Ownership comes from where a file lives, not from what it says.** A copy of an official map must never claim to be official, so classification lives in a repo manifest, never inside the map file.
2. **Official files are immutable in a release.** Their raw sha256 is their revision id. The release manifest and the updater already use it.
3. **Lineage is a hint, and inference is the backstop.** A working copy records its base revision when the build can record it. When the record is missing, tooling finds the closest official revision in git history. Both are deterministic.
4. **Merging is semantic, three-way and refuses to guess.** Independent changes combine automatically. Overlapping changes are reported, never resolved silently.
5. **C# owns the format; Python owns the tooling.** Python tools read the envelope (as `asset_ids.py` does today) and depend on generated tables exported from Unity, which a test keeps in sync. They never re-implement load-time migrations.
6. **The updater deletes only bytes it shipped.** A file whose hash is not a known official revision is never removed.

## Proposed architecture

### Map classes and the manifest

`Builds/Game/Data/StationTemplates/maps.json` is a small, hand-edited file committed beside the official maps:

```json
{
  "default": "classic-ministation",
  "maps": [
    { "id": "classic-ministation", "file": "classic-ministation.json", "name": "Classic MiniStation", "class": "station" },
    { "id": "firststation", "file": "Firststation.json", "name": "Firststation", "class": "station" },
    { "id": "disposaltest", "file": "disposaltest.json", "name": "Disposal test", "class": "dev" },
    { "id": "ministation", "class": "retired" },
    { "id": "teststation", "class": "retired" }
  ]
}
```

| Class | In the repo | Stable release | Nightly / `develop-*` | Unity Editor |
|---|---|---|---|---|
| `station` | official folder | shipped, listed | shipped, listed | listed |
| `dev` | official folder | shipped, hidden until **Show dev maps** is ticked | same | same |
| `retired` | no file | removed by the updater when unmodified | same | — |
| test fixture | `Testing/fixtures/stations/` | never (unchanged) | never | loaded by tests only |
| user map | user folder | never touched | never touched | gitignored |

- **`id`** is the stable identity: lowercase and never reused. Renaming the file or the display name keeps the `id`.
- **`retired`** entries stay in the manifest permanently. They cost one line each and are how the updater knows a name was ever official.
- **Adding a map file without a manifest entry fails a test.** Promoting a map from `dev` to `station` is a one-line, reviewable change. Making a map player-facing becomes a deliberate act.
- **Show dev maps** is a checkbox above the admin map picker and the editor's load list. It is off by default and remembered per viewer in the local player settings. A server started with `-map=<dev id>` still loads that map, because the toggle hides maps from lists and never blocks them.
- The official playable stations are **Firststation** and **classic-ministation** (owner, 2026-12-19). Everything else that ships is `dev` or gets retired.

### Official and user storage

In a **player build**:

- `Game/Data/Maps/Official/` holds the official maps and a generated `official.json`, which is the manifest plus each file's sha256 and the sha256 of every earlier revision of each `id`.
  - The updater manages it like `Game/`: it replaces the folder whole and never merges it.
  - The editor never writes to it.
- `Game/Data/StationTemplates/` is the **user folder**. It keeps today's path, so existing local maps, dropped-zip import, **Open maps folder** and server operators' saved maps all keep working unchanged.

In the **Unity Editor**, the official folder is the repo's `Builds/Game/Data/StationTemplates/` and stays writable: programmers keep editing official maps and committing them, as they do now. User saves go to a gitignored `Builds/Game/Data/UserMaps/`. `PersistencePaths` gains the two roots. `Paths.cs` already tells the editor and a player apart.

**Copy-on-write.** In a player build, saving a map that was loaded from the official folder writes a user map of the same name, with its lineage recorded. Nothing asks the mapper anything; the save toast says "Saved as your copy of Firststation". The picker and the editor's load list show both maps, labelled:

- **Firststation** (official)
- **Firststation** — your copy · based on an older official version

The "older" badge appears when the copy's base sha256 differs from the installed official file. That tells a mapper their working copy is outdated without any Git.

**Resolving a name.** `-map=` and saved settings resolve an official `id` first, then a user map name. `-map=user:<name>` forces the user map.

### Lineage chunk

The map gets a new optional chunk, `lineage` (no schema bump, the same precedent as `map-info`):

```json
{ "baseId": "firststation", "baseSha256": "<sha256 of the official file as loaded>", "baseGameVersion": "0.26.3" }
```

- **Loading an official map** stamps the lineage from the bytes on disk.
- **Saving a user map** carries its lineage forward unchanged.
- **A fresh map** has no lineage.

The raw byte hash is enough because official files are immutable in a release, and it matches the hashes in `.ss3d-release.json` and `official.json`.

Older builds would drop an unknown chunk. So Phase 0 makes `PersistenceSubSystem` **carry unknown chunks through** a load and save (keep the raw `PersistenceChunk`, write it back). From then on any metadata chunk survives builds that predate it. Copies saved by builds older than Phase 0 rely on inference.

**Inference.** Given a map file and an `id`, the tooling walks `git log` of that official file. It picks the revision with the smallest semantic diff to the file; a tie goes to the newest revision. `e3aaf812d`'s manual reconcile did the same thing by eye.

### Revision identity

| Concept | Where | Notes |
|---|---|---|
| Stable identity | manifest `id` | user maps: filename |
| Display name | manifest `name`; user maps: filename | `mapName` stays legacy and unused |
| Schema version | envelope `schemaVersion` | format compatibility only |
| Content revision | raw sha256 of an official file | the game version is never used as a content revision |
| Base revision | `lineage.baseSha256` | or inferred |
| Ownership / class | which folder, plus the manifest | never stored in the file |

A **canonical content hash** is a hash of the parsed map with `createdAt` and `gameVersion` removed, every payload decoded, keys sorted and items sorted. It exists only in the tooling, for "did this content actually change". The game never computes it, so C# and Python can't drift.

### Semantic diff and merge

`Tools/maps/` is a stdlib-only Python package built on `asset_ids.py`'s envelope codec. It provides `mapdiff`, `mapmerge` and a git merge driver, and holds the shared library code behind them.

Each element gets a key and a value:

| Element | Key | Value |
|---|---|---|
| Tile object | world cell (chunk origin + x, y), layer, `dir` on wall-mount layers | prefab `id`, `dir`, `yaw`, `setup` |
| Floor per-cell data | cell + field (`areaIds`, `floorDecalIds`, `floorPaint`) | value |
| Item | prefab `id` + position rounded to 1 cm (nearest-match pairing for moved items) | position, rotation, `setup` |
| Area | `id` | record. The same new `id` added on both sides with different records is a conflict. |
| Spawn point / beacon | `kind` + cell (+ `beaconName`) | record |
| Gas marker | cell + line | record |
| Liquid ball | position rounded | record |
| Tags | tag | present / absent |
| Unknown chunk | `contributorId` | whole payload |

- **Layer.** A cell's layer isn't serialized; it comes from the asset. Unity generates `Tools/maps/asset_layers.json` (prefab id → layer, footprint and wall-mount flag). An EditMode test fails when the file is stale, the same way the icon and art indexes are checked.
- **Keying by prefab GUID** makes object renames invisible to the diff.
- **Three-way rule per key:** if only one side changed the key, take that side. If both sides changed it identically, take it. Otherwise it is a **conflict**.
- **After the merge,** a footprint pass flags any multi-cell objects that now overlap, using footprints from `asset_layers.json`.
- **Output:**
  - the merged envelope (`createdAt` from the newest input, schema = max)
  - a conflict list: cell, layer, base, ours, theirs
  - an ASCII layout around each conflict, reusing the printer in `generate_disposal_test_station.py`

**Schema skew is handled by the three-way merge itself.** A mapper's working copy and its base usually come from the same build, so they share a schema. The upstream side then carries both the schema changes and the migrations (a supply-crate item becoming a tile object, renamed prefabs, a new SMES field) as ordinary "theirs changed, ours didn't" edits. The merge takes them automatically.

There is one case where the mapper's build saves a field it doesn't know as missing: the base is *newer* than the build that saved the copy. To handle it, `PersistenceEnvelope`'s history comment becomes a generated table, `schema_fields.json` (field → version that introduced it). For a field newer than the copy's `schemaVersion`, the merge takes the base's value. Without the table, that field would look like the mapper deleting it.

**Git merge driver.** `.gitattributes` gets `Builds/Game/Data/StationTemplates/*.json merge=ss3d-map`, registered by the existing `Tools/merge/setup.sh` and following the `registry_merge.py` contract (`%O %A %B %P`, plus a `--resolve` mode). A conflict leaves the file conflicted and writes the report beside it.

This also fixes the most frequent case, which has nothing to do with the mapper: two feature branches that both touched Firststation. GitHub's own conflict check doesn't run custom drivers, so those PRs still merge `develop` locally, as registry conflicts already do.

### Submission pipeline (no Git for the mapper)

1. In the editor, the mapper clicks **Export** (`MapFileSharing`, which exists today). The zip now carries the lineage chunk.
2. The mapper attaches the zip to a GitHub issue form, **Map submission**, which asks which official map it builds on (a dropdown of `station` and `dev` ids, or "new map") and what changed.
3. A maintainer runs `Tools/maps/submit.py <zip|issue#>`. A workflow runs it automatically in Phase 5. It:
   1. reads the lineage, or infers the base
   2. checks out the base revision
   3. runs the three-way merge against `develop`'s official file
   4. runs the offline checks below
   5. opens a branch and PR containing the merged map, with a semantic changelog (+412 tiles, 3 areas renamed, 2 beacons moved) and any conflicts
4. Conflicts block the PR. A maintainer resolves each conflict cell by keeping one side, with `--take ours|theirs` per conflict id. Alternatively, the mapper loads the merged map (which keeps upstream's side at each conflict) and the editor shows the conflicts as **Map Check problem markers**, the marker system that already exists for Atmos/Power views. The mapper fixes them in-game and exports again.

A brand-new map has nothing to merge: it becomes a PR adding the file and a `dev` manifest entry, and promoting it to `station` is a later one-line change.

The design's "promotion is a file handoff" ([creative-mode.md](../design/creative-mode.md) §9) still holds. The handoff just stops needing a person to reconcile files.

### Mapper's guide

The submission process must fit in these steps, written for `TESTERS.md` and the issue form in Phase 4. If a step needs more explanation than this, the tooling is wrong, not the guide.

1. **Open the official map in the editor and build.** Saving creates *your copy*; the official map is never changed. The load list shows both.
2. **If your copy says "based on an older official version",** the official map changed after you started. Keep working: the merge takes care of it.
3. **When you're done, press Export.** The editor names the zip and opens its folder.
4. **Open a new "Map submission" issue,** attach the zip and say in a sentence or two what you changed.
5. **Read the bot's reply on the issue.** It says one of three things:
   - *Merged cleanly:* your map plus everything changed upstream since you started, as a PR a maintainer reviews. Nothing more to do.
   - *N conflicts:* you and someone else changed the same spots. The reply lists each spot (room name and grid position) with a small picture of both versions, and attaches a merged map. Load it, fix the spots Map Check marks, export again and attach the new zip to the same issue.
   - *Can't process:* what's wrong in plain words, for example "this zip has no map" or "map id not recognised".

The bot's reply never uses Git words (base, rebase, ours/theirs). It speaks of "your changes", "changes made since you started" and "spots you both changed".

### Mappers on newer builds

The updaters gain an opt-in channel: a `channel` key in a small `Game/Config/update.json`, values `stable` (default) or `nightly`. The nightly channel installs `develop-nightly` and treats its tag as newer than any stable release. That removes the current nightly → stable downgrade. A mapper on nightly starts from official maps at most a day behind `develop`, which shrinks merges to almost nothing. This needs no separate mapping branch.

### Updater rules (deterministic)

For each file in the old install's map folders:

| File | Action |
|---|---|
| In the old `Maps/Official/` | Replaced as a whole by the new release's folder. |
| In `StationTemplates/`, its sha256 matches any official revision ever shipped (`official.json` history, or the old `.ss3d-release.json` defaults) | An untouched official copy. Removed, because the new official folder provides it. Phase 2 migration only. |
| In `StationTemplates/`, anything else | A user map: kept under its name. It no longer competes with an official name, because official maps live in their own folder. |
| A `(local copy N)` file from the current updater | A user map: kept. |
| A legacy `Tilemaps/` file | Same rules. The folder stops shipping once its maps are `retired`. |

- **Retiring a map** removes it from the official folder. A user's edited copy of it stays.
- **A map the user made from scratch** is never touched: its hash can't match an official revision.
- **The one backup the updater keeps** still covers a bad update.

The dedicated-server zip gets the same layout. It has no updater, so its operator replaces `Maps/Official/` when unzipping.

### Automated enforcement

Each check is cheap and deterministic: no Unity scene, no multiplayer.

| Check | Where | Phase |
|---|---|---|
| `asset_ids.py` schema matches `CurrentSchemaVersion` (read from the C# source, not duplicated) | Python unit test in docs-check | 0 |
| Every official file is in `maps.json` and every non-retired entry has a file. `id`s are unique and lowercase, classes are valid, `default` is a `station` | EditMode test + Python test | 1 |
| Release packaging includes only `maps.json` and its `station` and `dev` maps (the packager reads the manifest; the test runs it against a temp dir) | Python test | 1 |
| Official maps load and save canonically unchanged (round-trip determinism) | EditMode test | 0 |
| `asset_layers.json` and `schema_fields.json` are current | EditMode test | 3 |
| A PR that changes an official map gets a sticky semantic-diff comment. The check **fails** if the PR removes content that `develop` added since the merge-base (stale-copy revert) | PR workflow, Python only | 3 |
| The updater's migration (pristine-official removal, user-map retention, retired maps, no-manifest installs) | `test_update_linux.py`, `test-update.ps1`, `e2e-windows.ps1` | 2 |

The PR check reuses the sticky-comment pattern of the failed-test PR comments. It must run on a paths filter so it costs nothing on PRs that don't touch maps.

## Phases

The phases are built in this order as commits on one branch, `docs/map-lifecycle`, and ship as three PRs (see [Branch and PRs](#branch-and-prs)). Phases 0, 1 and 3 change no runtime behaviour a player sees except the picker, so they can land fast.

| # | Name | Contents | Done when |
|---|---|---|---|
| 0 | **Small fixes** | `asset_ids.py` reads the schema from C#. Unknown-chunk pass-through in `PersistenceSubSystem`. Round-trip determinism test. | A map carrying an unknown chunk keeps it through load and save. Official maps re-save canonically unchanged. |
| 1 | **Manifest and classes** | `maps.json` with Firststation and classic-ministation as `station`, `disposaltest` as `dev`, and `StationTemplates/ministation`, `Tilemaps/ministation` and `Tilemaps/teststation` as `retired` (their files deleted; `Tilemaps/` stops shipping). The packager ships by class. The picker and editor list group official and user maps, with dev maps behind **Show dev maps**. The default map, `BugReportSubSystem.ShippedMaps` and the release workflow's required-file asserts come from the manifest. Manifest tests. | Adding a map file without an entry fails CI. A fresh install lists exactly two official maps until **Show dev maps** is ticked. |
| 2 | **Ownership split and lineage** | `Maps/Official/` + `official.json` (revision history generated from git at release). Copy-on-write saves in player builds. `lineage` chunk. Labels and the "based on an older official version" badge. Updater migration rules and tests in both updaters. [creative-mode.md](../design/creative-mode.md) §9 gains the copy-on-write rule. | Editing Firststation in a release and updating twice leaves exactly one user copy, the new official map, and no "(local copy)" files. An untouched retired map disappears. A scratch map survives. |
| 3 | **Map diff, merge and PR check** | `Tools/maps/`: codec, keys, `mapdiff`, `mapmerge`, base inference, generated tables. `merge=ss3d-map` driver. PR sticky diff and stale-revert check. | Replaying `e3aaf812d`'s reconcile with the tool yields the same map, or lists its conflicts. Two feature branches that touch different rooms of Firststation merge with no hand edits. |
| 4 | **Submission pipeline** | `submit.py` (zip → base → merge → checks → branch and PR with changelog). Issue form. Plain-language bot reply ([Mapper's guide](#mappers-guide)) and the guide in `TESTERS.md`. Conflict list loadable as Map Check markers. A "new map" submission becomes a PR adding it as `dev`. | A mapper's exported zip from a week-old release becomes a mergeable PR with no maintainer edits when nobody touched the same cells. |
| 5 | **Mapper channel and automation** | Updater `nightly` channel (downgrade fix included). A workflow runs `submit.py` on a labelled issue. | A mapper on the nightly channel submits through an issue alone. |

### Phase 1 as built

- `MapManifest` (C#) and `Tools/maps/manifest.py` (Python) read the same `maps.json`. The release job ships maps through `manifest.py package`; `Tilemaps/` no longer ships, and the updater drops an untouched old copy because the new release lacks it.
- The validation rules are written twice, in `MapManifest.Problems` and `manifest.py problems`, because the release job has no Unity. Both tests check one shared fixture, `Tools/maps/testdata/bad_manifest.json`, against its exact list of messages, so a rule added on one side only fails the other side's test.
- Accepted until Phase 2: `MapManifest.ClassOf` matches by file name, so a tester who re-saves Firststation overwrites the shipped file and the picker still calls it official. **Del** on an official map asks no confirmation either. Phase 2's copy-on-write saves and user-only delete end both.
- The editor's Load list orders user maps quicksaves first, newest first; the lobby's map picker orders them A–Z. Kept on purpose: in the editor the latest quicksave is usually the map being worked on, while the lobby picks a map by name.
- The "every map file has an entry" check counts git-tracked files only, because a developer's own Editor saves sit untracked in the same folder until Phase 2 moves them. Without git, the EditMode test is ignored and the docs-check job's Python test still runs.
- The admin's map list now carries each map's class (`MapListing[]`), so the server-settings RPC changed: `Protocol-Bump: yes`.
- **Show dev maps** sits under the admin's map picker and above the editor's Load list. A selected dev map stays in the picker while the box is unticked.
- Every release ships a placeholder `StationTemplates/ministation.json` (`UPDATER_PLACEHOLDER` in `manifest.py`). The updaters in players' hands refuse a release without that file, and the installed updater is the one that runs, so retiring ministation would otherwise strand every install. The game lists no file holding the `ss3dPlaceholder` key (`MapManifest.IsPlaceholder`).
- `Tools/updater/e2e-windows.ps1` seeds its edited and custom maps from Firststation and classic-ministation, which every release since v0.25.2 ships (an older `-FromTag` lacks Firststation).

### Phase 2 as built

- **Map names are references** (`StationMaps`). A bare name or manifest `id` is the official map when one ships under it, else a user map; `user:<name>` is the user map that shares an official name. Settings, `-map=`, the editor's current map, autosaves and the admin's picker carry references, and only `StationMaps` turns one into a path. The picker's `MapListing.Name` is a reference and its `Label` carries "your copy", so the wire format is unchanged: no protocol bump.
- **Players never see the `user:` prefix.** Messages print a reference through `StationMaps.Describe` or `Title`, and the Save Name field (`MapEditorSaveName`) shows the plain name while keeping the reference.
- **Copy-on-write** is `StationMaps.SaveTarget`. `SaveStationTemplate` reports the reference it wrote (`savedAs`), the editor's current map follows it, Save & Export zips the copy, and the toast says "Saved your copy of "Firststation"". An official map can't be deleted or renamed from the game.
- **The Unity Editor's user folder is `Builds/Game/Data/UserMaps/`** (gitignored). Unlisted files already in `StationTemplates/` (Editor saves from before Phase 2, test fixtures that `validate.py` and `ScenarioFixture` drop there) still count as user maps and save in place, so nothing a developer has is moved.
- **Lineage** is the subsystem's own chunk, not a contributor: `UnreadChunks` never carries it, a load sets it (official: the file's sha256 from `official.json`, or hashed in the Editor; user: the file's chunk), New Map clears it, and only a save to a user map writes it.
- **The "older" badge** compares a copy's `baseSha256` with the installed official file. Labels read each user map's lineage once and cache it until the file changes.
- **`official.json`** is the manifest plus `sha256` and `revisions` per entry, retired maps included: every blob git has of the map's file (or `<id>.json` for a retired map) in `StationTemplates/` or `Tilemaps/`, merge results included. The release job checks out with `fetch-depth: 0` and `filter: blob:none` for it.
- **Updater rule, narrowed.** A file in `StationTemplates/` or `Tilemaps/` is dropped only when it is *named* like an official or retired map (a "(local copy N)" too) *and* byte-identical to a known revision. A hash match alone would also drop a copy a player renamed by hand, which the Windows end-to-end test seeds ("my custom map").
- **The first update to a Phase 2 release runs the installed, older updater.** Its rules already give the right result: untouched official files match its `.ss3d-release.json` defaults and go, edited ones are kept under their names because the new release ships no map under `StationTemplates/`, and `Maps/Official/` arrives with the game. The placeholder keeps it from refusing the release. The new rules apply from the next update.
- Smoke and load tests stage the repo's maps into the server's `Data/Maps/Official/`.

### Phase 3 as built

- **`Tools/maps/`**: `mapmodel.py` (codec and keys), `mapdiff.py` (changelog, `--at X,Z` layout), `mapmerge.py` (merge, `--take`, `--keep`, `--driver`, `--resolve`), `mapbase.py` (base by lineage, else inference) and `prcheck.py` (the PR check). Tests: `test_mapmerge.py`, run by the docs-check job.
- **Records merge field by field.** When both sides changed one area, spawn point, tile object or item, each top-level field takes the three-way rule, and a conflict names only the fields both changed (an area renamed on one side and given an ambience on the other merges). Same-id areas both sides added still conflict whole.
- **An item made furniture is one thing.** A side that removed an item and added a tile object of the same prefab within 3 m converted it (`ItemToFurnitureMigration`). If the other side moved, changed or removed that item, it is a conflict, not an item edit plus a new tile; otherwise the conversion just applies.
- **An empty string equals a missing field** (JsonUtility loads both as `""`), and a tile object or item with an id compares without its name.
- **Items pair** by prefab and nearest position within 3 m; past that a move is a removal and an addition.
- **`schema_fields.json`** names fields as `object.`, `chunk.`, `spawn.` and `setup.<key>`. A spawn point an older build saved without its beacon name takes the base's name, kind and key by cell.
- **The tables** come from `MapToolTables` (Systems assembly, editor-only, as `MapEditorCatalogGeneration`), which reads the tile assets and `SchemaHistory`, the generated table that replaced `PersistenceEnvelope`'s history comment. `MapToolTablesTests` fails when the committed files differ; the Python test also checks the layers against `TileLayer.cs` and the versions against `CurrentSchemaVersion`.
- **The driver** falls back to git's line merge for a file that isn't a station map (`maps.json`). Its report, `<map>.conflicts.txt`, is gitignored. Overlaps from the footprint pass are listed but have no `--take`: fix them in the editor.
- **The stale-copy check works by inference, not by the merge-base.** A PR that merged develop has a merge-base after develop's change, so "content develop added since the merge-base" can't see a pasted stale copy. `prcheck.py` finds the revision the PR's file is closest to (in the merge-base's history), and fails if the file undoes changes made between that revision and the merge-base. It prints the `mapmerge.py` command that merges the copy instead. A copy whose edits a later revision already contains is closest to that revision, so its removals show in the changelog but don't fail.
- **The PR check also merges** the PR's map with the target branch's current one, when both changed it, and says whether the driver would merge them cleanly. GitHub's conflict check can't.
- **Two workflows.** `map-diff.yml` runs on PRs that touch `StationTemplates/` with a read-only token and uploads the report; `map-diff-comment.yml` (`workflow_run`) posts it as one sticky comment, so fork PRs get it too. It isn't a required check: the paths filter would leave it pending on every other PR.
- **The conflict layout** is `mapdiff.layout`, a generic printer (walls, doors, windows, firelocks, furniture, floor) shown for base, ours and theirs side by side. The disposal generator's printer is tied to its own builder, so it isn't reused.
- **Done-when, checked:** the e3aaf812d replay infers 866b4c274 as the base of the owner's converted upload (`testdata/e3aaf812d-owner-copy.json.xz`) and merges it with the fire-safety commits cleanly into e3aaf812d's content. The feature-branch merges 87cc21297 and 7bcb2bf18, which touched different rooms of both stations, merge cleanly into what was committed. Both are tests that need the full history. Of the other hand merges of an official map, 0cd18df10, 6aa005bf8 and 29267457f also come out the same. 3f989b5af gives one conflict, the crate that branch deleted and develop converted, and f6eb9003d nine (areas both sides re-tagged, an item both turned). af0089768 and 4eb2a5b59 differ only where the merge commit itself moved items.

Phase 3 doesn't depend on Phase 2: it works on today's files, with inference as the base. If reconciling is the most painful problem, run it straight after Phase 1.

### Phase 4 as built

- **`Tools/maps/submit.py SOURCE`** takes an exported zip, a map `.json` or a Map submission issue number (the newest zip the issue's author attached, in the issue or a comment, and the map the form names). It writes the reply (`reply.md`), a maintainer's merge report (`report.txt`) and either the PR's files and description or the mapper's merged zip into a folder. `--publish` pushes `map-submission/<issue>`, opens or updates the PR and posts the reply. Without it nothing leaves the machine, so a maintainer can read the result first.
- **Which official map.** The copy's lineage wins; the form's choice and then the file name decide only when there is none. When the lineage overrules the form, the reply says so. A copy of a retired map must come as a new map.
- **The mapper is "theirs"**, merged onto `develop`'s map (`--onto`), and each spot both changed keeps `develop`'s version. A maintainer picks per spot with `--take c1=yours|current`, not the design's `ours|theirs`: the names say whose side it is.
- **Spots don't open a PR.** The reply lists each spot (room and cell, what it was before, yours, now, and the layout of both versions). It links a merged zip pushed to the submission branch as `map-submission/<name> merged.zip`: a raw link needs no login, and the API can't attach files to a comment. That map's lineage is `develop`'s file, so the next submission starts from there and merges cleanly. Its `map-conflicts` chunk lists the spots; no contributor reads it, so saves carry it (Phase 0), and Map Check shows each as a **Submission** warning with Locate (`SubmissionSpots`). The design's "problem markers" are these Map Check entries, not systems-view markers.
- **An official file never carries a lineage or a spot list.** `submit.py` drops both from what it commits, and `test_submit.py` checks every official map.
- **A new map** gets an id from its name (`Cargo Outpost` → `cargo-outpost.json`) and a `dev` entry after the last shipped map in `maps.json`. A name already taken, or an id that slugs to one, is refused.
- **Refused, in plain words:** not a zip, no map in it, more than one map, unreadable, empty, no changes, a newer schema than `develop`, an unknown map name. `test_submit.py` fails when a reply uses a Git word (base, ours, theirs, commit, branch, conflict...).
- **Objects the checkout doesn't know** (tile objects missing from `asset_layers.json`) are listed in the PR description, never refused: a stale table must not block a mapper.
- **The issue form** (`MapSubmission.yml`) lists the `station` and `dev` maps by name, then "A new map". `test_submit.py` fails when its options differ from `maps.json`, and `submit.py` reads its labels.
- **Inference now counts merge results** (`git log -m`). A release is cut from a merge commit, so its map is often a blob that only a merge produced. Before this, a week-old release's Firststation inferred the wrong revision and showed two phantom item removals.
- **Done-when, checked:** Firststation from `6aa005bf8` (2026-12-15) with a new 5×5 room, submitted onto this branch, merges cleanly. Its 300 upstream changes are kept, and the PR's file differs from the current map by exactly the room. Re-submitting a conflicted merged zip unchanged comes back clean.
- **Not done:** `--publish` hasn't run against GitHub (no branch pushed, no comment posted), and the `map-submission` label doesn't exist yet. Phase 5 runs `submit.py` from a workflow.

### Branch and PRs

All phases stack on `docs/map-lifecycle`; no branch per phase. The work ships as three PRs, cut where the risk changes:

| PR | Phases | Why this cut |
|---|---|---|
| 1 | 0 + 1 | Low risk, and every later phase builds on the manifest. Lands fast. |
| 2 | 2 | The only phase that can delete a player's files (updater migration). It gets a focused review and a playtest before it ships. |
| 3 | 3 + 4 + 5 | Python tooling, CI and the submission pipeline, which build on each other. |

One PR for everything would be too large to review and would hold the fast fixes behind the updater work. While a PR is open, the next phase's commits stay local (a push to the branch joins the open PR). After it merges, rebase the branch onto `develop` and carry on. If Phase 3 is wanted before Phase 2, build it straight after Phase 1 and ship it as the second PR.

## Deferred

- **In-game rebase.** This would update a user copy onto the newer official map inside the editor. It needs the merge engine in C#. It is worth building only once several mappers work concurrently; until then the pipeline merges in CI.
- **In-game "Submit map".** It needs accounts or tokens. The issue form covers it.
- **Map pools, weights and polls** ([round-config.md](../design/round-config.md) §7). The manifest's `station` class is the natural input, but the pools stay in round config.
- **Per-instance ids for items and markers.** Rounded-position keys suffice at today's counts (149 items on Firststation). Revisit if merges report false item conflicts.
- **A line-oriented map format.** Indented JSON with one object per line would make git's own merge usable. But the double-encoded payloads would still defeat it, and every older build would need to read the new form. The semantic driver gives the same result without a format change.

## Risks

- **Pre-Phase-0 builds drop the lineage chunk.** Inference covers them. Lineage only becomes reliable one stable release after Phase 2.
- **Fuzzy item matching** can report a moved item as removed and re-added. That is harmless: it is never a silent loss, and the diff shows both.
- **Two official folders confuse contributors in the Editor.** The Editor keeps one official folder (the repo one), and user saves go to the gitignored folder with a toast naming the path.
- **The updater migration deletes files.** It deletes only exact-hash official revisions. Both updaters' tests cover a no-manifest install, a nightly install and a hand-edited map, and the existing single backup remains.

## Owner decisions (2026-12-19)

1. **Dev maps ship in every release, hidden behind a Show dev maps toggle** ([Map classes](#map-classes-and-the-manifest)).
2. **Firststation and classic-ministation are the only official playable maps.** `StationTemplates/ministation` and both legacy `Tilemaps/` maps retire in Phase 1.
3. **Submissions go through a GitHub issue form with the exported zip,** on condition that the process is clear enough to explain in a few steps ([Mapper's guide](#mappers-guide)).
4. **No per-map ownership.** No `CODEOWNERS` on map files; programmers keep editing official maps through ordinary PRs, and the merge tooling reconciles their edits with the mapper's.
