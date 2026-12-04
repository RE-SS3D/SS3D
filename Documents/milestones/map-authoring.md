> Goal: A tester downloads a release, authors a map in a locally hosted build, playtests it in the same session, and hands it over; adopted maps ship in every release
> Status: in-progress
> Depends on: [test-server.md](test-server.md) T1 only (loadable build); can feed [mvp1-nuke-ops.md](mvp1-nuke-ops.md) M0 (a tester-built station may replace or join the in-house test station)
> Current focus: A6 — testers are building Nuke Ops maps; triage their reports and adopt a station that passes. A6 is off MVP1's critical path
> Roadmap: Map authoring — Build your own station in a release build and hand it in
> Pillars: enabler for [mvp1-nuke-ops.md](mvp1-nuke-ops.md) (station maps); pillar 5 for the testers who build

# Map authoring — tester-built maps

> **Expect a flood of gaps.** Map authoring in a player build is largely untested. A2.5 and A6 exist to surface bugs and missing pieces; triage them into new slices or **Explicitly deferred** as they arrive. A long open-issue list during A2.5/A6 is the gate working, not slipping.

## Playable definition

An **authoring** gate, separate from the operational [test-server.md](test-server.md) track and the gameplay [mvp1-nuke-ops.md](mvp1-nuke-ops.md) gate. Done when someone outside the project can:

- Download a release zip, run `Game\SS3D.exe`, choose **Play locally**, and open the Map Editor with no config editing (the local host is ServerOwner automatically)
- Author a map that expresses everything a Nuke Ops station needs: structure, furniture, items, pipes and cables; job + antag spawns; APCs and lights; **room name, department and access** (a vault is a Command room); nuke and disk placement. Air at round start comes free (every floor tile seeds station O₂/N₂, no-floor tiles are vacuum)
- Save, select the map, Start a round on it, play it alone or with LAN friends, Stop, and keep editing — without restarting the game and without silently losing edits or saving battle damage into the template
- Be told **before** a round starts when the map can't host it (missing required spawns, missing nuke/disk under Nuke Ops), and warned on save about softer problems
- Find the map file, hand it to devs or other testers, and file a usable bug report (logs + map `.json`)
- Load a map saved on an older release and be told what was dropped, never lose objects silently

**Done when** a tester with no involvement in the project builds a Nuke Ops station from a release zip using only `TESTERS.md`, it passes the validator, a round starts on it, and it is adopted into the release with no blocker-severity issues open (A6). MVP1 doesn't wait for this: M0 builds its test station in-house, and an adopted tester station may replace or join it.

Uses the **admin Map Editor on a local host session** ([creative-mode.md](../design/creative-mode.md) §1, §2); a Builder gamemode is a later pass (§15). Maps are the same station templates every round loads (§9), with areas painted in the editor (§7).

## Dependency tree

Edges mean "needs." Leaves cite design / system maps / efforts — not full HOW.

```mermaid
flowchart TB
  close[Tester_builds_NukeOps_station]
  build[Loadable_local_build]
  loopback[Host_loopback_recut]
  pack[CI_packages_StationTemplates]
  editor[Admin_Map_Editor_in_build]
  express[Map_expresses_NukeOps_station]
  area[Area_tool_name_dept_access]
  dogfood[Internal_dogfood_pass]
  validate[Map_validator]
  loop[Edit_playtest_edit_loop]
  port[Portability_and_bug_intake]
  compat[Load_loss_summary]

  close --> build
  close --> express
  close --> validate
  close --> loop
  close --> port
  close --> dogfood
  build --> loopback
  build --> pack
  express --> editor
  express --> area
  dogfood --> area
  dogfood --> build
  port --> compat
  port --> pack
```

