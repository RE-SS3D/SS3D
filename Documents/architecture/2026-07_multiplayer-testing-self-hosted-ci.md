> Implements: none (infrastructure — CI/test tooling, not a gameplay domain)
> Touches systems: networking-session, electricity, area, ingame-console, logging
> Status: in-progress

**Progress:** Phase 0 runner online; develop-release and the EditMode nightly default to the self-hosted runner; PR EditMode runs GitHub-hosted (2026-12-08), and `runner:` on a dispatch overrides either. Todos (folded in from the archived [self_hosted_ci_smoke plan](../archive/plans/self_hosted_ci_smoke.plan.md)):

- [x] Register the runner, Library stash, pull the Unity image
- [x] `multiplayer-smoke-test.yml` on self-hosted + Library stash + nightly
- [x] `workflow_dispatch` smoke on the self-hosted runner; confirm a warm second run
- [ ] Phase 1: harness SIGKILL + DSL + server-kill scenarios
- [x] Phase 2: folded into the `observer-sync` smoke scenario (2026-11): `lights off` switches the area lights, the observing client checks with `observesync lights-off` ([testing philosophy](2026-11_testing-philosophy.md#harness-contracts) D5)

# Multiplayer testing on self-hosted CI (Jul 2026)

## Goal

Take multiplayer play-testing off the owner's dev machine and off GitHub's metered
minutes, and grow the harness to catch the classes of desync it currently can't.

Today's loop blocks the dev box for ~45 min per cold build and burns rate-limited
`unity_tests` minutes; the `Testing/multiplayer/` harness
([Multiplayer testing](systems/networking-session-testing.md)) is solid but
runs **entirely headless** (`-batchmode -nographics`), so it structurally cannot observe
rendered or UI-presented state. The three bugs that motivated this effort each land in a
different bucket:

| Bug | Bucket | Where it's caught |
|---|---|---|
| Server close → client freeze | Lifecycle/robustness | **Phase 1** — headless, existing harness + a server-kill scenario |
| Lights not synced client↔server | State desync | **Phase 2** — headless, new console assert command (atmos-client-sync pattern) |
| Diegetic machine screen leaks to host | Visual/UI presence | **Phase 3 (deferred)** — needs a rendered client |

## Decisions

- **Orchestration: GitHub self-hosted runner**, not Jenkins. The owner's local x64 box
  (Docker + a persistent Unity `Library/` cache) registers as a runner; the existing
  workflows move onto it with a `runs-on` change and near-zero other edits. Keeps results in
  the GitHub UI already in use, off metered minutes, off the dev box. Jenkins is reserved for
  the later always-on soak server (Phase 4), not for replacing CI runs.
- **Coverage: Phases 1–2 (headless) first.** They reuse the current harness and its proven
  idioms and catch two of the three motivating bugs cheaply. The rendered-client harness
  (Phase 3) is the only path to the UI-leak bug and to the still-deferred drop/pickup +
  selection-outline regressions, but it's a materially heavier lift and gets its own effort.

## Phase 0 — Self-hosted runner + warm build cache

The single biggest lever on build time is a **persistent `Library/` cache**, not the CI
tool. CI pays ~45 min because every run re-imports assets and does a full IL2CPP compile from
an empty `Library`; on a persistent box with a cached Library, server+client rebuilds drop to
minutes.

### Ops (self-hosted runner — provisioned Jul 2026)

Who runs the runner host and what stops without it: [2026-11_project-infrastructure](2026-11_project-infrastructure.md).
Paths below are under the runner user's home (`~`).

| Item | Value |
|------|--------|
| Access | SSH to the runner host as the runner user (the maintainer has it) |
| Runner name | any; jobs select it by labels |
| Labels | `self-hosted`, `linux`/`Linux`, `x64`/`X64`, `unity` |
| Install dir | `~/actions-runner` |
| Service | user systemd `github-actions-runner.service` (`systemctl --user …`) |
| Library stash (smoke) | `~/.cache/ss3d/Library` (restore copies it into the workspace, ~20 s; only a green job moves its Library back, so a failed or cancelled run keeps the last green stash) |
| Library stash (EditMode) | `~/.cache/ss3d/Library-editmode` (separate so EditMode and builds don't overwrite each other's cache) |
| UPM package cache | `~/.cache/ss3d/upm`, shared by every game-ci Unity container (`.github/actions/persistent-upm-cache`), so registry packages are downloaded once, not on every job |
| game-ci CLI cache | `/home/tmp -> /tmp` symlink on the runner host. The cache entry is saved by GitHub-hosted runners with paths relative to a workspace one level shallower, so without it the restore fails and every job downloads the CLI from GitHub |
| Manual clone slot | `~/Dev/` (optional; CI checks out into runner `_work`) |

Still required once was: docker group + linger + image pull (done Jul 2026). Pre-pull:

```bash
ssh <runner-host> 'docker pull unityci/editor:ubuntu-6000.3.28f1-linux-il2cpp-3'
```

Without the docker group, `game-ci/unity-builder` fails on the daemon socket. Without linger,
the user systemd unit dies when all of the runner user's sessions end.

The PlayMode job (`multiplayer-smoke-test.yml` and `weekly-graphical.yml`) does not use Docker. It
runs a host editor at `~/Unity/Hub/Editor/<ProjectVersion>/Editor/Unity` on the runner host, which has no
Unity Hub. Every editor bump needs that install as well as the image pull, or PlayMode fails at
once with `Unity Editor not found/executable`:

```bash
ssh <runner-host> 'v=6000.3.28f1; c=8f082d2fe476; d=~/Unity/Hub/Editor/$v; mkdir -p $d.partial &&
  curl -fsSL https://download.unity3d.com/download_unity/$c/LinuxEditorInstaller/Unity-$v.tar.xz |
  tar -xJ -C $d.partial && mv $d.partial $d && echo $v > $d/version'
```

The changeset `c` is the hash in `m_EditorVersionWithRevision` in `ProjectSettings/ProjectVersion.txt`.

### Workflow

- [`.github/workflows/multiplayer-smoke-test.yml`](../../.github/workflows/multiplayer-smoke-test.yml):
  `runs-on: [self-hosted, linux, x64, unity]`; restore the Library stash with `cp -a` (shared
  [`restore-library-stash`](../../.github/actions/restore-library-stash/action.yml) action), save it with `mv` after a green job;
  **one** `unity-builder` step with `ClientAndServerBuildScript.BuildBothForCi`;
  `runAsHostUser: true`; the nightly is dispatched by the nightly release with `nightly: true` and
  `build_run`, and its smoke downloads that run's Linux build instead of building (see below).
- [`.github/workflows/editmodetestrunner.yml`](../../.github/workflows/editmodetestrunner.yml):
  PR runs, and dispatches for a PR, run on GitHub-hosted `ubuntu-latest`. The nightly and branch
  dispatches run on `[self-hosted, linux, x64, unity]` with the `Library-editmode` stash and
  `runAsHostUser: true`. The `workflow_dispatch` input `runner: auto|self-hosted|github` overrides
  the choice. There is no automatic fallback: `github.token` cannot list repo
  runners (HTTP 403), so the old online probe always fell back. While the runner is offline, jobs
  queue until it returns.
  Triggers follow [testing D12](2026-11_testing-philosophy.md#harness-contracts): PRs into
  `develop` (not docs-only, newer push cancels the older run) and a 02:30 UTC nightly on
  `develop` that skips an unchanged `develop`; no run per merge.
- Nightlies (EditMode 02:30, develop-release 04:00 UTC) are started by a dispatcher on the runner host
  with `workflow_dispatch`; the release's `nightly-tests` job starts PlayMode + smoke after its Linux
  build (`nightly: true`; the run is named "Nightly", which is how the report jobs and the PlayMode plan
  find the previous one). GitHub's `schedule` trigger started them
  8-11 hours late, so a self-hosted nightly ran through the afternoon (2026-12-05 to 12-08).
- [`.github/workflows/develop-release.yml`](../../.github/workflows/develop-release.yml):
  same self-hosted default in `prepare`; Linux via **one** `BuildBothForCi` step; shares
  smoke’s `~/.cache/ss3d/Library` stash on self-hosted; nightly `workflow_dispatch`
  at 04:00 UTC (Windows + Linux client/server → floating `develop-nightly`), then the nightly tests. Manual dispatch stays
  Windows-default with opt-in Linux.
- Build methods for isolated server/client still exist for local/menu use; smoke / release
  Linux CI must not split them across two Editor sessions.

Net effect: the exact 45-min / metered-minutes pain the CI-pipeline doc
([2026-07_ci-develop-release-pipeline.md](2026-07_ci-develop-release-pipeline.md)) records
goes away, without changing what the smoke tests *do* yet.

## Phase 1 — Lifecycle / robustness scenarios (headless, high value)

Covers the **server-close → client-freeze** bug directly, and generalizes to ungraceful
disconnect handling.

- **Harness orchestration (`run_smoketest.sh` + `lib/process.sh`):** add a way for a scenario
  to have the harness kill the *server* PID mid-run (ungraceful `SIGKILL`, distinct from the
  client-initiated `disconnect` DSL instruction and from the existing `trap` cleanup that
  tears everything down at EXIT). The client scenario then continues and must prove it noticed.
- **Client watchdog assertion:** after the server dies, the client must emit a disconnect
  `Test signal` (e.g. `ServerLost`) and complete its script within N seconds. A client that
  hangs never emits `ScriptComplete`, which the harness already treats as a failure
  (`wait_for_signal ... ScriptComplete 90`) — so "freeze" surfaces as a timeout without new
  gate logic. Add an explicit signal so a *clean* detected-disconnect is distinguishable from
  a hang in triage.
- New scenario `scenarios/server-kill{,-client}.txt`; may need a small DSL addition
  (`wait_disconnected` / `expect_server_loss`) in `AutomationScript.cs` +
  `AutomationSubSystem.cs`, mirroring the existing `wait_connected` / `disconnect` verbs.
- Follow-ups in the same shape once the mechanism exists: mid-round server kill, client kill
  from the server's perspective, transport timeout.

## Phase 2 — State-sync assert commands (headless, proven pattern)

> Done differently (2026-11): no separate light-sync scenario. `observer-sync` checks lights, doors,
> held items, damage and atmos from a second client; see
> [networking-session-testing](systems/networking-session-testing.md#tests).

Covers the **light-sync** desync. This is a near-verbatim reuse of the `atmos-client-sync`
scenario: a console command forces a change, then a `...status assert` command **throws** when
the client's replicated state disagrees with server truth, which `AutomationSubSystem`'s
try/catch turns into a `ScriptFailed` the harness already fails on — no new DSL or
`run_smoketest.sh` changes needed.

- Add lighting/electricity debug + assert console commands paralleling `AtmosCommand` /
  `observesync atmos` (see the atmos-client-sync entry in
  [Multiplayer testing](systems/networking-session-testing.md)): force a known
  power/light state server-side, then have the client assert its `LightPower` SyncVar / area
  lighting snapshot matches. See [electricity](systems/electricity.md) (LightPower SyncVar) and
  [area](systems/area.md) (client lighting snapshot).
- New scenario `scenarios/light-sync{,-client}.txt` on the same idiom.
- The same "distinctive signal / exception-on-`console`" technique extends to any other
  replicated numeric/boolean state whose desync is otherwise invisible headlessly (area power,
  door state, machine on/off).

## Deferred (own efforts)

- **Phase 3 — Rendered-client harness.** Run the client **non-headless under Xvfb** on the
  box, screenshot on a `Test signal`, and assert UI-presence / pixel state. Only path to the
  **machine-UI-leak-to-host** bug as a visual fact, and it simultaneously reopens the three
  gaps the harness doc lists as unported: mouse/screen-space **drop-pickup**, **selection
  outline** ([2026-07_headless-dedicated-server.md](../archive/architecture/2026-07_headless-dedicated-server.md)
  Known issues), and *visual* light sync. Materially heavier (real display, OS input
  injection, screenshot diffing) — its own architecture effort.
- **Phase 4 — 24/7 soak server.** Long-lived dedicated server + scripted bot clients running
  continuous connect/round/interact loops, triaged nightly. This is the Jenkins-shaped piece;
  build it on the persistent box once Phases 1–3 exist.

## Pitfalls (anticipated)

- **PR code from forks must never reach the self-hosted runner.** It runs on the maintainer's own
  machine and network. Every Unity job gates PRs on `head.repo.full_name == github.repository`
  (only people with write access push branches here). A label is not a gate on its own: it stays
  on the PR, so the fork's next push would run unreviewed. Fork PRs get a notice job; a maintainer
  who has read the change dispatches the workflow with `pr: <number>`. Fork PRs also never receive
  secrets, so a Unity job on one could not activate a license anyway.
- **Warm `Library/` cache is the whole win — protect it.** A step that clears it, or a
  container that doesn't mount the volume, silently drops you back to 45-min cold builds with
  no error. Verify cache reuse in run logs. **Never stash a failed build's Library** — a
  half-written `PackageCache` poisons the next warm run. Wipe leftover workspace `Library/`
  before restore.
- **A cancelled job leaves its Unity container running.** Cancelling kills game-ci's `docker run`
  client, not the container, which keeps writing `Library/` in the reused workspace. The next
  job's restore then fails (`cp: cannot create directory 'Library/Bee': File exists`, nightly
  2026-12-04). `restore-library-stash` removes any running container that mounts
  `$GITHUB_WORKSPACE` before it touches `Library/`.
- **One Editor session for server+client.** Two sequential `unity-builder` steps (server then
  client) restart Docker/Unity against a shared Library and race `PackageCache` on this host
  (missing localization sources → CS2001; missing `Unity.Cecil.Awesome.dll` → CS0006). Smoke
  uses `ClientAndServerBuildScript.BuildBothForCi` in a single step.
- **Headless Linux client needs `SDL_VIDEODRIVER=dummy`.** Without DISPLAY, Unity 6 client
  players select window backend `(null)` and SIGSEGV in `PlayerMain` before any game code.
  Dedicated server builds are fine. Harness defaults the env var in `lib/process.sh`.
- **Server-kill vs. harness cleanup.** The harness already `trap`s EXIT/INT/TERM to
  `kill_tracked_pids`; a deliberate mid-run server kill must not confuse that PID bookkeeping
  or trip the "server script did not complete" path as a false failure. The server dying is
  expected in this scenario — gate on the *client's* signal, not the server's `ScriptComplete`.
- **Don't let a hang look like a pass.** A frozen client that emits nothing must fail via the
  `ScriptComplete` timeout; make sure no scenario accidentally lets an empty/absent log read as
  success.
- **Self-hosted runner secrets.** License activation still needs the `unity_tests` Environment
  secrets ([2026-07_ci-develop-release-pipeline.md](2026-07_ci-develop-release-pipeline.md)
  Pitfalls) — a self-hosted runner does not change that a job without `environment: unity_tests`
  sees empty `UNITY_LICENSE`/`UNITY_SERIAL`.
- **Unity's license server sometimes times out.** It assigns the seat, then the license file download fails
  ("Failed to update license file. Status: 408"). game-ci's test runner counts that as activated, so the editor
  starts without a license: "No valid Unity Editor license found". It first showed on 2026-12-21, with and without
  other jobs running. `.github/actions/unity-editmode` tries again up to 5 times over about 13 minutes, and
  `.github/actions/unity-build` up to 3 times (the builder itself retries the activation for about 12 minutes each
  time). Neither retries a compile error, a failed test or a build that opened the project. Every CI Unity
  step goes through one of the two; `cliVersion` is pinned there so game-ci's licensing changes land on purpose.
- **EditMode and test runs share one Personal seat.** Every game-ci test container reports the same Unity Machine Id,
  and `UNITY_LICENSE`'s `.ulf` fails its machine binding everywhere, so each step
  activates a seat with `UNITY_EMAIL`/`UNITY_PASSWORD` and returns it when it ends. Two jobs at once can leave one
  with "assigned no seat"; the same retries cover it.
- **A fork PR's green EditMode doesn't test a change to the workflow.** The dispatched run uses develop's workflow file,
  so #1952 passed and then broke every PR. Open such a PR from a branch in RE-SS3D/SS3D itself.
- **A job pinned to the self-hosted runner queues until it is back online** (`timeout-minutes`
  starts after assign). `pick_runner` cannot probe the runner (`github.token` gets HTTP 403 listing
  runners), so dispatch `runner=github` to run without it. If GitHub marks the runner offline while
  the systemd unit is still up, restart `github-actions-runner.service` on the runner host.
- **Separate EditMode Library stash.** EditMode uses `Library-editmode`; smoke uses `Library`.
  Sharing would let a failed EditMode discard wipe the warm build cache.
- **Keep downloads out of the job.** The runner's connection can drop packets in
  bursts, and GitHub itself is often slow or returns 5xx. A Unity container with a throwaway home
  re-downloaded every package and failed with `could not be added ... aborted`, so registry
  packages persist via `UPM_CACHE_ROOT`. game-ci forwards only a fixed env list into its
  container, so the composite action puts a `docker` wrapper on PATH that adds the mount and env
  to `unityci/editor` containers only.
- **EditMode imports in its own editor session first.** The stash lacks a PR's new assets, and
  an `AssetDatabase` that imports before them keeps bare `Object` references until the next
  domain reload. A failed run discards its Library, so a re-run hits the same state. The
  workflow therefore runs one `unity-test-runner` step with a filter that matches no test, then
  the real run in a fresh editor.

## Out of scope

- Windows client coverage (harness stays `StandaloneLinux64`, matching current scope).
- The rendered-client and soak-server efforts themselves (Phases 3–4, deferred above).
- Pocket/container round-trip regression (needs a `stop_round` DSL verb + headless
  inventory-state assertion; tracked as a Known gap in
  [Multiplayer testing](systems/networking-session-testing.md)).

## Related docs

- [Multiplayer testing](systems/networking-session-testing.md) — the harness Phases 1–2 extend
- [2026-07_ci-develop-release-pipeline.md](2026-07_ci-develop-release-pipeline.md) — the workflows Phase 0 moves onto the runner
- [2026-07_headless-dedicated-server.md](../archive/architecture/2026-07_headless-dedicated-server.md) — the deferred visual regressions Phase 3 would reopen
- [networking-session.md](systems/networking-session.md), [electricity.md](systems/electricity.md), [area.md](systems/area.md)
