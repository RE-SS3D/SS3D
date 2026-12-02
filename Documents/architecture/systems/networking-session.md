> Code paths: Assets/Scripts/SS3D/Networking/, Assets/Scripts/SS3D/Editor/ServerBuildScript.cs, Assets/Scripts/SS3D/Editor/ClientBuildScript.cs, Assets/Scripts/SS3D/Systems/Testing/, Testing/multiplayer/
> Entry points: NetworkSessionSubSystem, ClientConnectionRecovery, NetworkSystemsHub, SS3D.Systems.Testing.AutomationSubSystem
> Status: partial
> Verified: db359c989 — 2026-11-06

# Networking (session)

## Overview

FishNet session management — host/join, network type and port settings. Distinct from tile AOI helpers under `Systems/Networking/`. Includes a genuine headless dedicated-server build (`UNITY_SERVER` subtarget), not just a client build launched with `-serveronly` — see [2026-07_headless-dedicated-server](../../archive/architecture/2026-07_headless-dedicated-server.md). A multi-process test harness exercises scripted session paths — see [Multiplayer testing](networking-session-testing.md). Manual CI prerelease + nightly `develop-nightly` (EditMode/smoke opt-in on dispatch): [2026-07_ci-develop-release-pipeline](../2026-07_ci-develop-release-pipeline.md). Self-hosted runner (smoke + EditMode/release; `runner: github` for GitHub-hosted): [2026-07_multiplayer-testing-self-hosted-ci](../2026-07_multiplayer-testing-self-hosted-ci.md).

## Start here

