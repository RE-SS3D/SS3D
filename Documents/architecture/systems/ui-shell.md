> Code paths: Assets/Scripts/SS3D/UI/Shell/
> Entry points: UiShellSubSystem, UiLayer, IUiSurface, UiShellAssetCatalog, HudSettings, HudFrame, HudMover
> Status: partial
> Verified: 5bd647ee7 — 2026-12-30

# UI shell

## Overview

Composition root for player-facing UI Toolkit surfaces. `UiShellSubSystem` self-bootstraps one shared `UIDocument`, builds one child `VisualElement` per `UiLayer` (`Hud`, `Overlay`, `Diegetic`, `Modal`, `Debug`) and applies the global token stylesheets once at the root. Surfaces attach into a layer instead of owning a private document. Policy: [agent-first composition](../2026-07_agent-first-composition.md). Effort: [ui-shell-consolidation](../2026-07_ui-shell-consolidation.md), whose non-goals list the later migration phases.

**On the shell today:**

| Surface | Layer | Owner map |
|---|---|---|
| Radial interaction menu, armed overlay | Overlay | [interactions-runtime](interactions-runtime.md) |
| Examine overlay (hover/detail + character paperdoll) | Overlay | [examine](examine.md) |
| Local-speech chips/compose (`LocalSpeechBubbleController`) | Overlay | [chat-audio-screens](chat-audio-screens.md) |
| Comms feed (`CommsFeedController`) | Hud | [chat-audio-screens](chat-audio-screens.md) |
| OOC column (`OocColumnController`) | Hud | [chat-audio-screens](chat-audio-screens.md) |
| Page window (`PaperEditorController` / `PaperEditorView`) | Diegetic | [paper](paper.md) |
| A flashbang's white-out (`Systems/Health/SensesView`) | Diegetic, last in it, so over every panel of the round. A new panel of the round goes in this layer or one below, never in Modal | [screen-effects](screen-effects.md) |
| Lobby shell + Character Creator (`LobbyUiSubSystem`) | Modal | [rounds-lobby](rounds-lobby.md) |
| Bug report dialog + toast (`BugReportSubSystem` / `BugReportView`) | Modal | [rounds-lobby](rounds-lobby.md) (report records) |
| Round-end summary + banner (`RoundEndUiSubSystem` / `RoundEndOverlay`) | Overlay | [rounds-lobby](rounds-lobby.md) |
| Main menu (`MainMenuSubSystem` / `MainMenuView`) | Modal | [main menu](ui-shell-main-menu.md) |
| Dev console, F12 (`DevConsoleHost` / `DevConsoleView`) | Debug | [ingame-console](ingame-console.md) |

**Not migrated yet.** Each still has its own `UIDocument` and path catalog, all rebuilt by **SS3D → Data → Rebuild All UI Catalogs**:

| Surface | Paths + SO | Owner map |
|---|---|---|
| Machine UI | `MachineUiAssetPaths` / `MachineUiAssetCatalog` | [machine-interface](machine-interface.md) |
| Main HUD | `MainHudAssetPaths` / `MainHudAssetCatalog` | [inventory](inventory.md) |
| Storage Panel | `StoragePanelAssetPaths` / `StoragePanelAssetCatalog` | [inventory](inventory.md) |
| Map Editor | `MapEditorSubSystem`'s own `UIDocument` (`MapEditorCanvas.prefab`) hosting `MapEditorView`; palette data in `MapEditorCatalog` (not a UI path catalog) | [map-editor-creative-hooks](map-editor-creative-hooks.md), [tile](tile.md) |
| FPS + ping readout | `UI/MainHud/Components/CornerReadoutView` adds its own `UIDocument` on Main HUD PanelSettings | [inventory](inventory.md) |

The F1 developer window (`UI/MainHud/Dev/DebugMenuView.cs`) also owns a private DDOL `UIDocument`; it uses Main HUD PanelSettings and has not migrated to `UiLayer.Debug`.

The shell's own catalog (`UiShellAssetPaths` / `UiShellAssetCatalog`), the lobby's (`LobbyAssetPaths` / `LobbyAssetCatalog`) and the round-end stylesheet catalog (`RoundEndAssetPaths` / `RoundEndAssetCatalog`) use the same rebuild. `ExamineOverlayAssetCatalog` is a lighter one-off: no `PanelSettings` or document of its own, not a `UiAssetCatalogBase` derivative.

