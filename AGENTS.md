# Agent guide — SS3D

SS3D is a Unity 6 / URP multiplayer game on FishNet; gameplay code lives under `Assets/Scripts/SS3D/`. This file holds the **tripwires**: mistakes that are frequent, costly or silent. [Documents/SKILL.md](Documents/SKILL.md) is canonical for everything you write under `Documents/` (layers, headers, templates, linking); read it first.

## Session start: check the last nightly

Run `gh issue list --label nightly-failure --state open` (and `--label weekly-failure` before UI or session work). An open issue means develop is already red: read it before blaming your change for a failure it lists, fix the failure (or link the PR that does) when your change touches a system it lists, and add nothing to a tier that is over its budget ([testing philosophy](Documents/architecture/2026-11_testing-philosophy.md#harness-contracts) D7, D9).

## Navigate docs before searching code

1. Find the domain in [Documents/architecture/INDEX.md](Documents/architecture/INDEX.md). For **what to build next** or **what blocks a playable goal**, start at [Documents/milestones/INDEX.md](Documents/milestones/INDEX.md).
2. Open its **system map** under `Documents/architecture/systems/` for entry points and key files.
3. Before UI Toolkit, FishNet or prefab work, read the map's **Pitfalls**: failures that compile and run but misbehave silently.
4. Then read the specific files or run a targeted search. Search wider when the map is a `stub`, the task crosses domains no map covers, or you are checking a map's accuracy.

A map whose `Verified` stamp is far behind `HEAD` may be stale: confirm its **Start here** files before relying on it. Fix a wrong map with `update-system-docs`. `Documents/archive/` (hidden from default search) holds shipped efforts and completed plans; open one only for the *why* behind a choice.

## Art and icons

- Art: [art-asset-index.md](Documents/art-asset-index.md) maps [SpaceStation3D/SS3D-Art](https://github.com/SpaceStation3D/SS3D-Art) sources to `Assets/Art/` paths; `art-available-for-import.json` lists what isn't imported yet. Rerun `python3 Tools/generate_art_index.py` after importing.
- Icons: search [icon-index.md](Documents/icon-index.md) / `icon-index.json`; rerun `python3 Tools/generate_icon_index.py` after adding one. Every icon image (SVG/PNG) goes under `Assets/Art/Icons/`. An icon *catalog* ScriptableObject may sit beside its system, in a folder named differently from the image folder ([asset taxonomy](Documents/architecture/2026-07_asset-file-structure-taxonomy.md)).

## Scope: one delivery per branch

- A branch carries one feature, fix or refactor, at any size, or steps of one plan. When the user asks for something else along the way (a second feature, a look tweak, a tool, a doc artifact), finish or park this branch and start the next from `develop`; stack a PR that needs this one on its branch. A fix to a bug in a system you are already changing may ride along.
- Research notes, agent reviews and reports stay out of the repo: keep what matters in a map, plan or effort. A prototype, dev tool or new package is its own PR, in a home its README names. Binaries and generated files stay out of `Documents/`.

## Gameplay: fit an SS13 game

- **SS13 is the yardstick.** Gameplay you add or change must fit a game built on Space Station 13: it serves a [vision](Documents/design/vision.md) pillar (§2), reads as clearly as the 2D original (§3), and matches the [expected-content catalog](Documents/milestones/expected-content.md), where /tg/station is the default spec and SS14 supplies numbers. Design docs are a guide and often incomplete: where one is silent or disagrees with SS13, follow SS13 and fix the doc. The exception is a rule the doc or catalog records as the owner's decision (a ⚑ catalog row, or a line naming the owner and a date): it changes only with the owner's yes, raised under the catalog's **Decisions for the owner**.
- **Design docs change with the gameplay.** A PR that decides or changes gameplay updates the domain's `Documents/design/` doc in the same delivery (WHAT/WHY only, citing the /tg/ or catalog precedent) and lists each design change in its description. A deliberate departure from SS13, such as a 3D need or a scope cut, goes into the doc with its reason. The independent review gives every design change a verdict. `vision.md` and which gate a catalog row belongs to (the slices' **Rows** cells) stay the owner's.
- **Plans, system maps and milestones are yours too.** After feature work, run the **`update-system-docs`** skill: maps (`Verified` stamp, new Pitfalls), INDEX, plans and efforts (archive what shipped), milestone slices and focus.

## Versioning and testing

- **Versioning:** a change that breaks old saves bumps `PersistenceEnvelope.CurrentSchemaVersion`; one that breaks old clients has `Protocol-Bump: yes` in its commit message's final trailer block, beside `Co-Authored-By:` (the protocol number itself is never hand-edited); a commit that completes a player-visible feature ends with `Version-Bump: minor`. MAJOR is a team decision ([game versioning](Documents/architecture/2026-10_game-versioning.md)).
- **Testing:** run every test you add or edit before the PR leaves draft, and again after a rebase: `Testing/ui/validate.sh --steps compile,editmode` plus the focused steps for the systems you touched, and `visual` (reading its screenshots) only for visual changes. On Windows, run the same commands from Git Bash ([Windows](Testing/ui/README.md#windows)). A change to replicated state is checked from a remote client watching it happen (an existing `--steps mppm:<scenario>`, or a second client by hand): host and late-join runs miss most network bugs. A new PlayMode fixture, MPPM pair or smoke scenario meets testing philosophy rule 4: a replicated field earns an EditMode test of its logic, not a new multiplayer test. The PR's **PlayMode:** line names the fixtures CI runs. `--nightly` and `--weekly` are for the owner to ask for; they take ~25 min and run on the self-hosted runner. Tiers: [testing philosophy](Documents/architecture/2026-11_testing-philosophy.md); runbook: [Testing/ui/README.md](Testing/ui/README.md).

## Composition, prefabs and UI

Before adding a SubSystem, entity behaviour or UI surface, read [agent-first composition](Documents/architecture/2026-07_agent-first-composition.md).

- Register systems and UI hosts without editing `Boot.unity` / `Game.unity`, unless the task *is* the bootstrap effort.
- Change mega-prefabs (above all `Human.prefab`) through a **tier-B PrefabUtility recipe** (static `SetupAll`/`Wire`, registered on the domain's **Run All …** aggregator), or wait for the owning redesign's Phase 0 rewire. One-shot wiring gets no permanent `SS3D/.../Setup …` MenuItem ([editor tooling tiers](Documents/architecture/2026-07_editor-tooling-tiers.md)).
- New UI is UI Toolkit (UXML/USS) with the catalog/path pattern: interim reference [machine-interface](Documents/architecture/systems/machine-interface.md), target shell [ui-shell](Documents/architecture/systems/ui-shell.md). Extend `UiCatalogBuilderKit` / the umbrella rebuild rather than adding a per-surface `Rebuild Asset Catalog` MenuItem.
- uGUI/TMP is condemned: replace it, never extend or bridge-migrate it. Analyzer rule SS3D0004 enforces this outside the eight grandfathered views; keep those views from growing, and fix rather than suppress ([analyzer gate](Documents/architecture/systems/analyzer-gate.md)).
- **New static state declares a scope:** a static field, event or run-time-filled collection carries `[SessionScoped]`, `[RoundScoped]` or `[ProcessScoped("reason")]` with a `[SessionReset]` method that clears it; an object across scenes uses `SessionScope.KeepAcrossScenes`, never `DontDestroyOnLoad`; wait for a subsystem with `SubSystems.WaitForRegistered<T>`, never a `TryGet` poll ([core-subsystems](Documents/architecture/systems/core-subsystems.md) Extension points).
- A system map marked **condemned** is replaced per its linked design doc with a Phase 0 purge, not fixed or extended.
- **Guardrails:** when the **Class size** check, `SystemsFolderCycleTests` or an analyzer rule fails, split the code. Class size fails a PR that grows a type over 900 lines past its size on develop (`python3 -I -B Tools/ci/class_size.py --base upstream/develop` runs it locally). Letting growth through needs the owner's go: give the reason under the PR's **Code decisions**; a maintainer accepts class-size growth with the `class-size-waived` label and any other raise with `review-waived`. The **Growth** check fails a PR that adds `[Server]`/`[Client]`, mutable statics or UI colour and font-size literals to a grandfathered file, or an item editor recipe (`python3 -I -B Tools/ci/growth_check.py --base upstream/develop`); its waiver is `growth-waived`.

## Networking and interactions

- FishNet's `[Server]`, `[Client]` and other QOL attributes do nothing here (`DISABLE_QOL_ATTRIBUTES` in Standalone and Server builds): guard with `if (this.RefuseOnClient()) return;` (`PeerGuard`) or `IsOwner` in code. SS3D0012 rejects the attributes. The server computes what decides an outcome and peers read it ([networking-session](Documents/architecture/systems/networking-session.md)).
- The server bounds every value a client sends (ticks, indices, positions, enum values) before using it ([TECH_DEBT §1.19](Documents/architecture/TECH_DEBT.md)).
- Before adding an interaction target, a collider or a physics layer, read the [interactions-runtime](Documents/architecture/systems/interactions-runtime.md) **Pitfalls**: its traps break other domains.
