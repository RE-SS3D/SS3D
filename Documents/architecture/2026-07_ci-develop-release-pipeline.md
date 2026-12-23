> Implements: Documents/architecture/systems/networking-session-testing.md (CI), Documents/archive/architecture/2026-07_headless-dedicated-server.md
> Touches systems: networking-session
> Status: shipped

# CI develop-release pipeline (Jul 2026)

## Goal

Give the project a path from a known commit to a downloadable **Windows** player zip
(self-host via `Builds/*.bat`), with optional secondary Linux client/server artifacts.
Default **manual** dispatch is a numbered **stable** `vX.Y.Z` release with Windows + Linux
client/server (Linux is forced on, since both client updaters follow stable releases).
`tag_suffix` test cuts stay Windows-only prereleases unless `build_linux` is set. EditMode and
multiplayer smoke are **opt-in** — day-to-day cuts should not pay for
gates/`StandaloneLinux64` that `editmodetestrunner.yml` / `multiplayer-smoke-test.yml`
already cover separately. A **nightly dispatch** (04:00 UTC) always builds Windows + Linux
client + Linux dedicated server and publishes a floating `develop-nightly` prerelease, then
starts the nightly PlayMode and smoke run, whose smoke tests that Linux build.
Not triggered on every develop merge (license cost + release spam at high PR volume).

## Shipped

### Workflow: `.github/workflows/develop-release.yml`

**Triggers:** `workflow_dispatch` only. The nightly is started by an external dispatcher at
04:00 UTC via `workflow_dispatch`.
`concurrency: develop-release` / `cancel-in-progress: false`.

**Nightly (automated or manual `tag_suffix=nightly`):** forces `build_linux=true`, `skip_release=false`, EditMode/smoke off,
`tag_suffix=nightly` → tag `develop-nightly` (overwritten each night). The tag is explicitly
moved to the built commit before publication; a missing tag/release is recreated.
Once the Linux build is done, the `nightly-tests` job dispatches `multiplayer-smoke-test.yml` with
`nightly: true` and `build_run: <this run>`; its smoke downloads `develop-release-linux-builds` instead of
building again (owner, 2026-12-17: the two builds were the same `BuildBothForCi` an hour apart). A failed
Linux build still dispatches it, without `build_run`, so PlayMode runs and smoke builds for itself.

GitHub's `schedule` trigger is deliberately not used: it was delayed by hours and sometimes
dropped entirely. The external dispatcher runs at 04:00 UTC and is idempotent — it skips if a
nightly already exists for the day — so a missed slot is caught up when the dispatcher is next
available. To recover a missing nightly immediately, run
`gh workflow run develop-release.yml --ref develop -f tag_suffix=nightly`.
This uses the same full-platform flags and nightly title as an automated run. It remains a
prerelease and is excluded from stable client updates. Check the run and all three release assets
afterward.

**Inputs (manual; defaults favour a fast Windows cut):**

| Input | Default | Effect |
|-------|---------|--------|
| `build_linux` | `false` | When true, also build Linux dedicated server + client and attach Linux zips. |
| `run_editmode` | `false` | When true, EditMode job runs first and must pass before player builds. |
| `run_smoke` | `false` | When true, after Linux builds run smoke scenarios (needs `build_linux`). |
| `skip_release` | `false` | When true, skip Windows build and GitHub prerelease (Linux-only if `build_linux`). |
| `version_bump` | `auto` | Release bump level; `auto` derives it from signals — see [2026-10_game-versioning](2026-10_game-versioning.md). |
| `tag_suffix` | _(empty)_ | Unversioned test cut tagged `develop-<suffix>`; `nightly` forces the full nightly path. |
| `runner` | `self-hosted` | `self-hosted` / `github` — the self-hosted runner, or GitHub-hosted `ubuntu-latest`. |

**Jobs:**

1. **Prepare** — resolve schedule vs dispatch flags; compute the game version with
   `Tools/versioning/next_version.py` (full-history checkout; [2026-10_game-versioning](2026-10_game-versioning.md));
   set `runs_on` / `self_hosted` for build jobs: the self-hosted runner unless `runner: github` (no online probe).
   Both builder steps pass `customParameters: -ss3dVersion <version>`.
2. **EditMode** (opt-in) — same `game-ci/unity-test-runner@v4` / `6000.3.28f1` pattern as
   `editmodetestrunner.yml`, including secret preflight and `environment: unity_tests`.
   Skipped when `run_editmode` is false (always skipped on nightly).