**Bug report dialog** ([sandbox-server.md](../../design/sandbox-server.md) §7): `Systems/BugReports/BugReportSubSystem` self-bootstraps on clients (not batch mode) and attaches `BugReportView`, built from `Content/Systems/UI/BugReport/BugReport.uxml` / `.uss` via `BugReportAssetCatalog` (umbrella rebuild). The warmer v2 colours are scoped to this window, not the shared tokens. F8, a bare `/bug` and the menu's **Report a bug (F8)** open it; the context, round, position and screenshot are frozen first (one frame plus end-of-frame, so the closed Escape menu isn't in the shot). A client sends `BugReportSubmitMessage` and keeps the dialog open until `BugReportResultMessage` arrives (rate-limit refusals keep the text). An own host (or an offline player) saves a zip to `Data/Exports/` (`BugReportBundle`) and gets the saved screen with **Open Report Folder** / **Open GitHub Issue** (`BugReportIssueLink` pre-fills `Bug.yml` or `MapBug.yml`). **SS3D → UI → Preview Bug Report** drives the same view with sample data for each design state.

**Main menu:** [main menu](ui-shell-main-menu.md) replaces the old Launcher UI. `MainMenuSubSystem` attaches it whenever the Launcher scene loads and detaches it when Game loads.

### HUD settings

