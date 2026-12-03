# Agent guide — SS3D

Instructions for AI agents working in this repository.

This file inlines the **tripwires** — the mistakes that are high-frequency, high-cost, or silent, and that you must not make even on a first read. Everything else — doc layers, header blocks, section order, authoring rules — lives in [Documents/SKILL.md](Documents/SKILL.md), which is canonical. Read it before writing anything under `Documents/`. When in doubt about *where* something goes, SKILL.md decides; this file only tells you what to never do and where to start.

## Session start: check the last nightly

Run `gh issue list --label nightly-failure --state open` (and `--label weekly-failure` before UI or session work). An open issue means develop is already red: read it before you blame your change for a failure it lists, and don't add to a tier that is over its budget. The nightly opens these issues and closes them on the next green run; see [testing philosophy](Documents/architecture/2026-11_testing-philosophy.md#harness-contracts) D7 and D9.

## Navigate docs before searching code

1. Read [Documents/architecture/INDEX.md](Documents/architecture/INDEX.md) to find the relevant domain. When the question is **what to build next** or **what's blocking a playable goal**, start at [Documents/milestones/INDEX.md](Documents/milestones/INDEX.md) instead (focus + dependency trees — see [Documents/SKILL.md](Documents/SKILL.md)).
2. Open the linked **system map** under `Documents/architecture/systems/` for entry points and key files.
3. Read the map's **Pitfalls** section before any UI Toolkit, FishNet, or prefab work — it records failures that compile and run but misbehave with no error or log. These cost hours precisely because nothing throws; the map is where that knowledge is banked.
4. Only then read specific source files or run targeted search — not full-tree exploration. Shipped efforts and completed plans live in `Documents/archive/`, hidden from default search. Open one only when you need the *why* behind a design choice.

**Trust the maps, but verify.** Each system map header carries a `> Verified: <commit>` stamp — the commit the map was last checked against code. If that commit is far behind current `HEAD`, treat the map as possibly stale: confirm the files under **Start here** still exist and still do what the map says before relying on them. If you find a map wrong or out of date, **fix it via `update-system-docs` — do not silently route around it.** A stale map the next agent trusts is worse than no map at all.

## Finding art assets

When a feature needs models, textures, sounds, or UI art:

1. Read [Documents/art-asset-index.md](Documents/art-asset-index.md).
2. Search [Documents/art-available-for-import.json](Documents/art-available-for-import.json) for assets not yet in-game.
3. Use [Documents/art-asset-index.json](Documents/art-asset-index.json) to check whether art is already imported.