3. **Linux build** (nightly, or opt-in via `build_linux`) — **one** `unity-builder` step with
   `ClientAndServerBuildScript.BuildBothForCi` (avoids a PackageCache race on the self-hosted runner from two
   sequential builder sessions). `versioning: None`. Unity 6 Linux binaries are
   `SS3D-Server` / `SS3D-Client` (no `.x86_64` suffix). On the self-hosted runner: restore/save the shared
   `~/.cache/ss3d/Library` stash + `runAsHostUser: true`.
4. **Smoke** (opt-in step on the Linux job) — harness scenarios when `run_smoke`; logs uploaded.
5. **Windows client** — default manual path and always on nightly; `StandaloneWindows64`
   (`buildName: SS3D`). Same Library stash / `runAsHostUser` when self-hosted. Not
   smoke-tested on Windows. Skipped when `skip_release` is set.
6. **Prerelease** — primary zip `SS3D-Windows-<tag>.zip` with layout:
   `Update_SS3D.bat`, `Update_SS3D.ps1`, `.ss3d-release.json`, `TESTERS.md` and `README.txt`
   beside `Game/SS3D.exe` (its main menu hosts and joins; there are no launch scripts), plus fixtures
   `Game/Config/` (`network.json`, and `permissions.txt` copied from the tracked `permissions.default.txt`, since the live file is gitignored), and `Game/Data/Maps/Official/`
   (only the `station` and `dev` maps of `maps.json`, with `official.json`: the list plus each file's sha256 and every earlier revision's from git history, so the release job checks out with `fetch-depth: 0`; via `Tools/maps/manifest.py package`, which refuses a folder that disagrees with the list). `Game/Data/StationTemplates/` is the player's own maps and ships only the `ministation.json` placeholder that installed updaters require ([map lifecycle](2026-12_map-lifecycle.md)). Copied from git-tracked [`Builds/Game/`](../../Builds/Game/) (Unity does not pack these;
   `Paths.cs` reads them from the folder holding the player binary). Never ships `Data/ServerMeta/` (runtime).
   Linux zips use the same shape when Linux was built: `SS3D-Linux-Client-<tag>/` holds
   `update_ss3d.sh`, `update_ss3d.py`,
   `.ss3d-release.json`, `TESTERS.md`, `README.txt` and `Game/` (binary `SS3D-Client`);
   `SS3D-Linux-Server-<tag>/` holds `start_ss3d_server.sh` and `GameServer/` (`SS3D-Server`).
   `*_BurstDebugInformation_DoNotShip` is stripped from every zip. Tag `vX.Y.Z` (manual release, at the built commit), `develop-nightly`
   (schedule) or `develop-<tag_suffix>`. Numbered `vX.Y.Z` releases (0.x included) are stable
and become GitHub's Latest; nightlies and `develop-*` cuts are prereleases.

### Windows release updates

`Builds/Update_SS3D.bat` invokes the adjacent PowerShell 5.1 script. It selects the highest
published **stable** `vMAJOR.MINOR.PATCH` release, ignoring drafts, prereleases and nightlies.
Numbered releases publish as stable, so they reach the update channel immediately. To hold one
back, mark it as a prerelease in GitHub; clearing the flag later promotes that exact artifact.
`-CheckOnly` checks without downloading; a newer installed version is never downgraded.
The main menu's **Update and restart** runs `Update_SS3D.ps1 -WaitPid <game pid> -Restart` in a
visible console and quits: the script waits up to a minute for the game to exit, updates, then
starts `Game/SS3D.exe` (also after a failure, once Enter is pressed, so the old build reopens).