`UI/Shell/Hud/HudSettings` (Project Settings › SS3D › UI › HUD; `Assets/Settings/HudSettings.asset`, preloaded) is the project-wide HUD layout: a global scale and one per element (50–150 %, multiplied together and on top of the player's UI Scale), Compact storage panels (off by default; owner, 2026-12-16) and the overlap push. Edits show on the next frame in Play.

It also holds the screen sizes (`HudScreenScale` rows; owner, 2026-12-16: the UI was too small at 1440p and too big at 720p): the in-round UI's scale by the screen's height, 0.75 at 720, 1 at 1080, 1.25 at 1440 and 1.75 at 2160, blended between rows and held past the ends. `PlayerDisplayApplier` multiplies it into every registered panel's scale under the player's UI Scale, checking `Screen.height` once a frame (`RefreshScreenScale`), so it reaches the HUD, storage panels, machine screens and the shell's popups. The lobby, the Escape menu's shell and the main menu already fit the screen (`UiReferenceScale`), so they divide it back out (`UiReferenceScale.UserScaleOf`, which reads `ScreenFactor`). Speech bubbles take it too: they hang on the shell's Overlay layer, the same panel, and `LocalSpeechAnchor` turns the head's screen point into panel units. The preview window draws the HUD at it for the chosen resolution.

Each element sits in a `HudFrame`, a screen-sized, pick-through wrapper that applies the scale and carries the push (its `HudMover`) as a translate on itself, so the element's own styles stay untouched. `HudFrame.Zone` scales a positioned zone about its anchored corner and keeps its insets (the five Main HUD zones, the ability bar). `HudFrame.Screen` makes the frame a smaller screen scaled up to fill the real one, for surfaces that lay themselves out over the whole screen in code (the OOC column, the radio feed, storage panels): their sums stay in their own coordinates and their insets scale too. `HudFrame.Moved` tells such a surface when its push changes, so it can fit what's left of the screen (the OOC column's open panel).

`HudLayout` keeps the static elements apart. Once a frame it measures each frame's footprint (the union of what its subtree draws, hover names left out) and places them with `HudOverlapSolver`: the hands and the help/harm toggle are anchored; then, in `HudElement` order, the equipment, vitals and OOC tab move up, the ability bar (top left) down and the alerts left until clear, with an 8 px gap. An element whose way has no room on screen tries the other way, and stays put when neither fits. Radio cards scale but are never moved or in the way. Each open storage panel has its own `HudMover` (pushed up): it moves up off any static element or other panel it lands on, as a translate in its scaled frame's pixels, a later panel yielding to an earlier one; the static elements never move for a panel. A dragged panel folds its push into its own place, holds still under the pointer and goes ahead of the other panels (`HudMover.Settle`, `Prioritize`). Its tether is left out of its footprint. Hidden elements (a ghost's Main HUD, everything under the Escape menu) take no part and keep their move for when they show again; one that appears takes its move at once instead of easing. Each solve also records where each element ended up (also with *Push apart overlaps* off); `HudLayout.TopLimit` gives the lowest bottom edge, gap included, of the elements over a span above a point, storage panels left out, and `HudLayout.Changed` fires when any of them shows, hides or moves, so a surface that grows toward the top edge can stop under them (the OOC column's open panel under the alert chips).

**SS3D → UI → Preview HUD** (`Editor/HudPreviewWindow`) draws the whole HUD on sample data (hands and gear, worn gear, vitals, alerts, the ability bar, radio cards and a banner, speech subtitles over two people and the compose box mid-line, the OOC column open or closed, a backpack panel over the back slot) at 720p, 1080p, 1440p or ultrawide, scaled to fit; HUD settings edits show there live. It marks its frame with `HudLayout.SetScreen`, so pushes stop at the preview's edges and the gap is in HUD pixels, and draws text with the standard generator (an editor window's advanced one can't use the HUD's static fonts).

## Start here

- [Main menu](ui-shell-main-menu.md) — controller, view, server status query, update button
- `Assets/Scripts/SS3D/UI/Shell/UiShellSubSystem.cs` — `TryGetLayer(UiLayer, out VisualElement)` (preferred) / `GetLayer`
- `Assets/Scripts/SS3D/UI/Shell/UiLayer.cs`, `IUiSurface.cs` — layer enum; surface contract implemented by the radial, armed, examine and lobby views
- `Assets/Scripts/SS3D/UI/Shell/Catalog/UiAssetCatalogBase.cs`, `UiCatalogRuntimeLoader.cs` — shared catalog base
- `Assets/Scripts/SS3D/UI/Shell/Animation/PanelAnimator.cs` — shared panel animation: a DOTween open/close with a completion callback (the radial menu)
- `Assets/Scripts/SS3D/UI/Shell/UiMotion.cs` + the "Motion" section of `Tokens/ui-controls.uss` — the menu screens' motion on USS transitions: `Enter` (`.ui-enter` then `.ui-enter--in` a frame later, with `--left` / `--right` / `--scale` variants), `Stagger`, `Pulse` (toggles `.ui-pulse--on`), `Flash`. Durations: 0.12 s hover or press, 0.24 s an element easing in, 0.35 s a panel. Used by the main menu, Settings, the lobby and the character window
- `Assets/Scripts/SS3D/UI/Shell/Hud/` — [HUD settings](#hud-settings): `HudSettings` (the asset), `HudScreenScale` (a screen-size row), `HudFrame` (scale wrapper), `HudMover` (one pushed element: footprint, direction, eased translate), `HudLayout` (measures, solves once a frame), `HudOverlapSolver` (the sums); `Editor/HudPreviewWindow.cs` (the whole HUD on sample data)
- `Assets/Scripts/SS3D/UI/Shell/UiReferenceScale.cs`, `UiSelect.cs` — the bible-reference layout scale and the in-panel select (no `DropdownField` under a scaled root)
- `Assets/Scripts/SS3D/UI/Shell/Binding/UiBinderBase.cs` — scaffolded binder base with no consumers yet
- Tokens: `Assets/Content/Systems/UI/Tokens/`, `Assets/Content/Systems/UI/MachineInterface/Tokens/`
- `Assets/Scripts/SS3D/Systems/BugReports/BugReportSubSystem.cs` (host: entry points, capture, send/save), `BugReportView.cs` (presentation), `BugReportModel.cs` (frozen context, metadata rows), `BugReportBundle.cs` (local zip, issue link)
- `Assets/Scripts/SS3D/Editor/BugReportPreviewWindow.cs` — editor preview of `BugReportView` with sample data
- `Assets/Scripts/SS3D/UI/Shell/BugReport/BugReportAssetPaths.cs` — bug report asset paths and Resources name

## Extension points

- New UI is UITK only. Resolve the shell with `SubSystems.Get<UiShellSubSystem>()`, attach via `TryGetLayer`, and implement `IUiSurface`. The effort doc's agent checklist covers the steps.
- A surface that needs its own asset catalog derives from `UiAssetCatalogBase` and registers with `UiCatalogBuilderKit` and the umbrella rebuild menu ([editor-tooling-tiers](../2026-07_editor-tooling-tiers.md)), not a per-surface MenuItem.
- `UiShellSubSystem` creates the document itself, so Boot and Game scenes need no `UIDocument` host.
- A screen-space host with its own `PanelSettings` calls `PlayerSettingsSubSystem.RegisterUiPanel` or UI Scale never reaches it; `LobbyUiSubSystem` registers the shell's shared panel.
- A new static HUD element goes in a `HudFrame` (`Zone` or `Screen`), with its own `HudElement` value and `HudSettings` percentage; pick its `HudPush` by where it can give way. A part that moves on its own inside a frame (a storage panel) takes a `HudMover` instead, and adds it to `HudPreviewWindow`'s sample.
- An ability's button is never a surface of its own: it goes on the ability bar through an `IAbilitySource` ([abilities](abilities.md), [main-hud.md](../../design/main-hud.md) §8a). The bar and the ghost jump picker live in `UI/MainHud/Abilities/` (`AbilityBarUiSubSystem`, Hud layer).
- The admin inspector panel is its own self-bootstrapping host on the Hud layer (`UI/AdminInspector/`, `AdminInspectorUiSubSystem`; [admin-inspector](admin-inspector.md)), with a catalog in the umbrella rebuild.
- Debug tools: register a named tool through `Core/Debugging/DebugTools.Get(DebugToolNames.X)`, subscribe/unsubscribe `Invoked`, and set `IsOn` for toggles. The F1 window lists available tools in Editor/development builds; do not add per-tool keys. Remaining host work: [TECH_DEBT §1.13](../TECH_DEBT.md#113-debug-tools-centralized-ui-host-consolidation-remains).

## Pitfalls

- **`PanelSettings` are constant *pixel* size.** Constant physical size multiplies in the desktop's scaling (`Screen.dpi` / 96) on top of the screen-size factor and UI Scale: a 4K TV at Windows' 300 % drew the HUD three times too big, and the smallest UI Scale couldn't undo it (playtest, 2026-12-30). `PanelScaleAuditTests` guards it.
- **UI Toolkit font assets are static atlases.** A dynamic atlas rewrites its asset with every new glyph drawn, which churned git after each play session. `SS3D → Build → Bake Static UI Fonts` (`UiFontBaker`) bakes every `FontAsset` under `Assets/Content/Systems/UI` with `UiFontFallbacks.Characters` and records its source font; at runtime `UiFontFallbacks` adds an unsaved dynamic fallback for anything else (chat in other scripts). After adding a UI font asset or a character your UI uses, run the bake and commit the result.
- USS does not support `:first-child` / `:last-child`; sibling spacing requires explicit modifier classes. Unsupported selectors are ignored and leave unwanted edge margins.
- **`Application` inside `SS3D.*` namespaces resolves to the `SS3D.Application` namespace**, not `UnityEngine.Application`, in assemblies that reference it (`SS3D.Systems`, `SS3D.Editor`). Write `UnityEngine.Application.…` there.
- **Inside a screen `HudFrame`, screen pixels aren't the surface's pixels.** A sum that mixes `evt.position` or `worldBound` with `style.left`/`top` goes through `WorldToLocal` (`StoragePanelView`'s drag and tether, `OocColumnView`'s tab drag).
- **A zone `HudFrame` owns its zone's `scale` and `transform-origin`.** Animate a child, never the zone's own scale.
- **A HUD footprint is everything that draws.** A label that shows on hover and hangs outside its element needs `HudFrame.FootprintIgnoreClass`, or it pushes neighbours while it shows. Worse is a part drawn toward something the push moves away from: a storage panel's tether reaches the slot, so counting it made each push lengthen the tether and push again, and the panel ran up the screen. The known ones (slot, gear switch, Expand toggle and vitals names) are listed in `HudLayout.IsIgnored`.
- **Documents on one `PanelSettings` stack by `sortingOrder`, and at a tie the later one wins.** The storage panels' document sat at 0 like the shell's, so the interaction menu, examine and the Search view opened behind an open bag (playtest, 2026-12-26). Main HUD is -10, storage panels -5, the shell 0. What must show over both (the drag ghost) attaches to the shell's Overlay layer.
- **A modal surface's scrim must take picks.** The bug report scrim was `picking-mode="Ignore"` in the fixture; on the shared document that lets clicks fall through to the lobby shell underneath.

- **Per-frame FishNet lookups on the main menu:** `InstanceFinder` logs and rescans scenes on every miss when no `NetworkManager` exists yet. Surfaces that poll each frame (bug report, lobby) check `NetworkManager.Instances.Count > 0` first.
- **White text-input rectangles on Linux:** rounded input borders can render the clipped contents solid white even when their resolved background colours are correct. Keep bug-report inputs square (`border-radius: 0`); see the [lobby rendering pitfall](rounds-lobby.md#pitfalls). Check runtime screenshots, including typed text.

## Tests

- HUD layout: `HudOverlapSolverTests` (EditMode: anchored stays, pushed clears with the gap, falls back the other way, stays when neither fits, chains, a storage panel clears the HUD and another panel).
- Bug report: `BugReportTests` (EditMode: rate limit, text, bundle, issue link, log tail); the sandbox pilot opens the dialog in the host, checks badge/round/map option, saves a bundle and checks its entries (screenshots `sandbox-bug-report-dialog`, `sandbox-bug-report-saved`). The graphical remote pilot types and sends a report through the real client/server broadcasts, checks the server-attributed JSONL and reduced JPEG, then reopens the dialog to check cooldown and draft entry. **SS3D → UI → Preview Bug Report** covers each design state; its actions are inert.

## Depends on / Used by

- **Depends on:** [inputs](inputs.md) (`InputInterface` document registration), `PlayerSettingsSubSystem` (UI Scale; [2026-10_player-settings](../2026-10_player-settings.md))
- **Used by:** every surface in the tables above; [machine-interface](machine-interface.md) and the Main HUD once migrated

## Related docs

- [2026-07_ui-shell-consolidation.md](../2026-07_ui-shell-consolidation.md)
- [2026-07_agent-first-composition.md](../2026-07_agent-first-composition.md)
- [mi-path-catalog](../../archive/architecture/2026-07_mi-path-catalog.md) (archived) — the first path-catalog wedge
- Design (read-only): [main-hud.md](../../design/main-hud.md), [lobby.md](../../design/lobby.md)