Most game-ready source files live in [RE-SS3D/SS3D-Art](https://github.com/RE-SS3D/SS3D-Art). The index maps each source file to its expected `Assets/Art/` import path. Regenerate with `python3 Tools/generate_art_index.py` after importing new art.

## Finding UI icons

When building UI that needs icon sprites (buttons, HUD, panels, machine interfaces):

1. Read [Documents/icon-index.md](Documents/icon-index.md).
2. Search [Documents/icon-index.json](Documents/icon-index.json) by name, tag, or pack.
3. Icons live in `Assets/Art/Icons/` — game-icons.net SVGs under `External/` (by contributor pack), plus
   `Heroicons/`, `Inventory/`, `Alerts/`, `Rendered/`, `Lobby/`, `map-editor/`, and Phase 2 leftover
   `Art/Graphics/UI/Interactions/InteractionIcons/` (see index for exact paths).

**All icon image assets (SVG/PNG) belong under `Assets/Art/Icons/` — never add a new icon folder under
`Graphics/` or `Content/Systems/*`.** A ScriptableObject that wraps icon assets for code lookup (an icon
*catalog*, not the image itself) is fine to keep next to the system that owns it, but must not share a folder
name with the Art-side image folder it wraps. See
[2026-07_asset-file-structure-taxonomy.md](Documents/architecture/2026-07_asset-file-structure-taxonomy.md)
for the full audit and the rest of the asset-placement taxonomy (prefabs, ScriptableObject data, etc.).

Regenerate with `python3 Tools/generate_icon_index.py` after adding icons.

## What you may and may not touch

Canonical layer table (what each folder answers, who updates it): [Documents/SKILL.md](Documents/SKILL.md). The hard rules, inlined so you hit them before you act:

- **Never edit `Documents/design/*`** unless the owner explicitly asks. If code diverges from a design spec, record the divergence in the system map, plan, or architecture effort doc — **do not change the design file to match code.**
- **Design docs are WHAT/WHY only** — no prototyping prompts, no build-status field. Need a Cursor or Claude Design prompt for a system? Generate it fresh from the design doc plus the current system map; don't expect one written into the design doc. Need to know what's built vs. only designed? Read the coverage table in [INDEX.md](Documents/architecture/INDEX.md), not the design doc.
- **Plans, system maps and milestones are yours to update; design specs are not.** When your feature ships, sync the maps (below) — and bump any matching milestone slice / hub current focus — an unsynced map is the drift this whole system exists to prevent.

## When code search is still appropriate

- The system map is `stub` and lacks the detail you need.
- The task spans cross-cutting concerns not covered by any map.
- You are verifying a specific symbol, or checking whether a map is still accurate (see "Trust the maps, but verify" above).

## After implementing a feature

Run the **`update-system-docs`** skill (`.cursor/skills/update-system-docs/SKILL.md`) to sync:

- Affected system maps (including bumping their `Verified` stamp and recording any new **Pitfalls** you hit)
- INDEX status and coverage table
- Linked plans in `Documents/plans/`
- Architecture effort doc status, if applicable, and archiving of the effort or plan once it ships (harvest its live items first; see [Documents/SKILL.md](Documents/SKILL.md) Archive)
- Milestone slice status and hub current focus under `Documents/milestones/`, if the work advanced a playable gate

**Versioning** — when a change breaks old saves or old clients, bump `PersistenceEnvelope.CurrentSchemaVersion` for saves, and end a commit message with a `Protocol-Bump: yes` trailer for clients (never edit the protocol number); when a commit completes a player-visible feature end to end, end its message with a `Version-Bump: minor` trailer. MAJOR is a team decision. Rules: [2026-10_game-versioning](Documents/architecture/2026-10_game-versioning.md).

**Testing** — run targeted checks, not the full suite: `Testing/ui/validate.sh --steps compile,editmode` plus the focused steps for the systems you touched. Add `visual` (and read its screenshots) only for visual changes. Never run `--nightly` or `--weekly` unless the owner asks; they take ~25 min and run on the self-hosted runner anyway. Which tier a test belongs in, and what expensive tests must justify: [2026-11_testing-philosophy.md](Documents/architecture/2026-11_testing-philosophy.md). Runbook: [Testing/ui/README.md](Testing/ui/README.md).

## Composition, prefabs, and UI

Before adding a SubSystem, entity behaviour, or UI surface, read [Documents/architecture/2026-07_agent-first-composition.md](Documents/architecture/2026-07_agent-first-composition.md).

- **Do not** edit `Boot.unity` / `Game.unity` to register systems or UI hosts unless the task *is* the bootstrap effort.
- **Do not** hand-edit mega-prefabs (especially `Human.prefab`) to add features — write a **tier-B PrefabUtility recipe** (static `SetupAll`/`Wire`, registered on a domain **Run All …** aggregator) or wait for the owning redesign’s Phase 0 rewire; never grow the component dump “just this once.” Do **not** add a permanent `SS3D/.../Setup …` MenuItem for one-shot wiring — see [2026-07_editor-tooling-tiers.md](Documents/architecture/2026-07_editor-tooling-tiers.md).
- **Do not** add or extend uGUI / TMP gameplay UI; **do not** “migrate” condemned views to UI Toolkit as a bridge. Analyzer rule SS3D0004 fails the compile on new uGUI/TMP references; don't suppress it to get around this ([analyzer gate](Documents/architecture/systems/analyzer-gate.md)).
- **Do not** “fix” or feature-extend system maps marked **condemned** — replace per the linked design doc with a Phase 0 purge.
- New UI: UI Toolkit (UXML/USS) + catalog/path pattern. Interim reference until UiShell exists: [machine-interface](Documents/architecture/systems/machine-interface.md). Target shell: [ui-shell](Documents/architecture/systems/ui-shell.md). Do **not** add another per-surface `Rebuild Asset Catalog` MenuItem — extend `UiCatalogBuilderKit` / the umbrella rebuild.

## Authoring conventions

See [Documents/SKILL.md](Documents/SKILL.md) for header blocks, linking rules, system map template, and how a brand-new domain goes from design-only to mapped.

## Project context

- Unity 6 / URP multiplayer game using FishNet.
- Gameplay code under `Assets/Scripts/SS3D/`.
- Subsystem pattern: `SubSystem` / `NetworkSubSystem` via `SubSystems.Get<T>()`.
- The GitBook may help with generic Unity/FishNet concepts; project direction lives in `Documents/`.