- **Admin Map Editor in a build (shipped foundation)** — `MapEditorSubSystem`, admin-gated via `AdminMapEditorAuthorizer`; templates save to `Data/StationTemplates/<name>.json` next to the binary; Start restores the selected template ([tile](../architecture/systems/tile.md); [map-editor-creative-hooks](../architecture/systems/map-editor-creative-hooks.md); [rounds-lobby](../architecture/systems/rounds-lobby.md); [persistence](../architecture/systems/persistence.md)). Spawn point authoring (Scripts → Spawn Points) shipped ([2026-07_spawn-point-authoring.md](../archive/architecture/2026-07_spawn-point-authoring.md)). Air at start: `AtmosSimulation.InitCell` ([atmospherics](../architecture/systems/atmospherics.md)).
- **Loadable local build (shipped)** — shared with [test-server.md](test-server.md) T1. `develop-release.yml` packages `Data/Tilemaps/` and `Data/StationTemplates/` into Windows and Linux zips, requiring the default `ministation.json`; the owner loaded and hosted it from stable v0.3.x releases ([2026-07_ci-develop-release-pipeline.md](../architecture/2026-07_ci-develop-release-pipeline.md)).
- **Area tool** — `MapEditorTool.Area` now selects or creates rooms and exposes name, department and access fields (manually accepted in the editor and dogfooded in a release build, A2.5) ([map-editor-creative-hooks](../architecture/systems/map-editor-creative-hooks.md)). `AreaSubSystem.RenameArea` / `SetParentTag` / `SetDefaultRequiredAccess` are called by the admin-checked editor path and persist through the existing area contributor; default access derives from the department tag (`AreaAccessDefaults`) ([area](../architecture/systems/area.md); [id-access](../architecture/systems/id-access.md)). Paint/erase line and rectangle strokes and APC-less room creation are implemented with undo; authored boundaries persist across loads and APC/geometry changes ([area-authoring](../architecture/systems/area-authoring.md)). The owner manually accepted the room authoring flow in the editor and dogfooded it in a release build (A2.5). An area is not a single placed object, so this stays within [creative-mode.md](../design/creative-mode.md) §3 (areas are set by editor fields). `AirLockAccessGate` uses room access first; legacy civilian/security prefab masks are fallbacks only outside assigned rooms. Per-door authoring remains deferred.
- **Map validator (shipped)** — warnings on save and a complete blocking list before countdown for the selected gamemode; in every release since v0.1.0 and used in the owner's release-build dogfood. Includes every offered job marker and nuclear operative/device/disk requirements, including Secret’s current nuclear mapping ([creative-mode.md](../design/creative-mode.md) §8: no silent failure reaches a round).
- **Edit loop** — editing happens in an Ongoing round. Admin Stop prompts **Save and stop / Discard / Cancel** when edits are unsaved; another round end writes a separate `<map>-autosave` template before station unload. Start restores the selected template from disk. Saving in-round captures the current station state; the original is protected on other round ends by using a separate autosave ([rounds-lobby](../architecture/systems/rounds-lobby.md); `MapEditorStopFlow.cs`).
- **Portability + bug intake (shipped)** — one `.json` per map. **Save & Export** zips it into `Data/Exports/` and opens that folder; zips stay under Discord's upload limit even for MetaStation (~12 MB as JSON). **Open Maps Folder** (Load popover) opens `StationTemplates/`, where a dropped `.zip` or `.json` imports ([map-editor-creative-hooks](../architecture/systems/map-editor-creative-hooks.md)). `Builds/TESTERS.md` ships in the zips; `.github/ISSUE_TEMPLATE/MapBug.yml` applies the `map-authoring` label. Adoption checklist: validator clean, loads on the current schema, committed to `Builds/Game/Data/StationTemplates/`. **In-game bug report:** built. F8 opens the bug report dialog; in a local session it saves a bundle to `Data/Exports/` (report, logs, screenshot, optional current map with unsaved edits) and offers a pre-filled GitHub issue ([sandbox-server.md](../design/sandbox-server.md) §7; [ui-shell](../architecture/systems/ui-shell.md)). Used successfully in the owner's release-build dogfood.
- **Load-loss summary (shipped)** — editor Load toasts the unknown objects it skipped (`TileMap.LastLoadSkipped`) ([tile](../architecture/systems/tile.md)). Round-start loads still only log. Schema migrations follow [2026-10_game-versioning.md](../architecture/2026-10_game-versioning.md).
- **Release updates** — Windows downloads include `Update_SS3D.bat`; Linux client downloads include `update_ss3d.sh` (Python 3). Stable numbered releases only, after owner promotion from prerelease. Both preserve local data and keep a runnable previous installation. `updater-e2e.yml` updates a real Windows install from the previous stable release and launches both the updated game and the rollback backup; Linux is covered by fixture tests. The main menu's **Update and restart** has not yet run on a packaged build: v0.5.0 is the first release with it, so the first check is updating it to the next stable release ([Windows updater](../architecture/2026-07_ci-develop-release-pipeline.md#windows-release-updates); [Linux updater](../architecture/2026-07_ci-develop-release-pipeline.md#linux-client-release-updates)).

## Slices

