> Goal: Anyone can download a release, join a server that's always up, play a round and come back, and testers can build the stations we play on
> Status: in-progress
> Depends on: —
> Current focus: T4 a stable, smooth session on every client; T7 the last part of the map lifecycle
> Roadmap: Playing together — Download a release, join a server that's always up, and build your own station
> Pillars: enabler for every goal above; pillar 5 for the testers who build maps

# Playing together

## Playable definition

An **enabler**: it serves the four gameplay gates by putting them in front of players. **Done when** a stranger downloads the latest release, joins the always-on server from the main menu, plays a round and stays for the next one, with no setup and no help. A station built by someone outside the project is one of the maps they play on.

**Playtests are routine, not a goal.** Public playtests happen regularly on whatever the latest release holds. Each is followed by a look at its telemetry and logs, and what it turns up becomes GitHub Issues. A slice may wait for a playtest to check something, but no gate ends with one.

## Dependency tree

```mermaid
flowchart TD
  finish[Anyone_can_join_and_stay]
  rel[T1_Releases]
  join[T2_Joining]
  srv[T3_Servers]
  stable[T4_Stability_and_telemetry]
  admin[T5_Admin_tools]
  editor[T6_Map_editor]
  maps[T7_Maps_from_testers]
  list[T8_Server_list]
  finish --> join & srv & stable & maps
  join --> rel
  srv --> rel
  maps --> editor
  editor --> rel
  list --> srv
```

## Slices

| Id | Name | Status | Rows | Links | Player view |
|----|------|--------|------|-------|-------------|
| T1 | **Releases and updates** | shipped | — | [2026-07_ci-develop-release-pipeline.md](../architecture/2026-07_ci-develop-release-pipeline.md); [2026-10_game-versioning.md](../architecture/2026-10_game-versioning.md) | There's always a build to download, and it updates itself without losing your maps |
| T2 | **Joining** | shipped | — | [ui-shell-main-menu](../architecture/systems/ui-shell-main-menu.md); [2026-10_player-settings.md](../architecture/2026-10_player-settings.md) | Paste an address once, then join in one click; sound and graphics settings stay set |
| T3 | **Servers that are always up** | shipped — a Nuke Ops server and a sandbox server, hosted outside this repo | — | [rounds-lobby](../architecture/systems/rounds-lobby.md); [2026-11_sandbox-server.md](../architecture/2026-11_sandbox-server.md) | A server that runs rounds day and night, and a sandbox where everyone can build |
| T4 | **Stability and telemetry**: done when a public session of a dozen players has no kicks, no stuck rounds and no client hitch over half a second | partial — servers and clients report performance and traffic; left: hitches on clients and traffic to slow connections | — | [networking-session](../architecture/systems/networking-session.md); [logging](../architecture/systems/logging.md); [2026-07_atmos-client-visualization-sync.md](../architecture/2026-07_atmos-client-visualization-sync.md) | Full rounds with a full server that stay smooth (some hitches remain) |
| T5 | **Admin tools** | partial — round control, disk recovery and permissions work; left: the rest of the inspector | — | [admin-inspector](../architecture/systems/admin-inspector.md); [2026-12_admin-inspector.md](../architecture/2026-12_admin-inspector.md) | Admins can see what's going on and unstick a round |
| T6 | **Map editor** | partial — the editor, its Atmos and Power views and Map Check are in releases; left: hand tests of the Room tool and floor paint | — | [map-editor-creative-hooks](../architecture/systems/map-editor-creative-hooks.md); [map-editor-systems-views](../architecture/systems/map-editor-systems-views.md); [creative-mode.md](../design/creative-mode.md) | Build your own station inside the game and play on it right away |
| T7 | **Maps from testers** | partial — a tester's `Firststation` ships with the game; left: the last part of the map lifecycle | — | [2026-12_map-lifecycle.md](../architecture/2026-12_map-lifecycle.md); [persistence](../architecture/systems/persistence.md) | Hand in your station, and it can become one of the maps everyone plays |
| T8 | **Server list** | partial — the project's own servers are listed in every build; left: a list kept outside the game, so a change needs no release | — | [main-menu.md](../design/main-menu.md) | Find a server in the game instead of on Discord |

## Explicitly deferred

- Player accounts and real authentication ([player-accounts.md](../design/player-accounts.md)).
- Uploading maps to a server, which needs accounts, and native file dialogs.
- Automatic deployment of new builds, and persistence across server restarts.
- A Windows dedicated server: servers run on Linux.
- Build caps on the sandbox server, until it's listed publicly.
- A Builder gamemode, per-door access overrides and an in-game mapping tutorial ([creative-mode.md](../design/creative-mode.md) §15).

## Maintenance

When work ships, run `update-system-docs`: update the slice status here, the header **Current focus**, and [INDEX.md](INDEX.md) if the focus moved, then run `python3 Tools/generate_roadmap.py`. Playtest findings are GitHub Issues, not slices.
