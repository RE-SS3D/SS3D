> Parent map: [networking-session.md](networking-session.md)
> Code paths: Assets/Scripts/SS3D/Systems/Testing/, Testing/multiplayer/
> Status: partial
> Verified: 9339a7f97 — 2026-12-23

# Multiplayer testing

## Overview

The smoke harness launches a real Linux dedicated server and separate headless clients, drives
`AutomationSubSystem` scripts, and checks each process's logs. The load runner adds configurable
client count, soak duration and server metrics. For agent-local checks the same scenario scripts
also run inside Unity Multiplayer Play Mode (main editor hosts, virtual players join as clients)
through `validate.sh --steps mppm:<scenario>`. The built smoke remains the nightly gate because it
exercises the `UNITY_SERVER` code paths. Graphical UI/session pilots have a separate
[runbook](../../../Testing/ui/README.md).

## Start here

- `Tools/build_client_and_server.sh` — Unity batchmode Linux builds; installed Unity required, project Editor closed. Outputs `Builds/Game/SS3D.x86_64` and `Builds/GameServer/SS3D.x86_64`.
- `Testing/multiplayer/run_smoketest.sh` — `<scenario> [client-count]`; server script is `<scenario>.txt`, client scripts prefer `<scenario>-client-N.txt`, then `<scenario>-client.txt`
- `Testing/multiplayer/smoke-set.txt` + `run_smoke_set.sh` — the curated set the nightly, `develop-release`'s opt-in smoke and `validate.sh` run; `--skip-nightly-only` drops `sandbox-reset` and `nukeops-round`. `connection-refused` covers disconnect reasons; a scenario's `.conf` can set `CLIENT_NO_TOKEN=1`
- `Testing/fixtures/stations/` — the maps tests play, which map edits never touch: `testroom` (two powered rooms and an airlock, the default), `atmostest` (bare halls, for walking, blasts and breaches) and `stationtest` (a frozen classic-ministation, for a whole station's pipes, power and doors). `run_smoketest.sh` stages them and starts the server with `-map=testroom`; `SERVER_MAP` in a scenario's `.conf` picks another. Only a check *about* a shipped map loads one
- `Testing/multiplayer/run_loadtest.sh` — `--clients N --duration SECONDS --stagger SECONDS`; defaults 8, 300 and 0
- `Testing/multiplayer/lib/process.sh` — port allocation, build staging and process lifecycle
- `Testing/multiplayer/lib/logwait.sh` — signal waits and log failure gates
- `Testing/multiplayer/tools/triage_run.sh` — summarize a run by id/path or `latest`
- `Assets/Scripts/SS3D/Systems/Testing/AutomationSubSystem.cs` — code-bootstrapped DSL runner, enabled by `-testscript=<path>` or (in the editor) an MPPM `smoke:<name>` tag
- `Assets/Scripts/SS3D/Application/MultiplayerPlayModePlayer.cs` — which MPPM player this editor is (`Main` or `Player 2..4`), its `smoke:` script, and the result directory
- `Assets/Scripts/SS3D/Editor/Automation/MultiplayerPlayModeSmoke.cs` — tags players, launches/parks the clones, and lists their state through MPPM internals by reflection
- `Testing/multiplayer/mppm/` — host scripts that replace the dedicated-server side under MPPM; the clone runs a `scenarios/` client script, or an `mppm/` one when the scenario has no built smoke (`breach-budget-client`)
- `Testing/ui/validate.py` — finds each `mppm:<scenario>` by its host script; `MPPM_CLIENTS` lists only the scenarios whose clients run another script than `<scenario>-client`. A host script must name its map with `use_station`, or the step refuses to run. A `Testing/fixtures/stations/` map is copied into `Builds/Game/Data/StationTemplates` for the run and removed after
- `Assets/Scripts/SS3D/Systems/Testing/RemoteProofAutomation.cs` — routes an opcode to the `IRemoteProofSteps` class that runs it
- `Assets/Scripts/SS3D/Systems/Testing/AutomationScript.cs` — instruction parsing
- `Assets/Scripts/SS3D/Systems/Testing/TestSignal.cs` — structured readiness/completion signals
- `.github/workflows/multiplayer-smoke-test.yml` — the nightly (started by the nightly release): PlayMode job, then the smoke set on the release's Linux build, then the `nightly-failure` issue; also manual and labelled-PR

## Extension points

- Add server/client scenario text under `Testing/multiplayer/scenarios/`. Use `wait_connected`, `wait_clients` (server: N remote clients loaded their start scenes), `wait_online_players` (server: N logged in), `wait_disconnect_reason <DisconnectCode>`, `assert_login_accepted`, `set_token` (`{ckey}` expands), `kick_all <text>`, `assert_no_unauthorized`, `ready`, `start_round`, `wait_round`, `embark`, `assert_embarked`, `wait_players` (N bodies spawned, as this process sees them), `reconnect`, `console`, `wait_console` (retry a console line while it answers a failed result, i.e. `CommandResult.Ok` is false), `wait_timeout`, `wait_seconds`, `assert_reset_health` (server: N lines in `reset-health.jsonl`), `assert_outcome <Trigger> [Winner] [antagonist]` (client: the last round outcome arrived with that trigger, and winner if given, and lists this player, as an antagonist if asked) and `disconnect`. Atmos breach checks: `use_station <map> <mode>` (host: the next round's map and mode, failing if the server refuses them; no spaces in the map name; a dedicated server refuses the step and takes `-map=` instead), `breach_hull` and `breach_beside_client` (server: open a hole to space), `scatter_items N` (server: loose items by the last `breach_hull`), `atmos_budget S` / `client_traffic S` (server tick cost and patch traffic / client received bytes, logged as `[atmos-budget]`) and `assert_wind_felt` (client: streaks drawn, its own body pushed, and wind and thinning air heard). `assert_internals_toggle` (client: the owned body offers internals, and toggling them from this process changes the server's breath). `wind_on_clients <speed> <seconds>` (server: blows reversing wind at remote bodies, dropping the broadcast wind that would override it) and `assert_magboots_wind` (client: the wind moves the owned body, boots switched on from this process stop it, and off lets it move again). `{ckey}` in a `console`/`wait_console` line expands to the process's own ckey. A scenario's optional `scenarios/<name>.conf` (sourced) sets `SERVER_EXTRA_ARGS`, `SERVER_MAP` and `CLIENT_TIMEOUT`; `embark` requests spawning, `assert_embarked` confirms control of a body.
- Add an MPPM scenario by adding `mppm/<scenario>-host.txt` (its first line, `# Guards:`, says what it checks) and `<scenario>-client.txt`, there or under `scenarios/`. Only a scenario with other client scripts needs a line in `validate.py`'s `MPPM_CLIENTS`.
- Add the steps a remote proof needs as a class in `Systems/Testing/` that implements `IRemoteProofSteps`. It is found by type, so no list or switch changes; an opcode that two classes handle throws when it runs.
- Expose deterministic assertions through `console` commands or DSL instructions. Emit distinctive signals and return `CommandResult.Error` from a `Local` assert command on a failed check: a plain `console` line then throws so the runner emits `ScriptFailed`, and `wait_console` retries until the check holds. Server and Client commands answer asynchronously, so only `Local` commands can fail a script line.
- Graphical clients also accept `ui_wait`, `ui_text`, `ui_submit`, `os_click`, `os_type`, `os_key` and `screenshot`. `ui_submit` is synthetic navigation; the remote pilot services `os_*` through the OS-input bridge.
- Override builds with `SS3D_SERVER_BUILD_DIR`, `SS3D_CLIENT_BUILD_DIR`, `SS3D_SERVER_BIN_NAME` and `SS3D_CLIENT_BIN_NAME`. Both runners accept `SS3D_STATION_FIXTURES` for map data.
- Use structured `Test signal` records for waits. Keep compact JSON file logging enabled; Unity exceptions also require checking `unity.log`.

## Pitfalls

- **A runtime hook for scripted players:** `ClientSessionSubSystem.FallbackAppearanceSource` is a static the test automation sets (`AutomationCharacter`, only while a test script is active), so a scripted player with no saved character sends a styled one and MPPM bodies carry style meshes like real players. It lives in runtime code; a real client never sets it and sends no appearance without a saved character.
- **Remote pilot clicks miss the client:** `os_*` inputs are real pointer events at screen coordinates. A maximized editor covers the client, and a client on default Borderless/native settings renders 1920×1080 inside a smaller window. Keep the editor windowed and give the client an isolated (`XDG_CONFIG_HOME`) windowed 1600×900 config; `Tools/ci/editor_session.sh` and `LobbyLifecyclePilot.LaunchClient` do this.
- **A stalled editor used to fail the rest of a PlayMode run:** the host's own client lives in the same editor, so a stall longer than Boot's 60 s client timeout (a first CORTAO compute compile on a busy runner took 55–65 s) got it kicked, and every later scenario failed in SetUp with no player online. `PlayModeTest.WaitForLobbyLoaded` now turns the server's client timeout off, `ScenarioFixture` reboots the session when the host's player isn't online, and it waits for the login before readying the player (the lobby scene loads first). Signature in a log: `ServerPerf maxMs` near 60000, then `has timed out`.
- **Round starts before a client loaded Game (MPPM):** the clone's client can finish connecting
  before it has loaded Game. Starting the round in that window makes FishNet drop the round's scene
  objects for it (`SceneId ... not found in SceneObjects`, then missing
  `TileSubSystem`/`SelectionSubSystem`). The MPPM host scripts wait with `wait_clients 1` after
  `wait_connected` before `start_round`.
- **Clones must not connect before the host has Game:** connecting earlier also drops Game's UI
  scene objects (`Console`, `PlayerCanvas`, `NetworkedView` — the `SceneId` errors) and the clone
  then fails `wait_lobby`. The MPPM host writes `Temp/mppm-automation/host-ready` after
  `wait_connected`, once Game is loaded (`AutomationSubSystem.MarkHostReady`); a clone waits for
  that marker before `StartNetworkSession` — the ordering the built smoke gets from `ServerReady`.
- **The host's Intro load raced FishNet's online scene:** the editor loaded Intro at Play Mode start
  while the automation started networking, and FishNet loads Game at the same time. When Intro won,
  the host stayed in Intro, the local client never got a ckey, and both connections timed out
  ("Server has timed out", intermittent). An editor automation host now skips Intro/Launcher and
  loads Game through FishNet alone, like a dedicated server.
- **MPPM `PlayerState` sticks at `Launching` on Linux:** the clone editor can be fully up and enter
  Play Mode while MPPM still reports `Launching` (2.0.2). `validate.py` treats the clone process
  plus a `Loaded scene` line in `Library/VP/<id>/Logs/Editor.log` as ready, not `PlayerState`.
- **MPPM's player control is internal:** `MultiplayerPlayModeSmoke` reaches `PlayMode.Editor.MultiplayerPlaymode`
  and `UnityPlayer` by reflection; an editor upgrade can rename them, and the step fails with
  `MPPM internals changed`. `CurrentPlayer.Tags` / `IsMainEditor` are the public API.
- **MPPM starts from the open scene:** a restarted Editor reopens its last scene, and any scene but Boot has no NetworkManager, so the host never starts and Player 2 sits at the launcher. `MultiplayerPlayModeSmoke.Prepare` opens Boot first. Hit 2026-11-05.
- **A clone's log follows the main editor's `-logFile`:** started through `open-unity.sh`, Player 2 logs to `artifacts/ui/editor.log-<virtual project>.txt` and `Library/VP/<virtual project>/Logs/Editor.log` goes stale, so waiting on that file alone times out at 420 s with a healthy clone. `clone_logs_by_name` takes the newer of the two. Hit 2026-11-05.
- **A clone opens the virtual project read-only:** `NetworkSettings` role/ckey overrides for a
  clone are in-memory only (`CommandLineArgsSubSystem.ApplyMultiplayerPlayModeRole`), never written
  to the shared asset.
- **A clone joins with an old protocol number:** after a commit the main editor hasn't reloaded since, the clone's `BuildInfoGenerator` rewrites `BuildInfo.json`, can't import it read-only, and reads 0 protocol bumps: the join fails as `Version mismatch … you have … (protocol 76)`. Run **SS3D → Build → Regenerate Build Info** in the main editor before the scenario. Hit 2026-12-16.

- **Wind given to `ServerApplyWind` moves nobody on a station:** the server steps an owned body by the wind it broadcast (`AtmosSentWind`) wherever it sent any, and only falls back to the held sample. `eva-magboots` waited for a push that never came from 2026-12-14 to 2026-12-23; `wind_on_clients` now clears the broadcast wind first.
- **A smoke round ran on another map than its script asked for:** `use_station` goes through an admin ServerRpc, which a dedicated server can't send itself, so `stored-out-of-range` played classic-ministation until 2026-12-23. `run_smoketest.sh` now fails when a round prepares on any map but `SERVER_MAP`.
- **A client measured at 5 to 15 fps:** with VSync on, a locked or covered screen throttles the clones while the host keeps its speed, and `body-timeline` and `wind-door` then fail on one frame's step. The script runner turns VSync off, which on a locked screen leaves a stall in about one three-player run in five; compare the frame times in `Temp/mppm-automation/*.csv` before blaming the network. Hit 2026-12-23.
- **A scripted click does nothing on a clone:** a clone's window can open a few dozen pixels high, and the HUD then covers the whole view. `MultiplayerPlayModeSmoke` pins scripted clones to 1920x1080. Hit in `peer-parity` 2026-12-23.
- **Round start silently denied:** staged clients need Administrator permissions. Clear stale staged ServerMeta permissions before seeding `Config/permissions.txt`; the persistence envelope otherwise overrides it.
- **No station / zero atmos cells:** player build directories can lack CWD map data. Stage valid fixtures; content availability and validation requirements still apply to scripted starts.
- **Headless client crashes before game code:** Linux clients without DISPLAY need `SDL_VIDEODRIVER=dummy`; `process.sh` supplies it. Dedicated servers do not require it.
- **Headless UI instructions time out:** lobby documents skip bootstrap under batchmode/Null GFX. Use a graphical client for UI assertions and screenshots.
- **A completed windowed client never exits:** key success on `ScriptComplete`, then clean up leftovers; process termination alone is not the completion signal.
- **Noise classification hides a regression:** `known_unity_bad.patterns` is a failure gate. `known_unity_noise.patterns` is triage-only; never move pure-client SyncVar-write warnings into the noise list.
- **Disk usage jumps:** staging hardlinks immutable build files and copies writable Config/Data/Logs. Different filesystems require a full-copy fallback.

## Tests

Run the smoke set after building (or one scenario with `run_smoketest.sh`):

```bash
./Testing/multiplayer/run_smoke_set.sh
./Testing/multiplayer/run_smoketest.sh observer-sync 2
./Testing/multiplayer/tools/triage_run.sh latest
```

`late-join` (2 clients) covers connect/ready/start/embark, a console round trip and embarking
after Ongoing (it absorbed `basic-round`); `reconnect` checks reclaiming a body; `observer-sync`
(2 clients) has client 0 hurt itself, open the nearest airlock (`door`), switch its area's
lights off (`lights`) and heat its tile, while client 1 checks each change arrived with
`observesync` (`observesync atmos` for the heat change) — including the toolbox the Assistant loadout already puts
in client 0's hand (it replaced `atmos-client-sync` and the planned light-sync scenario); `sandbox-reset` (nightly only) runs a
`-sandbox` server with one-minute rounds and checks that a client that never readies joins two
automatic rounds and the reset writes `reset-health.jsonl`; `nukeops-round` (nightly only) runs a `-nukeops` server
with one-minute rounds and a one-player threshold: a client that never sent lobby preferences is drawn as an
operative by the default opt-in, gets a timer crew win naming it on the antagonist roster, and readies into the
next automatic round. The nightly runs the set after the
PlayMode job; PR label `test:multiplayer` runs both without the nightly-only scenarios, for PRs from branches of this repository; a fork PR runs only when a maintainer dispatches `-f pr=<number>`. Without the label, a ready PR runs PlayMode alone ([playmode_plan.py](../../../Tools/ci/playmode_plan.py)), at most ~6 minutes of tests and never the whole suite: the fixtures its description's **PlayMode:** line names (or none), plus the fixtures it changes or adds. A declared list over the cap, or naming a fixture develop doesn't have, fails the `PlayMode` status and runs nothing until the line is fixed; editing the line plans again. With no line, a Protocol-Bump commit, a changed networked line (RPC and SyncVar attributes, sync collections, broadcasts), a FishNet, package or core networking change, or a changed PlayMode test selects the fixtures reaching the changed folders and prefabs plus a small core, cut to the core and the PR's own fixtures when that is over the cap. `[Server]`/`[Client]`, `IsOwner` and `Is*Initialized` alone don't count: they are in most gameplay code. Same-repo PRs plan in this workflow; trusted fork PRs plan in `trusted-pr-editmode.yml` and are dispatched with `filter` and `smoke: false`. Either way the PR head gets an advisory `PlayMode` status, "Not needed" included; outside contributors' and other-fork PRs get a pending "Waiting for a maintainer" one, docs-only fork PRs "Not needed". A PR run or `pr` dispatch has its own concurrency group (a newer push cancels the older run), so it can't cancel the nightly's pending run in the shared `ss3d-editor-library` group; with one unity runner they still never overlap. Budgets and
the `nightly-failure` issue: [testing philosophy](../2026-11_testing-philosophy.md#harness-contracts) D7 and D9. Each nightly comment names the failed PlayMode tests and smoke scenarios and marks the ones new since the previous
scheduled night ([nightly_failures.py](../../../Tools/ci/nightly_failures.py)); the PlayMode job's step summary names them on every run.
On a PR (or a `pr` dispatch), the PlayMode and EditMode jobs each also keep one comment on the PR listing their failed tests, edited by later
runs; a pass only updates a comment an earlier failure left, and a cancelled run leaves it as it was. When EditMode
never got to run its tests, its comment, step summary and `EditMode` status name the compiler and analyzer errors in
the editor log instead.
GitHub disables scheduled workflows after 60 days without repo activity; check
`gh workflow list --all` if nightly runs stop.

The graphical remote pilot also files a bug report over client/server broadcasts, verifies the server-attributed JSONL and reduced JPEG, and checks the reopened dialog's cooldown; see the [UI runbook](../../../Testing/ui/README.md#lobby-remote-client-pilot).

With the Editor open, `Testing/ui/validate.sh --nightly` runs compile, EditMode, PlayMode, stale
builds and smoke; `--weekly` runs the visual, lifecycle and remote pilots (rebuilding stale builds); the sandbox pilot is on demand (`--steps sandbox`). Reports live under `artifacts/ui/`;
smoke logs are preserved under `Testing/multiplayer/.runs/`.

Agent-local multiplayer check without a build, in Multiplayer Play Mode (needs the
`com.unity.multiplayer.playmode` package and MPPM enabled in the editor; the main editor must be the
only open SS3D editor):

```bash
Testing/ui/validate.sh --steps mppm:late-join
Testing/ui/validate.sh --steps mppm:reconnect
Testing/ui/validate.sh --steps mppm:observer-reconnect # an observer drops and comes back to their ghost, twice
Testing/ui/validate.sh --steps mppm:breach         # breach wind reaches a remote owner
Testing/ui/validate.sh --steps mppm:blast          # blast shoves, throws and recovers a remote owner
Testing/ui/validate.sh --steps mppm:breach-budget  # atmos tick cost and traffic on atmostest, logged
Testing/ui/validate.sh --steps mppm:wind-door      # a client runs at an opening airlock, calm and into a draught: no snap
Testing/ui/validate.sh --steps mppm:wind-door-lag  # the same at 75 ms each way
Testing/ui/validate.sh --steps mppm:climb          # a client watches a climb and a shove, joins with someone on a table, climbs at 75 ms with a key held
Testing/ui/validate.sh --steps mppm:janicart       # a client rides under lag, leaves, and rejoins to see the host riding
Testing/ui/validate.sh --steps mppm:conveyor       # belts start, slow, stop and reverse under a standing client, under lag
Testing/ui/validate.sh --steps mppm:peer-parity    # at 75 ms each way, a client reads the server's gear, stance, fire rate and wading speed
Testing/ui/validate.sh --steps mppm:creature-control # a remote player in a rat walks it and stops; its death leaves a ghost
```

The main editor hosts and runs `Testing/multiplayer/mppm/<scenario>-host.txt`; Player 2 joins as a
client and runs the matching `Testing/multiplayer/scenarios/` client script. The host writes
`Temp/mppm-automation/host-ready` once its start scenes are loaded, and the clone waits for it
before connecting, so the ordering matches the built smoke's `ServerReady` gate. Each player writes
`Temp/mppm-automation/<player>.json` (`signal`, `reason`, `errors`); the step fails on anything but
`ScriptComplete` or on any logged error, like the smoke log gate. Result copies land in the validate
folder as `mppm-<scenario>-<player>.json`. Rough warm timings: launch ~30–60 s, late-join ~1 min,
reconnect ~1 min. `breach-budget` has no thresholds; it only logs the numbers. These are on demand only; the built smoke stays the nightly gate.

Load example: `./Testing/multiplayer/run_loadtest.sh --clients 8 --duration 300 --stagger 2`.
Logs/`metrics.csv` live under `.runs/load-*`. Every 10 s the runner samples server RSS/CPU/threads
and host-wide loopback bytes/rates; run on an otherwise idle host. Embark counts are observed
signals, not continuous liveness. No performance thresholds or scheduled 24/7 soak are enforced.

Coverage gaps: rendered selection/drop/pickup, dedicated-client pocket/container round trips,
the complete Nuke Ops loop, and Windows clients. The headless runner cannot prove visual behavior.

**Session and round leaks** (PlayMode, `SessionScopeScenarios`, contributor-scale debt E4): a host round Stop → Start
asserts every Round `Empty` reset reported nothing; Leave to the main menu asserts every Session `Empty` reset reported
nothing, no static field still references a destroyed object (`SessionLeakProbe`), no `DontDestroyOnLoad` root is
undeclared (kept through `SessionScope.KeepAcrossScenes`, a `[ProcessScoped]`/`ISessionScoped` component, or vendored),
and no persistent component's own fields hold a destroyed object; it plays a parentless sound first, whose pooled source
once outlived the session. A third test hosts again after Leave and checks every handler process-wide code had wired
(`SessionLeakProbe.ProcessWiring`: static methods, static lambdas, components under kept roots) is still there. Each
waits for the reset it checks (`SessionScope.LastRoundReset` / `LastSessionReset` changing) before asserting. A failure
names the field, root or handler.

## Depends on / Used by

- **Depends on:** [networking-session](networking-session.md), [permissions](permissions.md), [rounds-lobby](rounds-lobby.md) (round control, `-sandbox`/`-nukeops`), [atmospherics](atmospherics.md) (breach scenarios), Linux builds, `jq`
- **Used by:** release/smoke CI, [UI validation](../../../Testing/ui/README.md), multiplayer triage skills

## Related docs

- [CI build/release](../2026-07_ci-develop-release-pipeline.md), [self-hosted CI work](../2026-07_multiplayer-testing-self-hosted-ci.md)
- [Verification debt](../TECH_DEBT.md#110-play-mode--multiplayer-verification-is-optional-in-practice)