- `Assets/Scripts/SS3D/Networking/SessionState.cs` — `Cold → Connecting → Online → Disconnecting → WaitingForServer`
- `Assets/Scripts/SS3D/Networking/ClientConnectionRecovery.cs` — DDOL session FSM owner; arms `Scenes.EmptyPath` offline after first Online; raises `ConnectionLost` for a session that dropped with no screen left to say so; suppresses `SubSystems.Get` Errors while WaitingForServer; spawns `NetworkSystemsHub` on server Online
- `Assets/Scripts/SS3D/Networking/NetworkSessionSubSystem.cs` — session host/join; gates on `ClientConnectionRecovery.CanStart`; UNITY_SERVER auto-starts on `ApplicationInitializing`; `LeaveToMainMenu` stops client/server, waits for FishNet's Empty swap, then loads Launcher
- `Assets/Scripts/SS3D/Networking/NetworkSystemsHub.cs` + `Assets/Resources/NetworkSystemsHub.prefab` — Online hub NetworkObject (all Game NetworkSubSystems)
- `Assets/Scripts/SS3D/Networking/ServerConnectionView.cs` — Intro connection progress/fail UI; Retry calls `StartNetworkSession` again. Launches without args use the [main menu](ui-shell-main-menu.md) instead, which owns its failures (`ClientConnectionRecovery.FailureUiOwnedElsewhere`) and arms Empty before joining (`ArmEmptyOfflineScene`)
- `Assets/Scripts/SS3D/Networking/Status/` + `Systems/Rounds/ServerStatusPublisher.cs` — pre-join status query answered on the game port through the `SS3D patch` in Tugboat's `ServerSocket.UnconnectedRequestHandler` (LiteNetLib unconnected messages, answered on the receive thread via the patched `UnsyncedUnconnectedEvent`, and rate-limited per address and globally by `UnconnectedRequestLimiter`; re-apply on FishNet upgrades)
- `Assets/Scripts/SS3D/Networking/ConnectionNotices.cs` — `DisconnectCode`, the one server-side `Disconnect(conn, code, text)` with reason, the client's last reason, and `LoginAccepted`, the signal that a join really worked
- `Assets/Scripts/SS3D/Networking/ProtocolVersionAuthenticator.cs` + `ProtocolVersion.cs` — FishNet authenticator (installed at runtime in `StartNetworkSession`, no scene wiring); rejects clients whose `ProtocolVersion.Current` differs (`Base` + the `Protocol-Bump` trailers since `Anchor`, counted into `BuildInfo.json` by `BuildInfoGenerator`); `ConnectionNotices` feeds the fail UIs. When to bump: [2026-10_game-versioning](../2026-10_game-versioning.md)
- `Assets/Scripts/SS3D/Systems/Bootstrap/SystemsBootstrap.cs` — DDOL process-wide (incl. NetworkSession via type name)
- `Assets/Scripts/SS3D/Systems/Testing/AutomationSubSystem.cs` — harness script runner (bootstrapped via SystemsBootstrap); Empty offline redirect never restores Boot
- `Assets/Scripts/SS3D/Editor/Bootstrap/SessionWorldLifecycleEditorMenus.cs` — **SS3D → Bootstrap → Rebuild NetworkSystemsHub Prefab** (tier A); Phase 3h strip helpers remain as `-executeMethod` statics only
- [Multiplayer testing](networking-session-testing.md) — smoke/load entry points, extension hooks and log gates
- `Testing/multiplayer/run_loadtest.sh` — dedicated server + N real headless clients; configurable soak duration/stagger and `metrics.csv`
- `Tools/build_client_and_server.sh` — batchmode Linux builds (installed Unity required; close the project Editor first)
- `Builds/Update_SS3D.bat` / `Update_SS3D.ps1` — Windows in-place stable-release updater; packaging, data preservation and rollback contract in [CI release pipeline](../2026-07_ci-develop-release-pipeline.md#windows-release-updates).
- `Builds/update_ss3d.sh` / `update_ss3d.py` — equivalent Linux client updater using Python 3; [Linux updater contract](../2026-07_ci-develop-release-pipeline.md#linux-client-release-updates). Both take wait-for-pid and restart options for the main menu's **Update and restart**.

## Extension points

- Boot.unity's `ServerManager._startOnHeadless` must stay `0`.
- Breaking wire change (NetworkBehaviour/SyncVar/RPC/broadcast shape, FishNet upgrade): end a commit message with a `Protocol-Bump: yes` trailer. Never edit the number: two PRs that each bumped it by hand conflicted. Pre-auth broadcasts must register with `requireAuthentication: false`.
- Changes to vendored FishNet (`Assets/FishNet/`) carry an `// SS3D patch:` comment saying why. Before upgrading FishNet, `git grep -n "SS3D patch" -- Assets/FishNet` lists every change to carry over.
- Boot.unity `DefaultScene._offlineScene` stays Boot for cold start; CCR arms Empty after first Online.
- Prefer `SessionState` / `ClientConnectionRecovery.Instance` over inferring session status from subsystem presence.
- New networked SubSystem: add to hub rebuild (**SS3D → Bootstrap → Rebuild NetworkSystemsHub Prefab**) — never hand-edit Game.unity.
- Harness scripts: `wait_timeout <s>` sets later waits; windowed clients can probe UITK with `ui_wait <#name|.class> visible|hidden|enabled|disabled|absent`, `ui_text <selector> <substring>`, `ui_submit <selector>` (NavigationSubmit, not OS input) and `screenshot <name>` (to `SS3D_AUTOMATION_OUTPUT_DIR`, else `persistentDataPath`). Example: `Testing/multiplayer/scenarios/lobby-remote-client.txt`.

## Pitfalls

- **A disconnect from the server right behind a message loses the message.** Tugboat's client reads connection state first and discards queued packets, so on any client frame long enough to poll both (every joining client's), a broadcast followed by `conn.Disconnect(false)` never arrives. `ConnectionNotices.Disconnect` therefore lets the client close on receipt (`ProtocolVersionAuthenticator.HandleDisconnect`) and closes from the server only after `GraceSeconds`. FishNet's own close after a failed authentication still has this race, so a version mismatch can read as a lost connection.
- **`ProtocolResultBroadcast` and `ProtocolHelloBroadcast` cross versions.** Everything else may change with a protocol bump; these two must not, or a mismatched client can't read why it was refused. That is why the version reason stays on them instead of `DisconnectBroadcast`.
- **Reasons are codes.** `DisconnectCode` is rendered on the client (`ConnectionNotices.Describe`); only a kick carries free text. FishNet's own kicks (a bad RPC) carry nothing and read as lost.

- **Play Mode host: server sees a spawn before the host's client does.** Despawning a freshly spawned Human before its `NetworkObject.ClientInitialized` makes the host client fail its nested spawns (`could not be found for a nested spawn`). Automation that swaps bodies waits for it; see `ScenarioFixture`. Hit 2026-11-03.

- **No nightly run record means no job reached a runner.** GitHub `schedule` triggers may be delayed or dropped even while active, so the `develop-release` nightly is started externally via `workflow_dispatch`; use the [manual nightly recovery](../2026-07_ci-develop-release-pipeline.md#workflow-githubworkflowsdevelop-releaseyml) to restore downloads. Nightly publication moves the floating tag to the built commit before replacing assets.

- **Smoke round drops from Preparing to Stopped with no error:** round start validates the station template against the mode (Map Check). `run_smoketest.sh` used to stage only `Data/Tilemaps`, so the server ran on whatever `StationTemplates/ministation.json` the GameServer tree held: a stale copy without spawn markers, which was refused. The script now stages `Builds/Game/Data/StationTemplates` too, and `RoundSubSystem.FailStationLoad` logs `Round start aborted: <reason>` on the server. Hit 2026-11-01.
- **Editor stuck as a dedicated server after a server build:** `BuildPlayer` with the Server subtarget compiles the editor's own assemblies with `UNITY_SERVER`, and restoring the subtarget does not recompile them. Play Mode then runs server code paths: `AudioSubSystem` never builds its source pool (NRE in `FindAvailableAudioSource`), `Item.GenerateIcon` returns null (no inventory icons) and `PlayerSettingsSubSystem.IsHeadless` is true (settings not applied or saved, no FPS overlay). Tell-tale sign: `PlayerSettingsSubSystem.IsHeadless` IL is just `ldc.i4.1; ret`. `ServerBuildScript.BuildServer` now restores the subtarget and requests a `CleanBuildCache` recompile. Hit 2026-11-01 after `validate.sh --full`.
- **Host `-host` without a loopback address.** Built apps call `NetworkSettings.ResetOnBuiltApplication()` which clears `ServerAddress`. The old `Start_SS3D_Host.bat` (since removed; the main menu hosts) once omitted `-ip=`, so Host's local client called `StartConnection("", port)`. LiteNetLib resolves empty via DNS (IPv6-first) → link-local `fe80::…` instead of `127.0.0.1`. Symptom (esp. Wine): world loads / WorldReady OK, then `Client 0 fe80::… disconnected` spam ≈ every 500 ms, session → WaitingForServer, empty OnGUI Retry/Quit, lobby stuck `Stopped - 0` (no stable Player auth). Fix: Host defaults empty address to `127.0.0.1`; `-ip=` only sets address (no longer forces Client). When launching `-host` by hand, still pass `-ip=127.0.0.1` (before `-host` on pre-fix builds so NetworkType stays Host).
- **DMM MetaStation import can drop Host session:** a synchronous full-map `PlaceTileObject` loop blocks the main thread long enough that FishNet/LiteNetLib heartbeats fail → the session drops. Import window applies via `MapImportApplier.ApplyRoutine` (yield every 64 placements). Hit 2026-07-28.
- **Station template boot load freezes the same way:** `LoadMostRecentStationTemplate` used to place sync; use `LoadStationTemplateAsync` / `TileMap.LoadRoutine` (Play start + Map Editor Load). Hit 2026-07-28.
- **Disconnect must not reload Boot after first Online.** CCR arms Empty; Automation must not restore Boot offline after reconnect.
- **Late connections timed out before their first packet (FishNet).** `NetworkConnection.Initialize` seeded `PacketTick` with `SetLastRemoteTick`, which `EstimatedTick.Update` rejects for remote tick 0, so `LocalTick` stayed 0 and `CheckClientTimeout` kicked a connection opened 60s+ after server start (`Id [n] has timed out`, Host reconnect → CCR Retry/Quit). Local `SS3D patch` uses `SetRemoteTick`; re-apply on FishNet upgrades. Hit 2026-10-30.
- **Stopped dedicated server never starts again:** no client connection finishes its disconnect, so the session sat in `Disconnecting` and `CanStart` refused the next session (PlayMode tests restarting between cases). `ClientConnectionRecovery` sets `Cold` directly when `NetworkType` is `DedicatedServer`.
- **Intro auto-join is Cold-only** (`IntroUIHelper` checks `SessionState.Cold`).
- **`SubSystems.Get` during Disconnecting / WaitingForServer** is silent (`SetSuppressMissingErrors`) — prefer `TryGet`. Suppress starts on Disconnecting so hub/device `OnDestroy` during `StopConnection` does not Error before WaitingForServer.
- **Lost-session recovery when Empty offline:** NetworkSession is DDOL. `ClientConnectionRecovery` raises `ConnectionLost` when Intro/Boot/Launcher are not loaded (not when NetworkSession is missing), or when they are loaded but `DefaultScene` is about to swap them for Empty (`WillLoadEmptyOfflineScene`). `MainMenuSubSystem` answers with `LeaveToMainMenu` and opens its dialog in the Launcher scene; batch clients and `-testscript` runs ignore it. PlayMode tests set `FailureUiOwnedElsewhere`, or the trip to the menu would unload them.
- See also prior harness / headless pitfalls below (unchanged).
- **After `ScriptComplete`, hard-exit — do not `Application.Quit`.** Quit still unloads scenes and re-enters `ApplicationInitializing`, so NetworkSession re-joins and (without a guard) automation re-runs → harness Error/Fatal + RoleSubSystem duplicate-key. `AutomationSubSystem` runs the script once and `Environment.Exit(0)` after emitting the final signal.
- **`TileResourceLoader` / `Item.GenerateIcon` preview cameras break `-nographics` clients.** `IconPreviewGenerator` → `RuntimePreviewGenerator` recreates URP on NullGfxDevice → GraphicsBuffer/Blitter spam that fails the harness exception check. Skip icon generation when `Application.isBatchMode` or `GraphicsDeviceType.Null` (dedicated server already skipped via `UNITY_SERVER`).
- **Linux client without DISPLAY SIGSEGVs unless `SDL_VIDEODRIVER=dummy`.** Unity 6 picks window backend `(null)` and dies in `PlayerMain`. Dedicated server builds are unaffected. Smoke harness sets the default in `Testing/multiplayer/lib/process.sh`.
- **Destroyed `BasicElectricDevice` throws on `TileObject` during server teardown.** Accessing `.gameObject` on a destroyed component NREs inside electricity FixedUpdate after `StopConnection`; `TileObject` now returns null when `this` is Unity-destroyed so area/APC lookups bail cleanly.
- **FishNet SyncVar writes on pure clients are LogWarnings, not exceptions.** Smoke used to pass while `unity.log` filled with `Cannot complete operation as server when server is not active` (e.g. injury SyncVars from `HumanoidBodyStateBridge`). Harness now hard-fails on `tools/known_unity_bad.patterns`; fix with `IsServer` guards, never by allowlisting as noise. See [entities.md](entities.md). Release player stacks often strip to `NetworkActor:Start` — `SyncBase.LogServerNotActiveWarning` embeds `Behaviour=` / `Object=` / `ObjectId=`, and `AutomationSubSystem` re-logs that under `[SS3D SyncVarGuard]` for triage. Named hit: [substances](substances.md) `SubstanceContainer` / `OxygenTank` seeding from Unity `Start`.
- **Disconnect / failed join must not reload Boot as offline after a successful session.** FishNet `DefaultScene` offline is Boot for cold start so Intro works; after the first Started connection, `ClientConnectionRecovery` arms offline=`Empty.unity`. Otherwise `StopConnection` → `LoadScene(Boot)` while NetworkManager is DDOL re-ran Intro/`SkipIntro`/`StartNetworkSession` hundreds of times (`Failed to start the client connection… already starting/started`) plus DOTween missing-target noise. `StartNetworkSession` also skips when the client is still Starting/Started/Stopping. Mid-game drop goes through `ClientConnectionRecovery.ConnectionLost` to the main menu dialog (Boot is gone); Intro fail uses `ServerConnectionView` Retry → `StartNetworkSession`. Harness still calls `RedirectOfflineSceneToEmpty` before disconnect as a belt-and-suspenders.
- **`-testscript=` clients: `IntroUIHelper` must not auto-`StartNetworkSession`.** SkipIntro would otherwise race Automation's owned join/reconnect. Automation starts the first client session from `HandleApplicationInitializing`.
- **Client teardown must not call `ServerManager.Despawn`.** `PlacedItemObject.DestroySelf` on pure clients after `StopConnection` used to spam `Cannot despawn object because server nor client are active`; dispose the GameObject locally instead.
- **Windowed clients may not exit after `ScriptComplete`.** In a graphical Linux player `Environment.Exit(0)` can stall in subsystem teardown; the harness and the lobby remote pilot treat the `ScriptComplete` signal as success and kill leftovers. Don't key a pass on process exit.
- **UI opcodes need a graphical client.** The lobby UITK host skips bootstrap under `-batchmode`/Null GFX, so `ui_*` and `screenshot` instructions time out in the headless smoke harness by design.

## Tests

- [Multiplayer testing](networking-session-testing.md) owns smoke/load commands, DSL hooks, fixtures, log gates and coverage limits.
- With the Editor open, `Testing/ui/validate.sh --nightly` runs PlayMode, builds and smoke, and `--weekly` the graphical pilots; [UI runbook](../../../Testing/ui/README.md).
- `Tools/updater/test-update.ps1` exercises stable release selection, download/hash refusal, data preservation, failed-swap restoration and runnable backups using temporary fake releases. Windows PowerShell 5.1 CI gates release publication; a real packaged Windows update/backup launch remains a manual release check.
- `python3 -B Tools/updater/test_update_linux.py` covers the Linux equivalent, including executable permissions and archive/local-data link refusal. Runs in PR and release CI; native packaged game/backup launch remains manual.

## Depends on / Used by

- **Used by:** All `NetworkSubSystem` domains, [tile](tile.md) AOI

## Related docs

- Known design deltas: [REVIEW_2026-10 — Known delta](../../design/REVIEW_2026-10.md#known-delta-revised-design-vs-code) — rows: networking (full-server reason)
- [INDEX.md](../INDEX.md)
- [2026-07_headless-dedicated-server](../../archive/architecture/2026-07_headless-dedicated-server.md) — headless
  server build, runtime guards, known issues, testing-harness gap
- [Multiplayer testing](networking-session-testing.md) — current smoke/load reference and coverage gaps
- [2026-07_ci-develop-release-pipeline](../2026-07_ci-develop-release-pipeline.md) — manual + nightly CI prerelease (EditMode/smoke opt-in on dispatch)
- [2026-07_multiplayer-testing-self-hosted-ci](../2026-07_multiplayer-testing-self-hosted-ci.md) — self-hosted runner + warm Library stash + harness coverage growth
