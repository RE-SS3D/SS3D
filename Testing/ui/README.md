# Unity MCP and lobby pilot

Pinned integration: CoplayDev Unity MCP 10.3.0, commit
`aa5fc638d623f56178d50329d9ad8c541a57fe66`, on Unity `6000.3.28f1`.
The Unity package is pinned in `Packages/manifest.json`; the Python environment is
local/ignored under `artifacts/unity-mcp/venv`. `requirements-mcp.txt` records the
tested Python 3.14 environment. No server or tooling is added to release builds by
the SS3D editor assembly.

## Run

From the repository root, start these long-lived processes separately:

```bash
Testing/ui/start-mcp.sh
Testing/ui/open-unity.sh
```

The first script installs the server if missing, then serves MCP on loopback
`http://127.0.0.1:8080/mcp` (override with `SS3D_MCP_URL`, e.g. `http://127.0.0.1:8095`, in the environment of all three: start-mcp.sh, open-unity.sh and the drivers). The second uses the exact project editor version and
connects the bridge. Set `SS3D_UNITY_EDITOR` if Unity is installed elsewhere. A
valid Unity license and graphical desktop are required. Do not launch a second
editor against an already-open checkout; use **SS3D → Testing → Connect Unity MCP**
in the existing editor instead. Script recompilation reconnects automatically
when launched with `open-unity.sh`.

Codex registration (once per machine):

```bash
codex mcp add ss3d-unity --url http://127.0.0.1:8080/mcp
```

A newly registered server may need a new Codex session to appear as native tools.
The checked-in driver uses standard MCP immediately, including in an older chat:

```bash
artifacts/unity-mcp/venv/bin/python Testing/ui/lobby-pilot.py
```

It checks the selected editor's project path, invokes **SS3D → Testing → Run Lobby
UI Pilot**, waits for a completed report, and returns nonzero on failure/timeout.
Native MCP clients can call `execute_menu_item` with that same menu path. Inspect
`mcpforunity://editor/state` after `refresh_unity` before starting a run.

## Validation loop (agents: start here)

One command validates work in the open editor, unattended:

```bash
Testing/ui/validate.sh            # default: preflight, compile, EditMode
Testing/ui/validate.sh --steps compile,editmode,visual   # any subset, in order
Testing/ui/validate.sh --steps compile,editmode,scenarios:<category>   # PlayMode tests in one NUnit category
Testing/ui/validate.sh --steps compile,editmode,scenarios:Medical   # e.g. the medical scenarios; scenarios:Scenarios runs them all
Testing/ui/validate.sh --steps mppm:late-join   # multiplayer scenario in Multiplayer Play Mode (no build needed)
Testing/ui/validate.sh --steps mppm:reconnect
Testing/ui/validate.sh --steps mppm:breach   # breach wind on a remote owner: pushed body and streaks
Testing/ui/validate.sh --steps mppm:blast   # blast on a remote owner: shoved upright, then floored and thrown
Testing/ui/validate.sh --steps mppm:action-line   # a target-only action line (examine cue) reaches a remote owner and is formatted there
Testing/ui/validate.sh --steps mppm:open-storage   # a remote client opens its worn backpack through the server (HUD open button path)
Testing/ui/validate.sh --steps mppm:pinpointer   # a remote client holding the disk pinpointer gets its bearing and band, then the stop when it leaves the hand
Testing/ui/validate.sh --steps mppm:canister     # a remote client sees a shot plasma canister's three holes leak with a hiss and a jet each; rejoining after the host bursts it, it sees it burst, empty and silent
Testing/ui/validate.sh --steps mppm:firelock     # a remote client sees a pulled fire alarm ring, a beacon turn, the lights drop and a firelock shut, then all go back on the reset; rejoining while plasma holds one shut, it sees it shut
Testing/ui/validate.sh --steps mppm:drag-furniture   # a remote client sees a canister and an office chair dragged on the server move along and rest where the server's copies do
Testing/ui/validate.sh --steps mppm:bolt-furniture   # a vending machine is unbolted, dragged and bolted down on the server; a remote client's own map moves it to the new tile, and has it there after rejoining
Testing/ui/validate.sh --steps mppm:locker       # a remote client takes each item of an open locker where its own heap shows it, sees a push shut the door and a drag spill the items; the host checks the map keeps what fell out
Testing/ui/validate.sh --steps mppm:extinguisher   # a remote client takes the extinguisher out of a wall cabinet, takes its safety off and sprays a hot tile; the server cools it
Testing/ui/validate.sh --steps mppm:typing-dots  # a remote client sees the host's typing dots (typing, radio, paused) give way to the line, sees them again when it joins mid-line, and leaves none behind when it drops out while writing
Testing/ui/validate.sh --steps mppm:head-look    # a player looks round with the right button held: the other sees the head, then the body, follow the cursor and come back, and a kneeling body stay on its work; once with each looking
Testing/ui/validate.sh --steps mppm:room-light   # a host room Lighting edit relights a remote client live, a rejoining client sees an edit made while away, undo restores it
Testing/ui/validate.sh --steps mppm:ghost-jump   # a remote client dies, asks for the ghost jump list three times, jumps to the host's body and holds there 2 s on its own screen and the server; the living host never gets a list
Testing/ui/validate.sh --steps mppm:bloodloss   # the host drains a remote player's blood to 0.5: it can't sprint and is capped at 0.85, then sprints again at 1
Testing/ui/validate.sh --steps mppm:oneshots     # a remote client's Animator plays a run of server one-shots (flinch, stagger, flinch) each as sent, in order
Testing/ui/validate.sh --steps mppm:ragdoll-observer   # one client's body collapses; the server, a second client and the owner check its hips fall smoothly, not in jumps, and still see its next fall after the owner reconnects
Testing/ui/validate.sh --steps mppm:running-fall       # a client running at 75 ms each way is collapsed by the server; reports how far its root falls back when held down (fails past 2 m)
Testing/ui/validate.sh --steps mppm:body-timeline      # one client walks; the server and a second client measure its aim, gait, one-shot and collapse against its root
Testing/ui/validate.sh --steps mppm:late-join-poses    # the host kneels, then lies Downed, while a client is away; the rejoined client sees each pose
Testing/ui/validate.sh --steps mppm:server-walking     # a client at 150 ms walks a path; the server checks its copy follows and rests where the owner did, that a 1.5 m root cheat is taken (P4.0) or held back (P4.2 on), and that a running client's pickup at the edge of reach is granted (P4.8)
Testing/ui/validate.sh --steps mppm:airlock-approach   # a client at 150 ms runs at a closed airlock: the door opens on its screen before it reaches the leaves (AirlockApproachLead); a second run with the lead off must bump them
Testing/ui/validate.sh --steps mppm:soot   # the host chars the floor round a remote client and soots its clothes: the client draws both, live and again after reconnecting
Testing/ui/validate.sh --steps mppm:gib   # the host gibs a dummy beside a remote client: the client draws the floor blood, live and again after reconnecting, then sees a breach's wind drive it away
Testing/ui/validate.sh --steps mppm:systems-view   # a remote client in the map editor gets the Atmos view, traces a valve and sees its pressures meet once it opens; it is refused the pause, and sees the host admin's pause, steps and resume in its trace
Testing/ui/validate.sh --steps mppm:breach-budget   # atmos tick cost and traffic during a hull breach with loose items, logged as [atmos-budget]
Testing/ui/compile.sh             # = --steps compile
Testing/ui/validate.sh --nightly  # owner only: + PlayMode, client+server build if stale, multiplayer smoke
Testing/ui/validate.sh --weekly   # owner only: compile, visual, lifecycle, build, remote pilots
Testing/ui/validate.sh --steps compile,sandbox   # sandbox pilot on demand (not in --weekly)
Testing/ui/validate.sh --steps compile,round-reset # focused host atmos + decal reset regression
Testing/ui/validate.sh --steps compile,interaction-overlay # scaled CPR overlay visuals
```