Updates require all SS3D processes closed. The script locks the installation against concurrent
updates, downloads and checks GitHub's SHA-256 digest, checks archive paths and required files,
and stages beside the installation before swapping `Game/`, the updater, guides and metadata.
PowerShell 5.1 cannot create paths over Windows' MAX_PATH (259 characters per file), so staging
names stay short (`.ss3d-update-<8 hex>\x\`). Before unpacking, the script checks every archive path
under both the staging folder and a future `.ss3d-backups/<id>/`, and refuses with "move SS3D to
a shorter folder such as C:\SS3D" instead of failing halfway through. On the release side, the
Windows packaging step fails if any path inside the release is over 130 characters and lists
each one. Addressables names its built-in and monoscript bundles with the custom prefix `ss3d`,
because the default 32-hex project hash pushed them to 145 characters.
Launch scripts left by releases before the main menu replaced them move into the backup.
`Game/Config`, local data and logs carry forward. `.ss3d-release.json` records tag and shipped
map hashes so unchanged bundled maps refresh while custom maps survive. A bundled name always
ends up holding the new release's map: a local map that differs from it is kept beside it as
`<map> (local copy).json` and named in the updater output. Leaving the local map in place hid the
new Firststation from v0.26.0 installs. Older downloads without metadata follow the same rule.
Player settings in Unity's persistent-data directory are untouched. `Update_SS3D.ps1` is
swapped along with the game, so updater fixes reach existing installs; `Update_SS3D.bat` is
never replaced, because cmd reads a running batch file line by line.

Each update retains a complete previous installation under `.ss3d-backups/<id>/`; launch its
`Game/SS3D.exe` to roll back with its pre-update local data. Later edits stay in the newer
installation. Only that previous installation is kept: after a successful update, older
backups are deleted (n-1 retention; each is a full player). Each move in the swap retries
for 15 seconds, because Windows refuses to move a folder another program is using; a lasting lock
fails with the names of programs running from that folder and what to close. Moves go through
.NET's all-or-nothing `Directory.Move`, never `Move-Item`, which in PowerShell 5.1 falls back to
moving files one by one and could leave `Game` split. A caught swap failure
restores the original and removes its download; an interrupted swap or failed restore leaves
staging/backup files for manual recovery. A successful update also removes `.ss3d-update-*`
staging left by earlier failures.

`Tools/updater/test-update.ps1` uses temporary fixtures and mocked downloads, with no Unity or
network dependency. `.github/workflows/updater-tests.yml` checks relevant PRs on Windows
PowerShell 5.1; `develop-release.yml` also requires that test job before publishing.
`updater-e2e.yml` covers a native Windows download/update and launches both the updated game
and the backup ([Tools/updater/README.md](../../Tools/updater/README.md)).

### Linux client release updates

`Builds/update_ss3d.sh` invokes the adjacent Python 3 standard-library helper,
`update_ss3d.py`. It follows the same stable-only selection, map-hash metadata, local-data
preservation, `.ss3d-backups/` n-1 rollback and self-update contract as Windows
(`update_ss3d.py` is replaced, the `update_ss3d.sh` launcher stays). Linux uses `flock` for the installation lock and reads `/proc/*/comm`
before downloading and before swapping to refuse running `SS3D-Client` / `SS3D.x86_64`
processes; it never signals them, and launches the client only with `--restart`. The main menu
runs it detached with `--wait-pid <game pid> --restart`, logging to `update.log` in the release root. It rejects archive symlinks/special files and
path traversal, refuses links in local data, preserves native helper execute bits and ensures
the player is executable. Caught swap failures (including Ctrl+C) restore
the old installation; interrupted/failed restoration retains staging and backup directories.

Only Linux **client** zips include the updater and metadata. A stable release without its
matching Linux client asset is refused safely, which is why numbered releases always build Linux. The dedicated
server remains manually deployed, as before.

`python3 -B Tools/updater/test_update_linux.py` covers stable selection/promotion and pagination,
download/hash/asset refusal, process and concurrent-update refusal, data preservation, native
permissions, rollback and unsafe archives using temporary fixtures. Both updater CI workflows
gate publication on this suite. A packaged update followed by real client/backup launch remains
a manual release check.

### Related workflow changes

- `multiplayer-smoke-test.yml` — label-gated PR (branches of this repository only) + `workflow_dispatch`
  (`pr: <number>` for a fork PR a maintainer has read) + nightly, started by the nightly release (`nightly: true`, `build_run`);
  self-hosted runner + `BuildBothForCi`, except the nightly, whose smoke runs on the release's Linux build. Prefer this (or `build_linux` + `run_smoke` on develop-release)
  when you need a smoke gate.
- `editmodetestrunner.yml` — PR EditMode on GitHub-hosted `ubuntu-latest`, which runs several PRs at once (a cold
  import, ~10 min in all, 2026-12-08); the nightly and branch dispatches on the self-hosted runner. `runner:` on a
  dispatch overrides either. PRs from forks only get a notice job; a maintainer runs them with `pr: <number>`, and `trusted-pr-editmode.yml` does that dispatch automatically when the author has write access here or has had a PR merged here before. Every PR run reports the required `EditMode` status on the PR head; `editmode-docs-only.yml` passes it for docs-only PRs. Prefer this (or `run_editmode: true` on develop-release) when you
  need an EditMode gate on a cut.
- `main.yml` (Automated Build) — **removed**; Windows prereleases go through
  `develop-release.yml`. Upstream milestone/project YAML deleted (`23b75ad36`); ghost
  registrations for `AddToRoadmap.yml` and old `testrunner.yml` **disabled** in the repo
  Actions settings (`gh workflow disable`) so they no longer fail on pushes.

## Pitfalls recorded for operators

- **Player zips must seed `Config/` + `Data/Maps/Official/` next to the binary.** Symptom on
  `develop-f1c9476` Windows: starts, empty `Game/Data/`, no `Config/`, host log
  `No station templates found to load` — Addressables were fine. Cause: release staging
  copied only the Unity player + bats; `Paths.GetPath(GamePaths.Config|Data)` resolves beside
  the player binary (it was CWD-relative while launch scripts existed). Fix: `seed_cwd_data` in
  `develop-release.yml` from tracked `Builds/Game/Config` + the maps `maps.json` ships, into `Data/Maps/Official/` (legacy `Tilemaps/` retired 2026-12).
  Do not ship `Data/ServerMeta/` (gitignored runtime envelope preferred over `permissions.txt`).
- **Host must give the local client a loopback address.** `ResetOnBuiltApplication` clears
  `ServerAddress`; Host without `-ip=` used to DNS-resolve empty → `fe80::…` and drop the
  session after WorldReady (Wine reproduces hard). See networking-session pitfalls; code now
  defaults an empty Host address to loopback.
- **`upload-artifact` drops the exec bit.** v0.1.0's Linux zips shipped `SS3D-Client` /
  `SS3D-Server` as `-rw-r--r--` under `build-linux/Game/StandaloneLinux64/`. Staging now
  `chmod +x`es the binary and scripts before `zip` (which keeps Unix modes); the scripts also
  `chmod +x` the binary themselves.
- **The lobby change log needs git inside the game-ci container.** v0.1.0 (GitHub-hosted) shipped
  without `BuildInfo.json`: the container runs git as root against a runner-owned checkout
  ("dubious ownership") and the build jobs cloned at depth 1. `BuildInfoGenerator` now passes
  `-c safe.directory=*`, the build checkouts use `fetch-depth: 0`, and a step after each build
  warns when the file is missing or empty.
- **License secrets live on the `unity_tests` Environment.** Jobs without
  `environment: unity_tests` see empty `UNITY_LICENSE` / `UNITY_SERIAL` even when EditMode is
  green (the old `main.yml` hit this before Environment was wired).
- **Keep game-ci `versioning: None`.** The version comes from `-ss3dVersion` + `BuildInfoGenerator`
  ([2026-10_game-versioning](2026-10_game-versioning.md)); game-ci `Semantic` also trips on
  upstream's letter-suffix tags (`Failed to parse git describe output`).
- **Do not use `ClientBuildScript` for Windows** — it hardcodes `StandaloneLinux64`; Windows
  uses the default game-ci build method.
- **Default manual prereleases are unproven by EditMode/smoke/Linux.** Trust PR/`develop`
  EditMode CI and opt into `build_linux` + `run_smoke` (or `multiplayer-smoke-test.yml`)
  when you need a gated cut. Nightly includes Linux binaries but still skips EditMode/smoke.
- **Windows is not multiplayer-smoke-tested.** Even with `run_smoke`, trust is “same commit as
  green Linux smoke.”
- **Unity 6 Linux binary names have no `.x86_64` suffix.** Smoke/`chmod` must use `SS3D-Server`
  / `SS3D-Client` (local Editor menus still write `SS3D.x86_64` via hardcoded paths).
- **Skipped optional jobs cascade unless dependents use `always()`.** EditMode and Linux are
  often skipped on manual dispatch; every downstream job (`build-windows`, `release`) must use
  `always()` and then check `needs.*.result == 'success' || 'skipped'` as appropriate.
- **Ghost workflows after rename/delete stay `active` until disabled.** Deleting YAML is not
  enough — `gh workflow disable <id|path>` or the Actions UI. `testrunner.yml` and
  `AddToRoadmap.yml` were disabled after their files were removed.
- **An offline self-hosted runner queues jobs until it returns.** There is no online probe: `github.token`
  cannot list repo runners (HTTP 403). Dispatch with `runner: github` to build without it; job
  `timeout-minutes` does not cover queue wait.
- **`updater-e2e.yml` needs two stable releases on this repository** (previous → latest). With fewer,
  `Tools/updater/e2e-windows.ps1` skips with a notice. After the 2026 move its first real run is
  v0.17.2 → the release after it.

## Out of scope

- Auto-trigger on every `develop` push (nightly dispatch only).
- Windows dedicated-server build / Windows smoke harness.
- Wiring `known_unity_noise` into the harness fail gate.

## Related docs

- [Multiplayer testing](systems/networking-session-testing.md)
- [2026-07_headless-dedicated-server.md](../archive/architecture/2026-07_headless-dedicated-server.md)
- [2026-07_multiplayer-testing-self-hosted-ci.md](2026-07_multiplayer-testing-self-hosted-ci.md)
- [networking-session.md](systems/networking-session.md)