| Id | Name | Status | Links | Player view |
|----|------|--------|-------|-------------|
| A0 | Admin Map Editor in a local host build; structure, spawns, air at start | shipped | [tile](../architecture/systems/tile.md); [map-editor-creative-hooks](../architecture/systems/map-editor-creative-hooks.md); [atmospherics](../architecture/systems/atmospherics.md) | The in-game Map Editor works in a local build: walls, floors, spawns, air |
| A1 | Loadable local build: host loopback re-cut (shared with test-server T1) + CI packages `Data/StationTemplates/` | shipped — owner-verified on stable v0.3.x releases (host loads the packaged station templates) | [2026-07_ci-develop-release-pipeline.md](../architecture/2026-07_ci-develop-release-pipeline.md); [networking-session](../architecture/systems/networking-session.md); [test-server.md](test-server.md) T1 | The downloaded build loads, including the station templates |
| A2 | Area tool: room name, department tag, access override | shipped — painting, metadata, undo/redo, persistence and APC-facing membership; owner manually accepted in the editor | [area](../architecture/systems/area.md); [id-access](../architecture/systems/id-access.md); [map-editor-creative-hooks](../architecture/systems/map-editor-creative-hooks.md) | Paint rooms, name them, choose their department and control door access |
| A2.5 | Internal dogfood: a dev builds the Nuke Ops station in a release build before testers do; triage gaps into slices / deferred | shipped — owner dogfooded the map editor and other in-game systems in a release build (2026-11) and filed a report through the F8 dialog | this doc; [mvp1-nuke-ops.md](mvp1-nuke-ops.md) M0 | A developer builds the Nuke Ops station first and fixes what breaks |
| A3 | Map validator: warn on save, block Start on hard failures | shipped — shared validator, save report and pre-countdown gate; shipped maps carry the required markers; in releases since v0.1.0 and used in the owner's release-build dogfood | [creative-mode.md](../design/creative-mode.md) §8; [rounds-lobby](../architecture/systems/rounds-lobby.md); [gamemodes-roles-traits](../architecture/systems/gamemodes-roles-traits.md) | The editor warns you about broken maps before you start a round |
| A4 | Edit loop: map edits happen in-round; unsaved-changes prompt on admin Stop, autosave to `<map>-autosave` on any other round end | shipped — lifecycle pilot covers prompt, Cancel, Discard, Save and stop and autosave | [rounds-lobby](../architecture/systems/rounds-lobby.md); [tile](../architecture/systems/tile.md) | Switching between editing and playing doesn't lose your work |
| A5 | Portability + intake: Open maps folder, load-loss summary, `TESTERS.md` in the zip, bug label, adoption checklist | shipped — Save & Export (zip), zip import, Open Maps Folder, load-loss toast and the Map editor bug form in releases since v0.2.0; `TESTERS.md` ships in both v0.5.0 client zips, updated for the main menu | [persistence](../architecture/systems/persistence.md); [map-editor-creative-hooks](../architecture/systems/map-editor-creative-hooks.md); [2026-10_game-versioning.md](../architecture/2026-10_game-versioning.md) | Easy to find, share and hand in your map files, with a testers' guide in the download |
| A6 | Close: a tester builds the Nuke Ops station from a zip using only `TESTERS.md`; adopted into the release, where it may replace or join M0's in-house station. Done = no blocker-severity issues open, not zero bugs | partial — testers are building Nuke Ops maps (2026-11-16); none adopted yet | depends A1–A5; [mvp1-nuke-ops.md](mvp1-nuke-ops.md) M0 | A tester builds a Nuke Ops station from the download using only the guide, and it ships with the game |
| A7 | Windows/Linux client stable-release updaters with preserved local data and rollback | shipped — real-Windows end-to-end check (`updater-e2e.yml`) updates the previous stable release and launches the updated game and the rollback backup; Linux covered by fixture tests (best-effort); in-menu **Update and restart** gets its first packaged check on the release after v0.5.0 | [CI release pipeline](../architecture/2026-07_ci-develop-release-pipeline.md#windows-release-updates) | Close the game and run Update_SS3D.bat (Windows) or ./update_ss3d.sh (Linux) to get the latest stable release without losing maps; the previous build stays available |
| A8 | Palette layout: tabs and sub-tabs per creative-mode §2, palette-wide search, headings | shipped — tabs by placement, palette-wide search, folder headings, Layers groups, saves by prefab id and variant slots; owner hand-checked every step | [map-editor-palette-layout](../archive/architecture/2026-11_map-editor-palette-layout.md); [tile](../architecture/systems/tile.md) | Every object in the editor's palette sits in a tab named for where it goes, and search finds anything from any tab (objects are filed under their new tabs, search finds them from any tab, Furniture and Machines are split under headings, and an object's variants share one slot that V cycles) |
| A9 | Object setup persistence: saved maps keep each object's setup (device settings, locks, container contents), with undo and Dropper copy | shipped in [#277](https://github.com/henkhooft/SS3D/pull/277), owner hand-tested 2026-11-16 — device settings, then contents | [2026-11_object-setup-persistence](../architecture/2026-11_object-setup-persistence.md); [persistence](../architecture/systems/persistence.md); [map-editor-creative-hooks](../architecture/systems/map-editor-creative-hooks.md) | A valve you open, a locker you lock or fill in the editor stays that way when the map is saved and loaded |
| A10 | Systems views: Atmos and Power views in the Map Editor that colour each network, trace one with live numbers and mark problems that Map Check also reports | shipped — both views with x-ray dimming, legend, device badges and hover; Select traces a network with a live panel, also on a remote client; Power tints rooms by their APC's circuit and dots every consumer; problem markers shared with Map Check; admin pause and step; Room air | [map-editor-systems-views](../architecture/systems/map-editor-systems-views.md); [archived effort](../archive/architecture/2026-11_map-editor-systems-views.md); [creative-mode.md](../design/creative-mode.md) §4 | Turn on the Atmos or Power view to see what every pipe and cable is connected to, click one to follow it with live numbers, and see what won't work before a round shows you: a red marker sits on each clear mistake, worded as Map Check words it. The Power view tints each room by the circuit that feeds it and shows which machines have power; Room air shows rooms filling, and an admin can pause and step the station to watch it tick by tick |
| A11 | Build-mode conveniences: auto subfloor, paint-over, doors into walls, wall mounts and doors that face the right way, right-click cancel, drag size readout, Room tool | partial — built 2026-11-18 (compiles; EditMode tests written but not yet run; not yet hand-tested in the editor) | [tile](../architecture/systems/tile.md) (Build-mode conveniences); [creative-mode.md](../design/creative-mode.md) §2, §5 | Building feels like a house builder: floors and walls bring their own subfloor, doors drop into walls, and a Room tool draws a walled, floored room in one drag (built, waiting for its first hand test) |
| A12 | Floor paint: colour each square of a floor tile in department colours, saved with the map | partial — built 2026-11-18 (compiles; EditMode tests written but not yet run; not yet hand-tested in the editor) | [tile](../architecture/systems/tile.md) (Floor paint); [rendering](../architecture/systems/rendering.md) | Paint department colours onto the floor square by square, the way a station marks its departments (built, waiting for its first hand test) |
| A13 | Room light profiles: a room's fixtures light by its department (warm, neutral, cold, fluorescent green, sodium), with a per-room Lighting override on the room form; maintenance gets a sodium look | pending — planned, unscheduled; gate placement is the owner's | [plan](../plans/room-light-profiles.plan.md); [area](../architecture/systems/area.md); [rendering-lighting.md](../design/rendering-lighting.md) §6 | Tag a room's department and its lights pick the right colour on their own: sodium-orange maintenance, a warm bar, a cold medbay. Set a different Lighting on any room that should differ |

