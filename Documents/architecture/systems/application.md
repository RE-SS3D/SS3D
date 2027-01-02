> Code paths: Assets/Scripts/SS3D/Application/, Assets/Scripts/SS3D/Systems/Bootstrap/
> Entry points: ApplicationInitializerSubSystem, SystemsBootstrap, ApplicationSettings
> Status: partial
> Verified: 1e18e5ae4 — 2026-12-01

# Application

## Overview

App bootstrap and startup initialization. `ApplicationInitializerSubSystem` is DDOL via `SystemsBootstrap` (created last so listeners Awake first). Its `OnStart` raises `ApplicationPreInitializing` (command-line args applied), `ApplicationInitializing` (`SceneSubSystem` loads the first scene), optional Discord init, then `ApplicationInitialized`. Boot/Game are thin launch pads ([agent-first composition](../2026-07_agent-first-composition.md) follow-on (a) shipped).

`ApplicationSettings` (Coimbra project settings, `SS3D/Core`) holds Discord, SkipIntro, ForceLauncher and the automation `TestScriptPath`; built executables reset them via `ResetOnBuiltApplication` before command-line args apply. `MultiplayerPlayModePlayer` says which MPPM player this editor is, which `smoke:` script its tag asks for, and whether the toolbar's Quickplay button started this Play Mode (`IsQuickplay`, `QuickplayMap`, `QuickplayRole`).

**Quickplay (editor):** the green **Quickplay** button on the left of the main toolbar (`Editor/QuickplayTool.cs`), with a map dropdown and a role dropdown (`Editor/QuickplayRoleTool.cs`) beside it. The button raises a `SessionState` flag, swaps Boot in as the play mode start scene for that run, and enters Play Mode; Stop (the same button) or leaving Play Mode puts the start scene back. The boot then skips the intro and main menu whatever the settings and toolbar toggles say, and `SystemsBootstrap` creates `QuickplaySubSystem`, which makes the process the host, readies the local player, starts the round and skips the warmup. The dropdown's map (an `EditorPrefs` value; empty is the default map) reaches the server like a `-map=` flag, through `ServerSettingsService`. The role dropdown lists every role in `RolesAvailable`; the button hands the pick to its run in `SessionState`, and `QuickplaySubSystem` passes it to `RoleSubSystem.ForceRole`, which beats job preferences and full slots. Default leaves the preferences alone.

## Start here

- `Assets/Scripts/SS3D/Application/ApplicationInitializerSubSystem.cs` — startup event sequence
- `Assets/Scripts/SS3D/Application/Events/` — `ApplicationPreInitializing`, `ApplicationInitializing`, `ApplicationInitialized`
- `Assets/Scripts/SS3D/Application/ApplicationSettings.cs` — app-wide settings; `ActiveTestScriptPath` = `-testscript=` or the MPPM tag
- `Assets/Scripts/SS3D/Application/MultiplayerPlayModePlayer.cs` — MPPM player name, virtual-player check, `smoke:` tag script path, `IsQuickplay`
- `Assets/Scripts/SS3D/Systems/Bootstrap/SystemsBootstrap.cs` — owns ApplicationInitializer + other process-wide services
- `Assets/Scripts/SS3D/Systems/Testing/QuickplaySubSystem.cs` — what the Quickplay play mode does once the session starts
- `Assets/Scripts/SS3D/Editor/QuickplayTool.cs` — the toolbar's Quickplay button and map dropdown (`QuickplayRoleTool.cs`: the role dropdown); `ToolbarStyle.cs` is the colours and drawn icons the SS3D toolbar tools share

## Extension points

- New process-wide services: register in `SystemsBootstrap` before `ApplicationInitializerSubSystem`, not Boot YAML.
- New app setting: add to `ApplicationSettings` and clear it in `ResetOnBuiltApplication` if it must not leak from the editor asset into builds; command-line parsing lives in `SS3D/CommandLine/`.

## Pitfalls

- **Boot storm if offline reloads Boot after Online.** Session owner arms Empty — see [networking-session](networking-session.md).
- **PlayMode tests start in the Test Runner's `InitTestScene<guid>`.** `SystemsBootstrap` must not cold-start there: `SceneSubSystem` would load Intro over the runner's scene and no test starts. The bootstrap waits for the first other scene (the tests load Boot themselves). The MCP test runner enters Play Mode without a domain reload, so the handler is cleared on `SubsystemRegistration`.
- **Listener order:** anything that subscribes to ApplicationPreInitializing / ApplicationInitializing must exist before ApplicationInitializer.OnStart — bootstrap creates ApplicationInitializer last in the AfterSceneLoad batch.
- **Only the Quickplay button and recordings run Quickplay:** the Play button and scripts that call `EditorApplication.EnterPlaymode` don't raise its flag, so they play the normal boot. `RecordingRun` (the `record-validation` skill) raises it itself, with `-map=` and `-port=` on the Editor's command line, and never takes the picked role.

## Tests

- PlayMode `GeneralTests/PlayModePrerequisites.cs` (`HostSession_ReachesLobby`) runs the real bootstrap; MPPM smoke runs via [networking-session-testing](networking-session-testing.md).

## Depends on / Used by

- **Depends on:** [core-subsystems](core-subsystems.md), [logging](logging.md)
- **Used by:** all systems at startup; `ApplicationSettings` read by [scene-management](scene-management.md), command line, automation and intro

## Related docs

- [2026-07_agent-first-composition](../2026-07_agent-first-composition.md)
- [2026-07_session-world-lifecycle](../../archive/architecture/2026-07_session-world-lifecycle.md)
- [INDEX.md](../INDEX.md)