`mppm:<scenario>` needs the `com.unity.multiplayer.playmode` package and MPPM enabled in the
editor (Window > Multiplayer Play Mode), with this project the only open SS3D editor. The step
starts from stopped clones and launches Player 2 itself (~30–60 s warm), then runs the scenario in
Play Mode and parks all players again. The clone's `PlayerState` can read `Launching` long after it
is up; the driver uses the clone process and its `Editor.log` instead, and keeps a copy of each
player's log in the run folder (`mppm-<scenario>-<player>-Editor.log`), since the next run overwrites
the clone's. A scripted player with no saved character wears `AutomationCharacter.Styled` (hair, beard,
eyebrows), so bodies carry style meshes as real players' do. `/tmp` style details and the
scene-order pitfall are in
[networking-session-testing](../../Documents/architecture/systems/networking-session-testing.md#pitfalls).

Scenario categories (`scenarios:<category>`): `Medical`, `Atmos`, `Access`, `Environment`,
`Respawn`, `Speech`, `MapEditor`; `Scenarios` runs them all. They replaced four lifecycle pilot steps, which
`validate.sh` now refuses with the new name: `ragdoll-space` and `critical-reclaim` →
`scenarios:Environment`, `respawn-cleanup` → `scenarios:Respawn`, `critical-speech` →
`scenarios:Speech`.

Run it outside the agent's Bash sandbox (the dialog watchdog needs X11). It prints one `ok` line per
passed step and stops at the first failure, printing that step's details and report path. It lists
screenshots only when the `visual` step ran. Every run writes `artifacts/ui/validate-<UTC>/summary.md`
with the full table. Exit status is nonzero on any failure. Rough warm timings on the self-hosted runner: EditMode
~40 s, PlayMode ~6.5 min, visual ~2.5 min (lobby ~70 s, map editor systems ~80 s), lifecycle ~85 s, build ~30 s, remote ~50 s, smoke
~9 min; the sandbox pilot is ~4.5 min on demand. Agents run targeted steps, never `--nightly` or `--weekly` unless the owner
asks; see [2026-11_testing-philosophy.md](../../Documents/architecture/2026-11_testing-philosophy.md).

### Windows

Run the same commands from Git Bash, the shell Claude Code uses on Windows (`Tools/platform.sh` picks the
venv's `Scripts/` folder, the Hub path under `C:\Program Files\Unity\Hub` and a real Python 3.10+, not the
Store's `python3` stub). `start-mcp.sh` builds the venv on first use; it needs `git` for the MCP server
package. Open the editor with `open-unity.sh`, or open it from the Hub and pick **SS3D → Testing → Connect
Unity MCP**; validate then reads the Hub's `%LOCALAPPDATA%\Unity\Editor\Editor.log`.

- Every step runs except `build`, `remote` and `smoke` (and so `--nightly` and `--weekly`): they need the
  Linux players, and validate refuses them. Check a remote client with `mppm:<scenario>`.
- The dialog watchdog lists the editor's other windows by title, without a capture.
- With the editor closed, `Tools/run_editmode_tests.sh` and `Tools/run_playmode_tests.sh` run batchmode
  (EditMode with graphics, PlayMode against Win64) and accept `--filter`.
- A script that stops at `$'\r': command not found` was checked out with CRLF before `.gitattributes` kept
  `*.sh` at LF. Check them out again: `git ls-files -z '*.sh' | xargs -0 rm -- && git checkout -- '*.sh'`.

Both run unattended on the self-hosted runner. The nightly (`multiplayer-smoke-test.yml`) runs PlayMode in a
batchmode editor (`Tools/run_playmode_tests.sh`, ~4–5 min) instead of through MCP, then builds and
runs the smoke set. The weekly (`weekly-graphical.yml`, Sunday) opens an editor on the runner's
checkout with `Tools/ci/editor_session.sh` (MCP on :8097) and runs `--weekly`; it refuses to start
while another editor is open, so `ss3d-dev stop` when you're done. A red run opens or updates a
`nightly-failure` / `weekly-failure` issue that the next green run closes.

| Step | What it checks |
|------|----------------|
| preflight | `AutomationPreflight.Check()`: no dirty open scene, no leaked runtime root objects (`Chunk [`, `CharacterPreviewDummy`, `CharacterPreviewStaging`). Never saves or discards. |
| compile | Refreshes, requests compilation, waits for `artifacts/ui/compile-result.json` (written by `AutomationCompileReport` from `CompilationPipeline`) newer than the request. Lists every compiler and analyzer error (`CS*`, `COIMBRA*`, `RCS*`) with file:line, plus `scriptCompilationFailed`. |
| editmode | All EditMode tests via MCP `run_tests`; `editmode.json` in the validate folder. Then waits for the Test Runner to restore the scene setup and fails if tests left a dirty/polluted scene. |
| playmode | `--nightly`. All PlayMode tests via MCP `run_tests`; failures are checked against `playmode-known-issues.txt` (see [PlayMode step](#playmode-step)). Same scene-restore check as editmode. |
| scenarios:&lt;category&gt; | The PlayMode tests in one NUnit category (MCP `run_tests` `category_names`), checked like `playmode`; `scenarios-<category>.json`. Fails if the category has no tests. |
| mppm:&lt;scenario&gt; | `late-join` or `reconnect` in Multiplayer Play Mode: MPPM tags the main editor with the host script and Player 2 with the client script, launches the clone, enters Play Mode, and waits for both players' `Temp/mppm-automation/*.json`. The host writes a `host-ready` marker once Game is loaded and the clone waits for it before connecting. Fails on anything but `ScriptComplete` or on any logged error (the smoke log gate). On demand only; the built `smoke` step stays the nightly gate. |
| visual / lifecycle | The pilots below; `visual` runs the lobby UI pilot, then the [Map Editor systems pilot](#map-editor-systems-pilot). Each refuses on a failed preflight (a failed `status.json` at once) and, after Play exits and 3 s of settling, re-runs the check as a postcondition: a leaked `Chunk [` fails the report (`postconditions` field). Reports pass through `verifying` before `passed`/`failed`. |
| build | Client and dedicated server, each skipped when its `Builds/{Game,GameServer}/ss3d-build-hash.txt` matches `python3 Testing/ui/source_hash.py`. Otherwise `AutomationBuild.BuildClient()` / `BuildServer()`: preflight, then the build on the next editor tick; the driver waits on `artifacts/ui/{client,server}-build-result.json` (`status`, `seconds`, `error`, `sourceHash`), since a build blocks the main thread and MCP. The server build restores the editor's standalone subtarget afterwards, so the editor never stays on UNITY_SERVER. Cold server build ~6.5 min on the self-hosted runner. |
| sandbox | On demand (`--steps sandbox`), not in `--weekly`: the reset loop is the nightly `sandbox-reset` smoke scenario, so the weekly only needs the graphical pilots. The pilot below (~4.5 min). |
| remote | The remote client pilot. Run directly with a stale build, it refuses with both hashes. |
| smoke | `--nightly`. `Testing/multiplayer/run_smoketest.sh` for each scenario in `Testing/multiplayer/smoke-set.txt` (late-join, reconnect, observer-sync, sandbox-reset, nukeops-round), the same set as `multiplayer-smoke-test.yml`. It runs a real headless dedicated server and clients from the current builds (refuses if either is stale). One log per scenario, `smoke-<scenario>.log` in the validate folder, which names the preserved `Testing/multiplayer/.runs/` directory. Runs every scenario, then fails if any failed. ~9 min on the self-hosted runner before `nukeops-round` (~3.5 min) was added. |

Each step has an expected duration and a timeout. Past the expected duration,
`Testing/ui/watch-dialogs.sh` runs every 30 s; a modal dialog fails the step at once. On
timeout the watchdog output and the last 40 `editor.log` lines are printed.

`watch-dialogs.sh` lists the editor's X11 windows (`wmctrl -l -p`), ignores the main window and
progress windows (`Compiling…`, `Building…`, `Hold on`, and the bare title `Unity`), and saves
any other window to `artifacts/ui/dialogs/<UTC>-<title>.png` (exit 1). Use it whenever the editor
sits at 0% CPU with no log progress.

The build hash covers `Assets/`, `Packages/` and `ProjectSettings/` by git blob id (working
tree included, staging/committing irrelevant), excluding `Editor/` folders and the Addressables
output a build writes. Reverting an edit makes an old build current again. A build rewrites
`UniversalRenderPipelineGlobalSettings.asset` (`m_RuntimeSettings`); the stamp is taken after
the build so this does not leave it stale.

Three editor behaviours the tooling works around:

- The MCP `editor/state` resource reports `ready_for_tools: false` with `stale_status` while an
  idle editor is fine. The driver asks the editor directly (`isCompiling`, `isUpdating`,
  Play Mode) through `execute_code`.
- An idle, unfocused editor can leave `EditorApplication.delayCall` unprocessed indefinitely while
  `EditorApplication.update` keeps ticking. Automation schedules one-shot `update` callbacks.
- The Test Runner reports a run finished a few editor ticks before it restores the open scenes, and the
  restore throws ("This cannot be used during play mode") if Play has started by then, leaving the editor on
  the tests' scene. `TestRunPlayModeGuard` (`Assets/Scripts/SS3D/Editor/Automation/`) holds any Play
  request made while a test job is active and starts Play once the job ends; PlayMode test runs are let
  through. A `[TestRunPlayModeGuard] Play Mode held` console warning means it did; cancel the test run to
  start Play sooner.

### PlayMode step

`playmode` (in `--nightly`) runs every PlayMode test through MCP `run_tests` (~6.5 min on
the self-hosted runner) and writes `validate-*/playmode.json`. Failures are checked against
[`playmode-known-issues.txt`](playmode-known-issues.txt), which lists expected failures:
- a listed test that fails is reported and does not fail the step;
- a listed test that passes is flagged, so its entry can be removed;
- any unlisted failure fails the step.

Known-issue fixtures (`Assets/Scripts/Tests/KnownIssueReproduction/`) are reported separately from
regular tests, in `playmode-known-issues.md` and in the summary. Keep the list's comments current: each
entry should say why it fails.

## Evidence and scope

Each visual run writes `artifacts/ui/<UTC timestamp>/status.json` and PNGs for the shell,
settings and Character Creator. Captures use a fixed 1920×1080 Game View preset. The selected
Game View size and Play Mode start scene are restored afterwards; Boot/Game assets are not edited.
The pilot checks that legacy lobby canvases are absent. Other startup/game UI can still appear.

The pilot opens the real lobby and creator, changes name and body sliders, rotates
the preview, navigates steps, saves, and returns. It checks visibility, control
presence, preview texture binding, angle label, saved name, updated dropdown/footer behavior, Saved confirmation,
local character switching and New Character reset. It fails on captured
Error/Exception/Assert logs. Fix the cause of a captured error; never allowlist one to
turn the report green. It does not claim that a bound RenderTexture contains
the correct model; inspect the PNGs too.

This is a **rendered smoke test**, not a visual golden-image test: animations and
the background are still live. Synthetic Click/NavigationSubmit events and field
changes exercise UI callbacks, but do not establish OS input, hit testing, focus
arbitration, multiplayer synchronization, or layout at other resolutions. Initial
startup messages before the EnteredPlayMode callback and teardown after the report
are outside its error collection window; consult `artifacts/ui/editor.log` too.

## Map Editor systems pilot

`SS3D/Testing/Run Map Editor Systems Pilot` (`MapEditorSystemsPilot`, the second half of `visual`) readies the host,
starts a round on `classic-ministation`, opens the Map Editor and turns the Atmos view on from its toolbar button
([map-editor-systems-views](../../Documents/architecture/systems/map-editor-systems-views.md#tests)). It writes
`artifacts/ui/systems-view-<UTC>/status.json` with `10-atmos-overview.png` (coloured runs, badges, legend) and
`11-atmos-hover-closeup.png` (a two-network device with the cursor badge reading it, from a synthetic Input System
pointer) and `12-atmos-gaspipes-placing-hover.png` (Lower › Gas Pipes with the tab's first entry held: placing label
and hovered line together) and `13-atmos-trace.png` (a Select on that device through the Select tool's click handler:
the trace panel, both sides' world labels and every other network dimmed). Then it turns the Power view on (Phase 3):
`20-power-overview.png` (circuit-coloured cables, APC and SMES badges, consumer dots, rooms tinted by their APC's
circuit), `22-power-circuit-trace.png` (Select on a cable of the circuit with the most grid devices: supply, demand,
storage and its devices), `23-power-room-trace.png` (Select on a floor of the room with the most machines: its APC's
rows and machines) and `21-power-hatched-room.png` (a room's APC smashed for the shot, so the room is hatched, the APC
shows its red cross and the machines red dots; the APC is repaired afterwards, and on abort). Then Phase 5 (`MapEditorSystemsAirPilot`): the Atmos view with Room air on and the host paused from the bar, a nitrogen puff stepped in one tick, `30-atmos-room-air.png` (floors tinted by pressure, the puff a blue-purple cross, no fog or wind, PAUSED in the bar), and `31-atmos-paused-trace.png` (the trace panel's Paused tag); each Step must be exactly one atmos and one electricity tick, and Resume, Room air off and the view off follow (an abort resumes the simulations). It checks that the client got runs, labelled
networks and badges, that the legend is open, that the hover text is the hovered tile's, that a vent switched off on the
server reaches the client's badge, that the trace opens its panel and label with live numbers and Clear ends it, and that
turning the view off clears it. Its `measurements` give each view's first-open structure size against the send budget and the
sources' cold and warm build times, and the Power source's per-poll cost (also logged as `[systems-view-budget]`). To measure another station, put its
template in `Builds/Game/Data/StationTemplates/` and set `SessionState` `SS3D.SystemsViewPilot.Station` to its name
before running the menu item. A non-default station gets 15 minutes to load, and one that can't start a round (a template copy with no job spawns) is measured once its atmos is up, then the pilot stops; erase the key afterwards.

## Lobby lifecycle pilot

**SS3D → Testing → Run Lobby Lifecycle Pilot** boots a single editor Host and exercises
ready/unready, start/spawn/stop/return, latejoin, local disconnect/reconnect, character persistence
and appearance, player/server settings, map validation, and unsaved-map Stop/autosave choices.
Reports and screenshots live under `artifacts/ui/lifecycle-<UTC>/`; failures name the step and
session state. The pilot uses temporary map copies and restores edited server metadata.

Buttons use synthetic `NavigationSubmitEvent`; these checks do not prove OS input or a separate
client process. The [rounds/lobby map](../../Documents/architecture/systems/rounds-lobby.md) describes
current contracts and test coverage. Boot leaves the station unloaded; Start restores the selected
saved template. No current pass is implied by this runbook—use the report for the checkout tested.

## Sandbox pilot

**SS3D → Testing → Run Sandbox Pilot** applies the sandbox profile in Play Mode (the editor has no
`-sandbox` flag; `RoundSubSystem.ApplyServerSettingsForTesting` sets the same settings) and lets the
Host run rounds on its own: auto-start countdown without Ready, 1-minute warning, round end, station
wipe with no autosave, a second automatic round on a fresh station. It also checks the bug-report dialog and local bundle (report, screenshot, logs and current map with unsaved edits). Review `sandbox-bug-report-dialog.png` for readable text in both inputs. Reports and screenshots live
under `artifacts/ui/sandbox-<UTC>/`. Effort: [2026-11_sandbox-server](../../Documents/architecture/2026-11_sandbox-server.md).

## Lobby remote client pilot

**SS3D → Testing → Run Lobby Remote Client Pilot** needs a current client build at
`Builds/Game/SS3D.x86_64`. `validate.sh --steps build,remote` rebuilds it when stale; otherwise call
`SS3D.Editor.Automation.AutomationBuild.BuildClient()` through `execute_code` and wait on
`artifacts/ui/client-build-result.json` (not **SS3D → Build → Client (Linux)**, which opens a file
manager and has no preflight). The client is a separate player, not the editor's assemblies. The
first build compiles URP shader variants (~13 min), later ones ~30s; the editor is blocked meanwhile.

The pilot boots the editor Host, launches the client windowed as non-admin `remoteprobe` with
`-testscript=Testing/multiplayer/scenarios/lobby-remote-client.txt`, and drives Admin → Start/Stop
Round twice. The remote files a bug report with real keyboard input, waits for the server acknowledgement, and reopens the dialog during cooldown. The host checks the attributed JSONL and decodes the reduced JPEG. It writes `artifacts/ui/remote-<UTC>/status.json`, `client.log`, client
screenshots (`remote-0*.png` and `remote-bug-report-*.png`) and `host-after-remote.png`. A pass needs the client's
`ScriptComplete` signal and no errors in either log.

**Real OS input:** the client's Ready click, the Chat tab and chat-field clicks, the typed chat
line and Return, plus the bug-report menu button, fields, Send and Cancel, are real OS input. The client scenario's `os_click <selector>` resolves the element
to window pixels and emits an `OsClick` test signal; the pilot reads `client.log` and sends it to
`Testing/ui/uinput_input.py serve`, a virtual uinput pointer+keyboard that lives for the whole run
(`os_type`, `os_key` likewise). This moves the desktop pointer and types into the focused window
during the run; don't use the desktop meanwhile. A transparent overlay over the shell makes the
click miss and fails the pilot at the Ready step; synthetic events would have passed.

Requirements: write access to `/dev/uinput` for the session user (on the maintainer's machine Steam's
`60-steam-input.rules` grants it via uaccess; otherwise add a udev rule such as
`KERNEL=="uinput", TAG+="uaccess"`), `xdotool` for the client window lookup only, and every monitor
at scale 1 (the absolute pointer spans the X root, which then equals GNOME's logical desktop).

Input constraint: on GNOME Wayland its XTEST events go through Xwayland's libei portal,
which shows an "allow remote interaction" dialog on every run. uinput sits below the compositor and
needs no dialog. Keep these constraints: udev tags the device as a keyboard only when keycodes 1–31 are all
declared (otherwise clicks work but typing silently does nothing), and keys from a second, freshly
created device did not reach the window the first device clicked, hence one device per run.

Windowed clients may stall during teardown after `ScriptComplete`; the pilot cleans up the
process and records that in the timeline. Completion still requires the signal and clean logs.

Before building, make sure `Game.unity` is not dirty: `BuildPlayer` opens a blocking
"Scene(s) Have Been Modified" dialog. If it is dirty after a playtest, look for root
`Chunk [x,z]` objects (leaked tile load, see the tile map) rather than saving blindly.

## Station look-dev round

**SS3D → Testing → Start Station Look-Dev Round** (`StationLookDev`, `Assets/Scripts/SS3D/Editor/Automation/LookDev/`)
is a tool for tuning the station look from screenshots, not a test. It needs no venv or MCP, so it runs on Windows too.
It enters Play Mode as Host and runs [`lookdev-round.txt`](lookdev-round.txt) through `AutomationSubSystem` (ready,
start the round, embark) on the station that Application Settings' `EditorStationTemplate` names. Once the body is
spawned and the camera follows it, it pulls the camera out to distance 15, 55° above the body, and turns the
line-of-sight mask off. `StationLookDev.State` reads `Ready` four seconds later (about 30 s after the menu on
classic-ministation, warm editor). A failed script, or no body after 7 minutes, sets `Failed` and
`StationLookDev.Failure`, and leaves Play running for a look.

Exiting Play Mode puts back what it changed: the in-memory `TestScriptPath` and network type, the Play Mode start
scene, the Game view size (it selects the pilots' 1920×1080), the warning stack-trace level the script raises to Full,
and the static `VisionRenderContext` flags. The saved state lives in `SessionState`, so a script reload mid-round still
restores on exit, and a menu call whose Play never starts restores after 15 s. While a round runs,
`StationLookDevSaveGuard` leaves the application and network settings assets out of every asset save: Coimbra marks
every `ScriptableSettings` dirty on each domain reload, entering Play reloads it, and a save would otherwise write the
look-dev script path to disk.

From the Unity CLI (`com.unity.pipeline`), with the Editor open on this checkout:

```bash
unity command editor invoke_menu --path "SS3D/Testing/Start Station Look-Dev Round"
# The Pipeline drops for a few seconds while Play starts ("No Pipeline instance found"); retry.
unity command --timeout 420 job wait --condition '{"member":"SS3D.Editor.Automation.StationLookDev.State","value":"Ready"}' --timeout 400
unity command capture game_view --width 1920 --height 1080 --output-path artifacts/lookdev/before.png
unity command script eval --code 'return SS3D.Editor.Automation.StationLookDev.SetShading("LightStrength", 5);'
unity command capture game_view --width 1920 --height 1080 --output-path artifacts/lookdev/after.png
unity command editor.playmode stop
```

The first `--timeout` lifts the CLI's 30 s default; the second is the wait's own. A blocking wait holds the Pipeline's
command queue; to keep it free, add `--async true` and poll `unity command job wait_status --wait-id <id>`. A `Failed`
round never meets the condition, so on a timeout read `StationLookDev.Failure`. Without `--width/--height` the capture
is 1280×720.

`StationLookDev` statics for `script eval` (`return …;` prints the result):

| Call | Does |
|------|------|
| `SetShading("LightStrength", 5)` | Sets one `StationShading` field on `SS3D_GameplayVolumeProfile` with its override on (Undo-recorded); shows next frame. The result names the stored value and says when the slider range clamped it (`LightStrength: 3.99 -> 8 (clamped: 20 is outside [0, 8])`). |
| `DescribeShading()` | Every `StationShading` parameter: the value a round uses, the gameplay override, the `DefaultVolumeProfile` baseline and the range. |
| `SaveShading()` | Writes the gameplay profile, and nothing else, to disk. |
| `Frame(15, 55)` | Re-frames the camera (distance on CameraFollow's exponential scale, which the zoom wheel caps at 15; vertical angle clamped to 10–80). |
| `SetLineOfSight(true)` | Turns the FOV mask back on to check the look under it. |

Shading edits are the tuning result, so Play exit does not undo them: they stay on the profile asset, dirty, until a
save writes them (Undo or git reverts them). Prefer `SaveShading()` to a project-wide save. A parameter with its
override off reads the `Assets/DefaultVolumeProfile.asset` baseline; when a tuned value becomes the new default, change
both profiles, the C# constants and the shader fallback together
([rendering map, Pitfalls](../../Documents/architecture/systems/rendering.md#pitfalls)).

## Troubleshooting

- Missing license: check Unity Hub activation for the installed editor before running pilots.
- No instances: check the bridge and server logs; a healthy MCP server alone does
  not prove Unity connected. Keep it local to this machine.
- Compilation: automation has its own editor-only asmdef. `Assets` has a parent
  asmdef; merely placing scripts in an `Editor` folder does not isolate them.
- Blocking dialog after a catalog rebuild: the **SS3D → Data → Rebuild All UI Catalogs** menu
  opens a modal success dialog. Automation calls `UiCatalogRebuildAll.TryRebuildAll` from editor
  code instead of invoking the menu.
- Null UI root: a `UIDocument` may exist before its `rootVisualElement` does.
- UI events: set the pooled event's `target` before `SendEvent`.
- Game View sizing uses Unity's internal editor API, confined to one helper. If an
  editor upgrade changes it, repair that helper; don't silently capture another size.
- Validation step timed out: read the watchdog lines in the output. `busy: …` is a progress
  window; `DIALOG: …` names a modal and its PNG. Dismiss it deliberately (never Save `Game.unity`
  blindly; look for leaked `Chunk [x,z]` objects first).
- Shell width check on the first visual run: a slow first Play Mode can report a laid-out
  but not yet final shell. The pilot now waits up to 15 s, from the shell's first layout, for the
  reference geometry (panel = screen, 1180px window, 280px sidebar) before measuring. A real
  regression still fails, with the measured width in the message.
- No final report: the external driver times out after 180 seconds; the in-editor
  scenario times out after 120 seconds once Play Mode has started. Inspect the logs
  and exit Play Mode before retrying. A compiler-blocked editor cannot run the pilot.