Order: A1 → A2 → A2.5 → A3, A4, A5, A7 in parallel → A6. A8 is independent of A6 but lands before it if possible (testers read the palette). A9 is independent of A6 but lands before it if possible (testers set up lockers and valves). A10 is independent of A6 but lands before it if possible (testers route pipes and cables).

## Explicitly deferred

- Builder gamemode with a single Builder role ([creative-mode.md](../design/creative-mode.md) §15).
- Per-door access override, and doing it through a diegetic airlock-electronics interface rather than an editor field ([creative-mode.md](../design/creative-mode.md) §3).
- Uploading maps to the test server (needs accounts; [test-server.md](test-server.md) defers them).
- Native Export/Import file dialogs (Unity players have none; would need a plugin).
- In-game authoring help / tutorial.
- Linux tester builds beyond best-effort; Windows is the required platform.
- Nuke / disk / vault **behaviour** — stays MVP1 M0/M3; this gate only makes them placeable and configurable.
- A disposals view beside Atmos and Power ([creative-mode.md](../design/creative-mode.md) §15); the extension recipe is in [map-editor-systems-views](../architecture/systems/map-editor-systems-views.md) **Extension points**.
- The systems views outside the editor (an admin toggle in normal rounds) and in-world scanners: design work in [atmospherics.md](../design/atmospherics.md) and [electricity.md](../design/electricity.md) first.

## Maintenance

When child work ships, run `update-system-docs`: bump slice status + header `Current focus`, refresh [INDEX.md](INDEX.md). Keep A1 in sync with [test-server.md](test-server.md) T1. When A6 adopts a station, update MVP1 M0's map leaf. Until then this gate is in maintenance: tester reports become GitHub Issues, and new `A*` slices only when a report shows a missing capability. Gaps found during A2.5/A6 become new `A*` slices or deferred entries here; silent-failure bugs go into the owning system map's **Pitfalls**.
