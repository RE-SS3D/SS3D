# Technical debt tracker

**Last updated:** 2026-12-20 (re-audit for bug classes and bloat: §1.42–§1.46 new; §1.5, §1.24, §1.29, §1.34, §1.39, §1.40 and §4 refreshed)

Re-audited against `f4f13891` (734 commits since `06316a98`, the ~180 bug fixes among them, and the open
issues). §1.33–§1.39 are new from that audit; §1.9, §1.10, §1.14, §1.15, §1.19–§1.21, §1.24 and §1.31 were
refreshed. §1.40 (state with no single owner) is from a follow-up audit the same day. Runtime and CI-run results below are prior observations, not new test results.

Re-audited 2026-12-20 against `76939460`, ranking debt by the bugs it causes and the bloat it multiplies rather than by size. About 150 bug fixes since 2026-10-01 were classified by root cause: session leaks (~20), peers computing a rule from their own inputs (~22, new as §1.42), no single owner (~15), start order (~14), duplicated rules that drifted (~20), editor-only code in builds (~10), recipe and catalog drift (~16) and physics-query conventions (~8, new as §1.46). §1.43–§1.45 (interaction ids, content recipes, the UI design system) come from the same audit. Findings marked *verified* were read in code; the rest carry file and line evidence from the audit.

This is the project-wide register of architecture problems, code smells, and quality risks that
threaten long-term viability rather than one-off bugs. It is a cross-cutting **reference** doc, not
one of the four layers in [SKILL.md](../SKILL.md) — it doesn't replace the per-domain debt notes
already living in system maps (`Documents/architecture/systems/*.md` **Pitfalls**) or in [2026-07_agent-first-composition.md](2026-07_agent-first-composition.md);
it indexes and ranks them so "what's the biggest structural risk right now" has one answer instead
of 40 scattered ones.

**Scope:** structural debt — things that make the codebase harder to extend safely, not missing
features (those live in [INDEX.md](INDEX.md)'s coverage table) and not gameplay-design gaps (those
live in each domain's design doc `§Out of scope`).

**Maintaining this doc:** update when a debt item is paid down (move to "Resolved" with the PR/date)
or when a new structural smell is found during feature work — same trigger as `update-system-docs`.
Cite system maps by path + section rather than re-explaining; this doc should stay skimmable, not
become a second copy of the maps.

---

## How to read the severity column

- **Blast radius** — how much code/how many systems break or must be touched if this goes wrong or
  ever gets fixed.
- **Trend** — getting worse (more code piles on it), stable (contained by convention), or scheduled
  (a named follow-on effort exists).

---

## Suggested paydown order

Re-ranked 2026-12-20 by the bugs each item causes and the bloat it multiplies; the phases are in
[2026-12_contributor-scale-debt.md](2026-12_contributor-scale-debt.md):

1. **Live bugs and dangerous tools** ([§4](#4-known-correctness-bugs-living-in-shipped-infrastructure)): small, Phase J.
2. **Session scope and start order** ([§1.34](#134-no-session-scope-or-start-order-contract)): the most frequent bug class, still
   producing fixes every few days, Phase E.
3. **Peers read the server's values** ([§1.42](#142-peers-compute-rules-from-their-own-inputs)) and the `[Server]` attribute ban, Phase L.
4. **Single owners** ([§1.40](#140-state-with-no-single-owner)): the body's bone physics, Animator and lights first (Phase K), then
   knockdown, property blocks, focus and HUD (Phase I), and hand actions and pose ([§1.20](#120-hand-actions-and-upper-body-pose-have-no-single-owner), Phase F).
5. **Merge gates and guardrails** ([§1.10](#110-play-mode--multiplayer-verification-is-optional-in-practice), [§1.35](#135-editor-passes-build-breaks), [§1.36](#136-guardrails-erode-instead-of-holding)): Phases A and B.
6. **Bloat that multiplies:** content from data and one editor menu ([§1.44](#144-content-recipes-are-both-generator-and-source-of-truth), [§1.5](#15-one-off-editor-rebuild-menu-proliferation-data-codegen), Phase M),
   typed interaction ids and one tool resolver ([§1.43](#143-interactions-are-identified-by-name-strings), [§1.39](#139-copied-shapes-in-new-features)), central files ([§1.33](#133-features-extend-through-central-files), Phase C),
   and one UI design system ([§1.45](#145-the-ui-has-no-single-design-system), Phase N).

Deliberately lower: class size and god classes (§1.9), the assembly split (§1.24, Phase G) and the legacy UI catalogs (§1.4)
make code harder to read, not behaviour harder to predict, and an agent handles them well when they are scheduled. Hidden
state (§1.31, Phase H) is a cheating risk on a public server, not a source of bugs in play.

The [November paydown](2026-11_tech-debt-paydown.md) keeps its deferred Phases 5 and 7 (Map Editor authority, UI
consolidation).

## 1. Top structural risks (ranked)

### 1.1 `Human.prefab` mega-prefab

**Blast radius: highest — trend: stable by policy, not by tooling**

`Human.prefab` is a large graph spanning health, inventory, movement, combat and identity.
Changes must use the [Entity prefab recipes](systems/entities-prefab-recipes.md), registered on
`HumanPrefabRecipes`, rather than hand-editing YAML. The aggregator covers hygiene, hands,
speech, combat networking, substance-container cleanup and nested-instance resync.
`HumanPrefabIntegrityTests` checks specific script/wiring contracts, not a general component budget.

**Remaining work:** keep domain rewiring recipe-owned when movement/animation, examine, stamina or
other entity composition changes. Continue reducing unrelated root responsibilities; existing
recipes do not make the whole prefab decomposed. Visual-only organ mesh extraction is unscheduled
unless Human/TestHuman visual drift warrants it; removed-organ item prefabs cannot replace rigged
in-body visuals.

- Related: [entities](systems/entities.md), [Entity prefab recipes](systems/entities-prefab-recipes.md),
  [composition policy](2026-07_agent-first-composition.md)

### 1.2 Collapse/death/ragdoll presentation has no single owner

**Resolved 2026-07-23** — see [§6 Resolved](#6-resolved).

### 1.3 Interaction `Discover` has no contract

**Resolved 2026-07-23** — see [§6 Resolved](#6-resolved).

### 1.4 UI asset-catalog pattern copy-pasted three times, no shared infrastructure

**Blast radius: medium, compounding — trend: getting worse**

There are now nine `*AssetPaths` + catalog pairs (checked `06316a98`). Four derive from
`UiAssetCatalogBase` (UiShell, BugReport, MainMenu, RoundEnd — new surfaces do adopt it); five are
still plain `ScriptableObject`s (MachineUi, MainHud, StoragePanel, Lobby, Examine), and only four
Editor builders use `UiCatalogBuilderKit`. Since tech-debt P2.6 every catalog, Examine included, is rebuilt by
the umbrella `UiCatalogRebuildAll.TryRebuildAll`, and `UiCatalogUmbrellaTests` (G5) fails when a new
`*AssetCatalog` isn't. Each copy shares the same failure mode: a stale catalog after adding a UXML path without running
the rebuild.

**Next steps:** migrate the five legacy catalogs onto the base (plan P7.6).

- Related: [ui-shell.md](systems/ui-shell.md), [2026-07_ui-shell-consolidation.md](2026-07_ui-shell-consolidation.md) § Explicit non-goals (the migration phases), [machine-interface.md](systems/machine-interface.md), [inventory.md](systems/inventory.md), [rounds-lobby.md](systems/rounds-lobby.md)

### 1.5 One-off Editor rebuild-menu proliferation (data-codegen)

**Blast radius: medium — trend: shrinking (menu hygiene shipped; catalog pipeline still open)**

PrefabUtility **one-shot setup MenuItems** and finished migration menus were thinned under
[2026-07_editor-tooling-tiers.md](2026-07_editor-tooling-tiers.md) (tier A keep / tier B recipe
aggregators / tier C delete). Remaining debt is the **catalog rebuild** class: feature work still lands
per-surface rebuild scripts (interaction icon sprites, UI path catalogs in §1.4) with GUID hacks and
"did anyone run the menu?" drift, instead of one shared import → Addressables →
`AssetDatabase.LoadAssetsFromAssetGroup` → codegen pipeline. No CI check verifies a committed catalog
asset is in sync with the C# path constants it should mirror — drift is discovered at Play Mode/build
time, not at PR time. Do not add another per-surface rebuild MenuItem; use the umbrella /
`UiCatalogBuilderKit`.

**Menu audit (2026-12-20).** 73 SS3D-owned menu commands (70 under `SS3D/`, in 28 submenus, 15 of them with one item);
the other 133 `MenuItem`s are vendored. Verdicts: keep 22 (Build, Perf, the `SS3D/Testing` pilots `validate.py` drives, the
pose editor, the icon baker, Import DMM), merge 24 into 5 (12 preview menus into one picker, 6 catalog, icon and font
rebuilds into the umbrella, 3 character-art imports into one), move 18 (13 per-domain "Run All" menus into one recipe
registry, 3 `SS3D/Dev` toggles into the F1 menu, the ruleset sync into a test), delete 9. Causes:
- The tier-B policy asks for one "Run All" menu per domain, which gave 13 submenus and no entry point that runs them all.
- Recipes call each other through menu-path strings (`CleanbotRecipe` → "Reseed Supply Catalog"), so a renamed menu breaks a recipe silently.
- About 8 recipes are on no menu and in no aggregator (`AdminInspectorHubRecipe`, `FloorLiquidHubRecipe`, `WallPanelRecipe`,
  `FireExtinguisherSetup`, `GasSensorSetup`, the `Disposal*` setups): finished one-shots or drifted out of "run all".
- `NetworkSystemsHub.prefab` has 7 writers: the full rebuild, five append recipes and the Substances recipe.
- [editor-tooling-tiers](2026-07_editor-tooling-tiers.md) still lists the hub rebuild as tier A (see §4).

Target: about 16 human-facing items (Build ×3, one "Rebuild All Generated Content", one "Run All Content Recipes", a few
windows, Perf) plus the Testing pilots. Validation stays in EditMode and AssetAudit tests, not menus. Scheduled as
[contributor-scale debt](2026-12_contributor-scale-debt.md) M3–M4.

- Related: [data-codegen.md](systems/data-codegen.md), [2026-07_editor-tooling-tiers.md](2026-07_editor-tooling-tiers.md)

### 1.6 Crafting is dead code that hasn't been deleted

**Resolved 2026-07-23** — see [§6 Resolved](#6-resolved).

### 1.7 Legacy scene-based subsystem registration coexists with three ad-hoc bootstrap styles

**Resolved 2026-07-23** for gameplay SubSystems — see [§6 Resolved](#6-resolved). Residual UI-host
`RuntimeInitializeOnLoad` self-bootstraps (UiShell / MainHud / StoragePanel) stay under agent-first
follow-on **(b)**, not this item.

The seven Systems types that had gone back to `AfterSceneLoad` self-bootstraps (`BugReportSubSystem`,
`StructuralDamageSubSystem`, `AirLockProximityService`, `FloorDecalView`, `AreaFloorStripeView`, and the
debug-build-only `LocalSpeechDebugTrigger` / `ScreenEffectsDebugMenuView`) are created by
`SystemsBootstrap.EnsureProcessWideServices` again since tech-debt P3.4, and `NetworkSessionSubSystem` is
created by type. `TileSubSystem` reads `FloorDecalView.Instance` instead of scanning the scene. Only
`CommandLineArgsSubSystem` and the main menu stay type-name strings (Systems references neither assembly).

### 1.8 Condemned UI remains; legacy tile UI partly purged

**Blast radius: medium — trend: shrinking slowly**

Still present at `259787487`: the console panel (`ConsolePanelView`,
[ingame-console.md](systems/ingame-console.md)) and ScreenEffects debug canvas
(`ScreenEffectsDebugMenuView`, now opened through F1; [screen-effects.md](systems/screen-effects.md)).
The old TileMap Creator construction prefabs, prefab-collection entry and residual `Tile/UI/AssetSlot.cs`
were purged (2026-12); `TileMapCreator/` still contains live Map Editor hologram and layer-visibility helpers. Do not treat that whole folder as obsolete UI.

- Purged so far: crafting menu (2026-07-23), examine panels (2026-07-26), inventory/hands/intent,
  legacy lobby + `GameScreens` (lobby Phase F, 2026-10-30), legacy construction UI prefabs
  ([tile.md](systems/tile.md) §Overview).

### 1.9 God-classes forming in hot UI/interaction code

**Blast radius: medium — trend: getting worse (growth hidden in partial files)**

The July `InteractionController` decomposition
([archive](../archive/architecture/2026-07_interaction-controller-decomposition.md)) has regrown:
1,231 → 1,585 lines with `InteractionController.Animation.cs`, which now owns hand-action scheduling.
Partial files added "so Human.prefab is untouched"
([2026-11_humanoid-animation-pass.md](2026-11_humanoid-animation-pass.md)) hide growth from file-size
checks. Sizes on 2026-12-04 (partial files summed by hand; G3 counted some lower until it learned helper types, see §1.36), with the
2026-11-09 size in brackets:

| Class | Lines | Clusters to split out |
|---|---|---|
| `MapEditorSubSystem` | 2,842 (2,184) | client controller, server RPC layer |
| `HumanoidLocomotionBlendSetup` | 2,683 (2,332) | editor setup; one partial per clip family |
| `MapEditorView` | 2,191 (2,072) | split `StateChanged` (§1.22) |
| `InteractionController` | 1,818 (1,587) | hand-action scheduler (§1.20) |
| `MainHudSubSystem` | 1,781 (1,628) | visibility arbiter, local-player binder, reticle presenter, alert presenter, inventory actions |
| `CombatInteractionNetwork` | 1,622 (1,453) | `ThrowController` component via the Human recipe |
| `Ragdoll` | 1,554 (1,228) | see §1.20 |
| `ConstructionHologramManager` | 1,530 (1,453) | duplicate "what would Delete remove" logic |
| `AreaSubSystem` | 1,444 (1,439) | lighting; client sync |
| `TileMap` | 1,337 (1,219) | upward calls (P5.8) |
| `AttachedContainer` | 1,073 (931) | holder and visibility (§1.21) |
| `MainMenuSubSystem` | 1,066 (1,014) | `MainMenuConnectionFlow` (no UI); `MainMenuAmbience` landed |
| `Hands` | 878 on 2026-12-12 (—) | under the cap after `OtherHandRules` and `BodyAttention` left it; next, the hand aims (`Hands.Looking`, `.Pointing`, the drop aim) into a component of their own beside it, then the gun hold flags (`.TwoHandGrip`, `.DualWield`) |

**MainHud reads, never writes, weapons** (fixed in tech-debt P2.1): the reticle reads `ICombatReadout`, whose
members are pure; recoil is a function of time (`RangedWeaponItemExtension.RecoilAt`), and the weapon's own
`Update` completes reloads on every peer. The reticle skips its raycasts and reads while hidden.

**Lobby polling:** `LobbyUiSubSystem.RefreshSession` polls at 5 Hz for the whole session, including
in-round. The handshakes and the 1 Hz `CmdReadServerSettings` poll it used to send moved to
`ClientSessionSubSystem`, and the server pushes admin settings (tech-debt P6.6). P7.4's lobby split is done (`LobbyShellView`
deleted, `PlayerSettingsPanel` shared); the 5 Hz view refresh itself is still open, deferred with the rest of November Phase 7.

- Related: [interactions-runtime.md](systems/interactions-runtime.md), [inventory.md](systems/inventory.md)
- Effort (interactions): [2026-07_interaction-controller-decomposition.md](../archive/architecture/2026-07_interaction-controller-decomposition.md) — shipped
- Effort (MainHud): none yet

**Guardrail (tech-debt G3):** the **Class size** PR check (`Tools/ci/class_size.py`) fails a PR whose merge leaves a
type over 900 lines (partial files summed, including those that declare a helper type first) bigger than it is on
develop. Such a type may only shrink, and no type may pass 900; growth needs the owner's `class-size-waived` label.

### 1.10 Play Mode / multiplayer verification is optional in practice

**Blast radius: high — trend: getting worse with more contributors**

**2026-12-04:** none of the 88 PlayMode scenario files runs on a PR unless it carries the `test:multiplayer` label, and
none runs on a fork PR. Two contributor PRs merged regressions that the existing scenarios catch: C4 on panelled
walls and unlocked crates (`1baf72247`). The nightly was red 8 days running (henkhooft/SS3D#200). Scenarios also
read machine state (the saved character and job, quality, Game-view size; `e8db13ca`, `dc2624cb1`) and
batchmode-only traps (`WaitForEndOfFrame`, `e85ab7f05`), so they can land on develop already red. Local validation
(`validate.sh`) needs Linux, the Unity MCP server and X11. Fix: [contributor-scale debt](2026-12_contributor-scale-debt.md)
Phase B.

**Current tooling:** [Tools/build_client_and_server.sh](../../Tools/build_client_and_server.sh)
builds Linux client/server binaries via Unity batchmode (close the project's Editor first).
With the Editor open, [Testing/ui/validate.sh](../../Testing/ui/validate.sh) `--nightly` drives compile,
EditMode, PlayMode, stale client/server builds and the smoke set; `--weekly` drives the
visual, lifecycle and remote-client pilots (the sandbox pilot is on demand). Both paths require an
installed Unity Editor; the scripts do not make runtime verification automatic at merge time.

**CI configuration:** [editmodetestrunner.yml](../../.github/workflows/editmodetestrunner.yml)
runs EditMode; [multiplayer-smoke-test.yml](../../.github/workflows/multiplayer-smoke-test.yml)
runs PlayMode and then the smoke set (`late-join`, `reconnect`, `observer-sync`; `sandbox-reset`
and `nukeops-round` nightly only) against real client/server builds on manual dispatch, labeled PRs
(`test:multiplayer`) and a nightly schedule. PlayMode and the smoke set are nightly gates, not
merge gates, and local full validation is not enforced before merge. The load/soak runner is local
tooling, not a scheduled soak service
([networking-session.md](systems/networking-session.md) §Tests).

**Last recorded CI observation (2026-10-31):** no smoke pass since 2026-10-01; 10-05/06 failed,
10-07 through 10-19 waited for the runner and were cancelled. Checked 2026-11-01: there have been no
runs since, because GitHub has the workflow `disabled_inactivity`; re-enable it
(`gh workflow enable multiplayer-smoke-test.yml`) and confirm the self-hosted runner picks jobs up. Recheck runs and runner
availability before claiming CI coverage is healthy. Headless smoke still cannot prove rendered
selection/drop behavior or the Nuke Ops happy path.

- Related: [networking-session.md](systems/networking-session.md), [Testing/ui/README.md](../../Testing/ui/README.md), [test-server.md](../milestones/test-server.md) T3

### 1.11 StyleCop disabled repo-wide with no replacement gate

**Resolved 2026-12-02** — see [§6 Resolved](#6-resolved). Open follow-up (fix the sites, then promote; [contributor-scale debt](2026-12_contributor-scale-debt.md) A4): `UNT0008` (`?.` on Unity objects) has
321 sites in SS3D code and stays hidden in the rulesets; promote it to Error once they are fixed or suppressed.

### 1.12 Scene-wide `FindObjectsByType` calls in gameplay code, not just Editor tooling

**Blast radius: low — trend: improving (gameplay scans moved to registries 2026-11-11)**

Tech-debt P6.4 added `SceneRegistry<T>` (`Core/SceneRegistry.cs`): components register on enable (or, for
`NukeCard`, on server spawn) and gameplay reads the set. `Item`, `ContainerViewer`, `HumanHealthController`,
`SolarPanel`, `LightPower`, `AirLockOpener`, `CameraFollow` and `NukeCard` register, and the scans in
`UntrackedItemSweep` (was `TileMap.ClearUntrackedItems`), `Locker.CloseStorageUIs`, `TileLayerVisibilityService`, `MapEditorSettings`,
`LightingDevBypass`, `SolarTrackingBeacon`, `BlastVfxPresenter`, `StationDetonationPresentation`,
`CommandResolver`, `HealthDebugController`, `NukeOpsWorld` and the `disk`, `door` and `observesync` commands read
it. `SubSystems.Get`'s `FindObjectOfType` fallback now logs a warning on every hit.

What still scans, and why:
- `RoundObservability.EndRound` counts every GameObject, tile object and item, inactive included, after
  a station unload. It looks for leaks, which by definition aren't in any registry.
- `HeapCensus.TakeLive` counts every live MonoBehaviour, `UIDocument` and Unity object on a client that trips the
  heap tripwire (at most twice a session), for the same reason.
- Unity types no SS3D code can register: `GameplayLightGuard` (`Light`), `AudioSourceOcclusion` and
  `MainMenuSubSystem` (`AudioListener`), `AutomationSubSystem` (`UIDocument`).
- Bootstrap and lookup: `SystemsBootstrap`, `NetworkSystemsHub.EnsureSpawned`, `CameraSubSystem` (finds an
  inactive camera), the `SubSystems.Get` fallback (removed once no hits are logged for a while).
- Debug and test code: `AreaDebugGizmoDrawer`, `ClientCanSeeContentOfAllContainers` (Hacks),
  `AutomationSubSystem` (`UnauthorizedPlayer`, `CommandsController`; it leaves Systems in
  [contributor-scale G1](2026-12_contributor-scale-debt.md)) and the other `Systems/Testing` automation, `EntityDebugMenu` (finds the console per command).
- `MapEditorGameplayHud` hides gameplay HUD roots by scene name (`GameObject.Find`).

Analyzer rule SS3D0003 ([analyzer gate](systems/analyzer-gate.md#ss3d0003)) now fails the compile on any new scan;
each site above carries a suppression with this reason, counted by `AnalyzerSuppressionRatchetTests`.
`NetworkedCanvas` (server), `ContainerItemDisplay` and `LocalSpeechBubbleController` register too, for
`PaperLogCommand`, `PaperForm` and the OOC column's reply.
- `UntrackedItemSweep.Run` still `DestroyImmediate`s networked items (`Tile/UntrackedItemSweep.cs`); Phase 5 changes it
  to `ServerManager.Despawn`.

- Related: [core-subsystems.md](systems/core-subsystems.md), [tile.md](systems/tile.md), [2026-07_session-world-lifecycle.md](../archive/architecture/2026-07_session-world-lifecycle.md)

### 1.13 Debug tools centralized; UI-host consolidation remains

**Blast radius: medium — trend: improving (F1 registry shipped; separate panels remain)**

Player settings Phase 3 (`fdf2de0d8`, PR henkhooft/SS3D#90) replaced scattered H/P/I/L/Y/F2–F6 debug keys with
one arbitrated F1 window in Editor/development builds. `Core/Debugging/DebugTools` owns named
registrations; tool owners subscribe to `Invoked` and provide `IsOn` for toggles. Old debug action
bindings are erased at boot so those keys are available for player rebinding. F12 remains console.
The old collision table is obsolete; do not restore per-tool keys.

**Remaining debt:** `UI/MainHud/Dev/DebugMenuView` self-bootstraps a DDOL host and private
`UIDocument`, loading PanelSettings from `MainHudAssetCatalog`. It does not attach to
`UiShell`'s Debug layer. Seven hosts own a private `UIDocument` at `06316a98` (Main HUD, Storage
Panel, Machine UI, F1 window, `AlertStackDebugMenuView`, the new `CornerReadoutView` (FPS + ping), and
`MapEditorSubSystem`), arbitrated by hand-picked sorting orders (−10 / 2000 / 3000) on one shared
PanelSettings. Of 11 UI `RuntimeInitializeOnLoadMethod` bootstraps, only four attach to the shell. Domain panels still own their presentation, including the condemned
ScreenEffects canvas. Fold these hosts into the shared shell when their presentation is replaced;
keep console commands as the scriptable debug API.

- Related: [inputs.md](systems/inputs.md) §Pitfalls, [ui-shell.md](systems/ui-shell.md),
  [2026-10_player-settings.md](2026-10_player-settings.md) Phase 3

### 1.14 Asset/file organization drift (icons scattered across 8+ locations)

**Blast radius: low individually, high in aggregate — trend: Phase 1 icons done; leftovers scheduled**

The intended `Assets/Art/` (raw art, by type then domain) vs. `Assets/Content/` (game data/composition) split
is sound. Phase 0 (docs/tooling + CI `AssetTaxonomyTests`) and **Phase 1 icon consolidation** have landed:
icon images now live under `Assets/Art/Icons/` (`External/`, `Heroicons/`, `Inventory/`, `Alerts/`,
`Rendered/`, `map-editor/`). `Graphics/Misc` and `Graphics/UI/Misc` were disposed with those moves.
Still open from Phase 1: flatten `Content/Systems/UI/Systems/`, disposition animation/localization Misc folders,
move `splatter.png` (the orphan metas and `Scripts/External/FishNet/` stubs are gone, checked 2026-12-04). Phase 2 still owns the
InteractionIcons Art/Content folder-name collision, Substances → `Content/Data/`, and first-party
`Assets/Editor/` → `Scripts/SS3D/Editor/`. Grandfather lists in `AssetAuditUtilities.cs` shrank for the
shipped icon moves — do not grow them for new violations.

- Related: [asset-organization.md](systems/asset-organization.md), [data-codegen.md](systems/data-codegen.md)
  (same one-off-Editor-menu root cause),
  [2026-07_asset-file-structure-taxonomy.md](2026-07_asset-file-structure-taxonomy.md)

### 1.15 Addressables async loading partial — most DBs still eager-loaded

**Blast radius: high (whole-game memory footprint) — trend: Phases 1–3 done; rest scheduled**

21+ Addressables groups under `Assets/Content/Addressables/` were historically editor-curation only.
**Phases 1–3 shipped (2026-07-23)** per
[2026-07_addressables-expansion-migration.md](2026-07_addressables-expansion-migration.md): orphan
`AddressableAssetsData/` removed; `com.unity.addressables` 2.9.1 pinned; `AssetHandle`/`AssetProvider`
+ `Assets.GetAsync` dual-path live; **InteractionIcons** migrated to `AddressablesAsync` (GUID keys,
warm preload, no eager SO hard refs). Items/Materials/Sounds/etc. still eager-load, and the sync
paths are growing (2026-12-04: `Assets.Get(` 48 → 52 sites, runtime `Resources.Load` 36 → 52 since 2026-11-09) — Phase 4 needs
FishNet preload ordering; Phase 5 deletes sync `Assets.Get`; Phase 6 retires UI `Resources.Load`
catalogs. Same root cause as upstream [RE-SS3D/SS3D#1494](https://github.com/RE-SS3D/SS3D/issues/1494)
until remaining DBs migrate.

- Related: [data-codegen.md](systems/data-codegen.md)

### 1.16 Session/world lifecycle — shipped; optional backoff remains

**Resolved 2026-07-23** — see [§6 Resolved](#6-resolved). Optional reconnect exponential backoff and
UI-host consolidation remain deferred elsewhere (not reopen criteria for this item).

### 1.17 Incomplete tile knowledge treated as confirmed open space

**Blast radius: medium (float, vacuum, any future tile-backed probe) — trend: partially mitigated; still a contract gap**

Server owns a full tilemap after `TileMapLoaded`; pure clients hold an empty map that fills via HashGrid
AOI `PlacedTileObject` mirrors (layers can arrive out of order — non-plenum before Plenum). Gameplay
probes that treat `!TryGetOccupancy` or client `!HasPlenum` as “confirmed void” will false-positive at
join/AOI lag, and packing that into a SyncVar (e.g. Floating) makes the mistake sticky for owners who
then “keep coast” while local support is still Unknown.

**Partial paydown (2026-07-26):** `HumanoidSupportState` / `HumanoidSpaceSupport.GetSupportAt`
(`Unknown` / `Supported` / `Unsupported`) — client miss and client `!HasPlenum` → Unknown; server
occupancy-miss → Unsupported only after `TileMapLoaded`; server clears Floating while Unknown. Health
vacuum sampling uses the same probe. See [entities.md](systems/entities.md) § Pitfalls (client spawn
float) and [health.md](systems/health.md) § Pitfalls (Unknown vs Unsupported).

**Still open:** this is not yet a shared tile-query contract. New float/vacuum/passability/vision-style
call sites can reintroduce “miss = space.” Prefer `GetSupportAt` (or a future tile façade), gate
server past-map conclusions on `TileMapLoaded`, and keep sparse-client *consequences* server-authoritative.

- Related: [tile.md](systems/tile.md) § Pitfalls (client mirror ≠ full map), [entities.md](systems/entities.md), [health.md](systems/health.md), [core-subsystems.md](systems/core-subsystems.md) (`WorldReadyPhase.TileMapLoaded`)

---

### 1.18 Structural impact traffic unmeasured

Every landed hit on a structure now sends `RpcStructuralImpact`, and any non-steel break sends one per destroyed tile. A shot on a structure drops its `RpcPlayAudioSource`, so gunfire traffic should fall, but nobody has measured the net change; the owner dropped that measurement from [ambience-and-impact-audio](../archive/architecture/2026-11_ambience-and-impact-audio.md). Measure it if [test-server.md](../milestones/test-server.md) T3 runs over budget during a firefight.

Same class, found at `06316a98`: one Map Editor edit re-sends whole-map state to every client.
Each `SetFloorDecalCommand.Apply` calls `SyncFloorDecalsToClients` (`TileSubSystem.cs:264-285`, every
chunk, unbatched — a 30-tile drag sends 30 snapshots), and `AreaSubSystem.NotifyAreaVisualsChanged`
(`:1172-1226`, every chunk's room ids, names and ambience) runs from 11 call sites. Send changed
chunks batched per command group; keep one full snapshot for late joiners (M).

### 1.19 Server trusts client input in several ServerRpcs

**Blast radius: high (public sandbox server) — trend: getting worse (each feature adds RPCs)**

**ServerRpcs closed 2026-12-02:** all 48 of 84 ServerRpcs that skip ownership carry an `[AuthorityCheck]` with a real
kind (analyzer SS3D0002), and G1's unchecked set is empty. What's left is the broadcast bullet and the opposite
failure below. History: 43 of 74 ServerRpcs used `RequireOwnership = false`. Most check permissions (`ServerSettings`,
`MapEditorStopFlow`, `EntitySubSystem.CmdSpawnLatePlayer`), but these do not. `ServerRpcAuthorityAuditTests` (tech-debt G1) lists every
ServerRpc of this kind with its check; the holes below are its `Unchecked` entries.

- ~~Console commands at `AccessLevel User` run on the server for any player.~~ Fixed by the console
  rework (henkhooft/SS3D#223): `accessgrant`, `accessrevoke`, `accesspreset` and `spawn` need Administrator, and an unknown
  command gets an answer instead of throwing. `CommandRegistryTests.RealCommands_ServerCommandsBelowAdminAreSelfOnly`
  (tech-debt G2) fails on any new server command below Administrator that isn't listed as self-only
  (today only `ghostjump`).
- **Combat one-shots** are still named by the client (`HumanoidBodyStateMachine.CmdFireTrigger`), but since
  tech-debt P1.6 the server replicates one only while the matching swing, shot, reload or throw it accepted is
  under way (`ClientTriggerRules`), and it picks melee vs ranged stance from its own inventory. Server-fired
  one-shots come with the upper-body model, [contributor-scale debt](2026-12_contributor-scale-debt.md) Phase F. Owner-sent pose state
  (`CmdSetThrowReady`, `CmdSetMovementIntent`) is unvalidated: F3.

- **Client-to-server broadcasts have no authority gate.** Analyzer rule SS3D0002 and G1 cover ServerRpcs only. Ten
  `ServerManager.RegisterBroadcast` handlers take client input with no recorded check: round state change
  (`RoundSubSystemBase`), ready-up, character appearance, user authorization, job preferences, comms and OOC send
  and history, bug reports, and the protocol hello. Each needs its check audited before the gate extends to them.

**The opposite failure:** server re-validation runs the same strict `CanInteract` (for Drop, a 0.1 m
LOS hit tolerance) against a server pose that lags the client, with no tolerance and no player
feedback — the likely cause of [#192](https://github.com/henkhooft/SS3D/issues/192). One rule for both:
the server derives positions itself and validates with an explicit lag margin. Since tech-debt P1.9 step 1, a refused
interaction logs the failing check (`InteractionPipeline.ExplainNotViable`) and, for Drop, the LOS miss and the
server/client eye delta; the margin itself waits on playtest logs (plan Q5).

### 1.20 Hand actions and upper-body pose have no single owner

**Blast radius: medium-high (every new hand action, animation phase) — trend: getting worse**

§1.2 settled who owns collapse/death presentation, not the upper body.

- **Three server "act at the clip frame" timers**, each with different checks: melee connect
  (`CombatInteractionNetwork.cs:653-677`), throw release (`.Throw.cs:463-474`), interaction hand actions
  (`InteractionController.Animation.cs:155-181`). Throw ignores a pending hand action and vice versa
  (`.Throw.cs:343`, `.Animation.cs:121`), against the animation pass's "one pending hand action" rule.
- **"Can act" is defined five ways:** `Hand.CanUseHand` (`Hand.cs:58-66`),
  `HumanoidBodyStateMachine.CanPerformAction` (`:449`), `CombatDummyBootstrap.cs:81`, and the two timers.
  `Hand.CanUseHand` also blocks the 2.2 s stand-up since tech-debt P2.8 (it used to let a body shoot or melee then); the five rules still need merging (F1).
- **Pose:** `AnimationOrchestrator` arbitrates priority from its own timers (`:476-558`);
  `HumanoidIkController` reads Animator state hashes with a hard-coded swing list (`:17-22`) while the
  orchestrator derives its list from the swing table (`:109`); `Ragdoll` writes the Animator and
  toggles the orchestrator and state machine directly (`:476-507`, `:731`, `:790-793`, `:874`). The
  snapshot's `BodyState.Ragdoll` repeats `Presentation`. The facing rule is copied
  (`.Throw.cs:175`, `.Animation.cs:88`).
- **Effect timing keys on name strings:** `InteractionAnimation.cs:208-231` picks clips by
  `GetGenericName()`; `"Drop"` is hard-coded (`HumanInventory.cs:348`, `:410`). Renaming an
  interaction silently changes when its effect lands.

**Worse since 2026-11-09:** the three timers are still there (melee `CombatInteractionNetwork.cs:707-729`, throw
`.Throw.cs:356-383`, interaction `.Animation.cs:28`), and new "can act" predicates appeared: `Hand.CanActNow`,
static `Hand.CanUse`, `BodyDraggable.CanDraggerAct`, `HumanoidDropPoint` / `HumanoidDragHold` (`IsKnockedDown ||
reach`). The procedural layer added about seven per-frame pose writers, ordered only by script execution order
(TurnLean −20 … HandRelease 30); `HumanoidPointGesture` (26) is one more, giving way to the reach, the drop and the
drag hold by reading their weights. Pointing's arm rule (`BodyAttention.MayRaiseArm`) is built on `Hand.CanActNow`
rather than adding another. `CmdSetThrowReady` and `CmdSetMovementIntent` store any owner-sent value and pose
the server's hit zones. One-shots now travel as `BodyTimeline` events and `NetworkAnimator` is gone, which helps.

**Fix:** one server `HandActionScheduler` with one slot and one `CanAct(hand)` rule; interactions
declare their own animation hint; the server fires one-shots after validating; IK reads one
upper-body model; the procedural pose writers run in one ordered pipeline; the orchestrator is the only
Animator writer (M–L). Scheduled as [contributor-scale debt](2026-12_contributor-scale-debt.md) Phase F (the November P4.1–P4.3, P4.5).

### 1.21 Item holder and visibility are written by many classes — resolved 2026-12-15

See §6.

### 1.22 Map Editor trusts the client's partial map and assumes every command succeeded

**Blast radius: medium (remote editors, sandbox) — trend: new**

- **§1.17 reappears:** remote editors validate placement against their AOI-limited mirror
  (`ConstructionHologramManager.cs:813-820`, `:1106`) and drop "invalid" cells before sending; delete
  targets also come from the client map (`:923-1005`). Spawn points never reach clients, so remote
  admins cannot see or delete them. `PlacedItemObject` is added at runtime (`PlacedItemObject.cs:59`), so
  on a pure client item picking (`MapEditorCursorPick.cs:54`, `ConstructionHologramManager.cs:1261`)
  never finds one and selects the tile under it. Let the server decide validity; show "unknown" when a
  chunk is missing; anchor observer visibility to the editor camera.
- **`MapEditorView` rebuilds on any state change** (`_vm.StateChanged += Refresh`, `:100`, including
  toasts and undo state), rebuilding the palette grid and open popovers. This is the root cause of three
  Pitfalls in [map-editor-creative-hooks.md](systems/map-editor-creative-hooks.md). Split the event (M).

### 1.23 World-simulation suspension — resolved 2026-11-10

See §6.

### 1.24 `SS3D.Systems` is one tangled assembly

**Blast radius: high (compile iteration, hidden coupling) — trend: getting worse**

1,340 runtime files / ~190k lines on 2026-12-04 (904 / 115k on 2026-11-09, +65 %); 29 asmdefs depend on it. UI
Toolkit files inside it went 26 → 44 and `Systems/Testing` 1.5k → 5.7k lines, still built into every player. At
`06316a98`: 894 runtime files / ~114k lines; 25 asmdefs depend on it. Among 36 top-level `Systems/*` folders, 53
pairs depend on each other. Tile, meant to be a base layer, uses 19 other folders (12 even without
MapEditor/MapImport: `Tile/Connections/` holds electricity, pipe and disposal rules; `TileSubSystem`
imports Atmospherics and Persistence; `TileMap.Clear` calls into Area and Tile markers,
`TileMap.cs:826-859`). The core (Tile / Area / Atmos / Electricity / Entities / Inventory) is one
strongly connected component, so a split by domain is expensive.

**A split by edge works now** — move high-fan-out, low-fan-in leaves into outer assemblies that
reference Systems:
- **MapEditor + its UI** (~8.9k lines inside Tile).
- **Test automation:** `Testing/AutomationSubSystem.cs` (1,328 lines, 13 Systems namespaces) has no
  `#if` and is created in every build by `SystemsBootstrap.cs:88`, gated only at runtime by
  `-testscript=`. Move it to an `SS3D.Automation` asmdef compiled under a harness/CI define.
- **IngameConsole, BugReports.**
- **UI views inside Systems:** 26 files (~11k lines) use `UnityEngine.UIElements`. The inverse problem:
  the MachineInterface UI assembly hosts 11 gameplay device controllers (~2.8k lines, e.g.
  `FilterInterfaceController.ApplyControl` → `Filter.Toggle()`), so content prefabs depend on a UI
  assembly, and `UI.Shell` is accumulating feature views (BugReport, RoundEnd, MainMenu) because it is
  the only UI assembly Systems may reference.

**Guardrail (tech-debt G4):** `SystemsFolderCycleTests` counts pairs of `Systems/*` folders whose runtime
`using SS3D.Systems.X` lines point both ways and fails if the count rises. Its cap is 50, and the count is exactly 50
(2026-12-04); counting fully qualified references too gives 55 (§1.36, A3).

**Procedural Animation Viewer (2026-12-20):** `Systems/Entities/Humanoid/Procedural/Viewer` is 104 files, 29.6k lines, and only
5.4k of them sit under `#if UNITY_EDITOR`, so the clip and hold editors ship in every player. It also re-derives game rules
"as the game does" (the limp threshold, `ViewerInjuries.cs:17-18`; run, stagger and Downed capabilities,
`ProceduralAnimationViewer.cs:288-293`; one-handed gun holds, `:392`), so clips get tuned against copies that can drift.
Move it to an editor or dev assembly and have it call the real rule functions (G3).

That removes ~25k lines from the recompile set (L). Scheduled: automation and UI views in [contributor-scale debt](2026-12_contributor-scale-debt.md) Phase G
(the November P8.1, P8.5); the device controllers in C2 (P7.8); the Map Editor, console and bug reports stay deferred
in the November Phase 8.

### 1.25 `SubSystems` registry lifecycle bugs and `Get` misuse — resolved 2026-11-10

See §6.

### 1.26 `com.unity.entities` installed for one unused World — resolved 2026-11-11

See §6.

### 1.27 Tick-driven systems share no clock — resolved 2026-11-11

See §6.

### 1.28 Persistence contributors deserialized by a central switch — resolved 2026-11-11

See §6.

### 1.29 UI widget and host duplication

**Blast radius: medium, compounding — trend: getting worse**

- HUD/menu/MI visibility handling is copy-pasted (`MainHudSubSystem.cs:757-892` vs.
  `StoragePanelHost.cs:204-306`) and had drifted (StoragePanel didn't hide for the map editor until
  tech-debt P2.7 added the same subscription). One arbiter replaces both copies: [contributor-scale debt](2026-12_contributor-scale-debt.md) I3
(the November P7.2, pulled forward).
- Window drag exists four times (`StoragePanelView.cs:333`, `MachineWindow.cs:82`, `PanelDragManipulator`, and the admin
  inspector's head drag, `AdminInspectorView.cs:806`); the press-to-drag threshold has three values in five places (4 px in
  `OocColumnView`, `CharacterWindowView` and `LobbyView`, 5 px in `DragGesture`, 6 px in `StorageSlot`). Counted 2026-12-20.
- The visual layer (tokens, buttons, frames) is §1.45.
- The shared `InventorySlot` lives in `UI/MachineInterface/Components`, forcing MainHud, StoragePanel
  and Examine to reference the MI assembly. Move it and the manipulators into `SS3D.UI.Shell` or a new
  `SS3D.UI.Widgets`.
- Shared scaffolding is unused: `UiBinderBase` has zero subclasses (the three new MI binders skipped
  it); `PanelAnimator` has one consumer while `MainHudView` and `MachineInterfaceHost` hand-roll DOTween.
  Adopt or delete.
- The base `SS3D.UI` assembly is down to `LocalizeFont` (on the condemned `PlayerCanvas.prefab`) and
  `GlobalUiVisibilityControllerView` since tech-debt P3.3; it goes when that prefab is purged.
- `RespawnPrompt` is all inline styles and rewrites its label every frame (`:70-84`, `:96-127`).

### 1.30 `HumanoidPredictedMovement` disabled but maintained — resolved 2026-11-11

See §6.

### 1.31 Every container's contents replicate to every client

**Blast radius: medium — trend: stable**

`AttachedContainer._storedItems` is a SyncList sent to every observer, so a client holds the contents of every pocket, bag and locker it observes, whatever the UI shows. Examine's closed-container rule and Search's hidden pockets ([examine.md](../design/examine.md) §5) are therefore enforced in the UI only; a modified client reads them. The same holds since then for `HealthDebugDetail` (per-zone and organ state, `HumanHealthController.cs:62`), which the
health scanner reads, and for paper page sides (`NetworkedCanvas.cs:54`, up to 2 × 48 KB per paper, pockets and bins
included). None of the ~160 SyncTypes from the FishNet 4 port uses `SyncTypeSettings` read permissions. Closing it needs per-container observer conditions (contents sent only to whoever opens, carries or legitimately sees them), which touches all of inventory and FishNet observer setup — its own effort, not part of [2026-11_examine-and-action-feedback](2026-11_examine-and-action-feedback.md).

- Related: [inventory.md](systems/inventory.md), [examine.md](systems/examine.md)

### 1.32 Recipes copy FishNet's behaviour-list rebuild — resolved 2026-12-03

See §6.


### 1.33 Features extend through central files

**Blast radius: medium, compounding — trend: getting worse with every contributor**

New content is added by editing shared lists, so parallel branches conflict and merges drop entries
(touch counts between 2026-11-09 and 2026-12-04):
- **Items:** `ItemSizeWeightTable` (8), `AudioContentPrefabRecipes` (8, keyed by prefab name),
  `ExamineIdentificationKeySetup` (4), `Data/Generated/Items.cs` (7), plus the `Items` database and Addressables
  group assets.
- **Machine-UI devices:** `MachineInterfaceIds`, `MachineInterfaceNetworkRegistry` (one hand-written
  `Register<TSnapshot>` each), `MachineUiCatalog` (three properties and an if-block each), `MachineUiAssetCatalog`,
  its builder and `MachineInterfaceControlIds`, about 5 touches each. The controllers live in the UI assembly (11 → 15).
- **Automation:** `AutomationSubSystem` (23), a 43-case opcode switch plus 9 `Handles(x)` guards.
- **Body events:** `BodyTimeline.Events.cs` (11), the `EventKind` enum and `ApplyEvent` switch.
- **Shared assets:** `Sounds.asset`, `DefaultPrefabObjects`, the Examine shared data; merges have dropped entries
  (`57eb3dca7`, `128c5428f`).

Console commands (`CommandRegistry`) and admin inspector kinds (`InspectorKinds`) are already found by type: a new one is a new file. Machine part grades are read from their prefabs (`StockPart`, found by `StockPartCatalog` in the item database): a new grade is a new prefab.

Fix: [contributor-scale debt](2026-12_contributor-scale-debt.md) Phase C.

### 1.34 No session-scope or start-order contract

**Blast radius: medium-high — trend: recurring (about 10 fixes since October)**

§1.16 and §1.25 settled the session state machine and the registry, but each static, DDOL host and subscription
still invents its own reset (`sceneUnloaded`, `OnStopNetwork`, Unity-null checks), and they keep leaking into the
next session or round: invincibility statics (`ac6f264b`), a HUD flag pointing at a destroyed subsystem
(`1d51ca7dc`), unsubscribes gated on `IsOwner` that is already false (`51dca3f2d`, `30419e64a`), audio and storage
panels after Leave (`6006293f3`), decals and atmos into the next round (`1727a1df2`). Static `Instance` / event /
collection sites went 23 → 45. Start order is just as implicit: FishNet 4 starts tile objects before
`TileSubSystem.Start` (`1cae3c1aa`), and appearance can arrive before the rig is built (`925b6a798`). Fix:
[contributor-scale debt](2026-12_contributor-scale-debt.md) Phase E.

**2026-12-20: the most frequent bug class, and Phase E hasn't started.** About 20 lifecycle-leak and 14 start-order fixes
since October; four landed 2026-12-16 to 12-19 (`347aa216`, `ac9c1867`, `8ffa7f2d` static bot claims, `c0e1d563`
`RoundEndBeat.SkipNext`). Counted (*verified*): no `ISessionScoped`; 86 `SubsystemRegistration` resets, which run on a domain
reload and not on Leave or a new round; 39 `DontDestroyOnLoad` hosts; about 1,134 `+=` against 720 `-=` in runtime code.
The static per-cell registries of §1.39 belong to the same fix.

**2026-12-20: partially resolved by Phase E** (`feature/session-scope`, one PR). Every static, DDOL host and
`SubsystemRegistration` hook now declares a lifetime, and `SessionScope` resets it on Play Mode, on session begin and
end, and on round end ([core-subsystems](systems/core-subsystems.md)); `KeepAcrossScenes` is the only
`DontDestroyOnLoad`; SS3D0013/0015/0016 and the Growth counters stop new undeclared state, and `SessionScopeScenarios`
fails on a leak after Leave or a round restart. Subsystems are awaited with `SubSystems.WaitForRegistered`. Left: the
grandfathered SS3D0013/0015/0016 sites (pragmas, which may only fall), the `+=`/`-=` imbalance, the `OnChange`
recompute rule's sweep (Phase L3), and the per-cell registries' `CellMap<T>` (§1.39), which only get a Round reset so far.

### 1.35 Editor passes, build breaks

**Blast radius: medium — trend: new (about 8 fixes since October)**

No PR check builds a player or a server, so editor-only code ships: STP and decal shaders stripped (`f61fdfab`,
`e496b5a3e`), a `using` and event hooks under `#if UNITY_EDITOR` (`e0e549d6b`, `dac17a6e1`), a RunLocally RPC that
throws on a GPU-less dedicated server and kicks the player (`43f096fad`). Found by release builds or players. Fix:
[contributor-scale debt](2026-12_contributor-scale-debt.md) B2 and A4.

### 1.36 Guardrails erode instead of holding

**Blast radius: medium — trend: getting worse**

- `ClassSizeRatchetTests` (G3) entries were raised five times in three weeks: `MapEditorSubSystem` twice,
  `HumanoidLocomotionBlendSetup`, `Ragdoll`, `InteractionController`, `AttachedContainer`. Each raise absorbed 90–220
  lines that the 10 % slack had let through unquestioned, then added new slack on top. Only `AutomationSubSystem` was
  lowered.
- G3 counts a file toward the first type it declares, so a struct above a partial class hides that file:
  `CombatInteractionNetwork` is 1,622 lines but reads as 1,067 (`ThrowReadyState`, `.Throw.cs:20`); `EntitySubSystem`
  1,046 as 697, `RoundSubSystem` 1,000 as 709, `CommsSubSystem` 959 as 900.
- Files of 800–899 lines went from 5 to 18, and nine unlisted types sit at 881–900, stopping just under the cap rather
  than splitting. 19 commits since October exist only to satisfy the ratchet.
- `SystemsFolderCycleTests` (G4) is at its cap of 50 and reads `using` lines only; counting fully qualified
  references gives 55, including a hidden Combat↔Tile cycle (`TileMap.cs:534`, `:900`, `:952`).
- UNT0008 (`?.` on Unity objects) is still hidden; the rough `?.` count grew 1,547 → 1,590 since the gate merged.

**Partly paid 2026-12-04:** G3 has no slack, resets entries to exact sizes and sees partial files behind a helper type. G4 and UNT0008 remain: [contributor-scale debt](2026-12_contributor-scale-debt.md) A3–A4.

### 1.37 Bundled PRs pass review

**Blast radius: medium — trend: paydown started 2026-12-04**

The independent review rated scope 🟡 and passed RE-SS3D/SS3D#1615 (about ten features, 11,654 lines, ~2,870
read) and #1569 (~50,700 lines, ~2,000 read, a UI bible and research notes beside the animation work). Most of
each PR got no reviewer but the human approver, and a split was only a suggestion. Since [review decision
34](2026-11_independent-review.md#decisions) a bundled delivery is a confirmed blocker. Still open: the regression
re-run with both PRs added.

### 1.38 Renderer and URP config has no contract

**Blast radius: medium (every visual feature) — trend: new (about 7 fixes since October)**

Four URP tier assets and one renderer are shared, mutable config that runtime code also writes
(`PlayerDisplayApplier`). The rendering path flip-flopped Forward → light limits → Forward+ (`9c72f17ec`,
`2847b6caa`); a renderer-feature material was destroyed on renderer rebuild (`efa66978`); the AO texture format and
STP broke on GL and builds (`69dbbb2b`, `f61fdfab`, `32c6e8e7b`). Each got a test only after it broke. Fix:
[contributor-scale debt](2026-12_contributor-scale-debt.md) B7.

### 1.39 Copied shapes in new features

**Blast radius: low-medium — trend: new**

Patterns that were copied instead of shared, each the template the next feature will copy:
- Static per-cell registries keyed by bare `Vector2Int`, with no map identity, beside TileMap's own grid: five when first
  listed (`WallPanels.cs:68`, `WallMountStandoff.cs:22`, `FloorPaintView.cs:24-26`, `ElectricCableConnectivity.cs:31-32`,
  `SelectionPickContext.cs:74`), about 14 fields in 10 classes on 2026-12-20 (the floor liquid views, `FloorLiquidFire`,
  `NpcFootprints`, `WallPanelSides`, `AtmosSentWind`, `ClientSightTiles`). Each needs its own reset (`5b8388fd`, `df0e5a28`).
  Fix: a `CellMap<T>` keyed by `TileCoord` and map identity, the PR after Phase E (E-34); Phase E gave the registries a Round reset only.
- **Open, lock and storage gates, about nine times.** `SupplyCrate`, `ExtinguisherCabinet`, `MaintenancePanel`, `ApcCover`,
  `SubstanceContainer` and `LockerDoor` each keep their own open flag (`NetworkedOpenable` is used only by
  `ContainerInteractive`); five ID-lock toggles (Locker, SupplyCrate `:355-400`, Emitter `:250`, BotControls `:124-141`, the MI
  gate) check access three different ways; the generic `AttachedContainerLock` is on no prefab. `IStorageAccessGate` (6
  implementers) is pull-only, so closing open panels when a gate shuts is copied in Locker and SupplyCrate and missing in the
  other four. Fix: one `Openable` and `IdLock` pair, whose gate raises a change the container system acts on.
- **Held tools are identified five ways:** `AssemblyToolCheck`, the `ConstructionTool` component (whose enum has Welder 0
  where `AssemblyToolKind` has 1), `HeldItems.Holds`, three copies reading `e.Source` (`Nuke.cs:387`, `SyndicateBomb.cs:302`,
  `MaintenancePanel.cs:102`; they miss the HUD radial, the bug `AssemblyToolCheck` was written for), and inline asset-id
  compares. About 17 tool interactions (wrench ×5, pry ×5, cut and screw ×4) are each their own `DelayedInteraction` class
  with its own delay, sound and narration. Fix: one `ToolKind` resolver and a data-driven "tool step on target" interaction, as
  Assembly steps already are.
- **Cloning a live object for display, five times,** each copy forgetting a different strip step (`MagazineDrop.cs:61`,
  `SupplyCrateContentsPreview`, `Item.cs:773`, `OfflineHumanoid`, `ConstructionGhostPresenter.cs:89`): `5b00b4d8`, `8154bbe5`,
  `f2c9f531`, `1fa8b78f`. Fix: one display-clone helper that strips network, physics, audio and behaviour components.
- **Cursor picking in about 14 places** with different masks, ranges and trigger handling (`ReticleReadout.cs:115` hits
  triggers, `StoragePanelHost.cs:709` ignores them at 100 m, `ConstructionItemPick.cs:66` at 500 m), so the reticle and the
  click can disagree. Fix: one pointer-pick service with named query profiles.
- **Machine-UI control rules, three copies each:** the device, the MI controller and the client prediction each clamp and
  step a control (scrubber flow `ScrubberController.cs:193` vs a literal 10 in `ScrubberInterfaceController.cs:98` and
  `MachineOptimisticControlHandlers.cs:214`; the mixer step 5). 19 of 23 snapshots repeat the same header, copied again in
  their hand-written serializers; two access models (`AccessGatedMachineInterfaceBehaviour`'s shared SyncVar vs
  `VendingMachineController`'s per-connection state). About 19.5k lines over 20 devices. Fix with C2: a device declares each
  control once (id, range, step), and the server and the prediction both read that.
- `ConstructionPlacementSubSystem` (`:486-571`) re-implements `DelayedInteraction` (pending action, cancel reasons,
  progress ring) because interactions need a target object and hull-hole cells have none.
- `AtmosSystemsViewSource` and `PowerSystemsViewSource` (~885 lines each) share one shape with no base. Lower than it looks:
  1,277 of their ~1,770 lines still differ after normalising names, so a base saves 300–400 lines and the drift risk is low.

The registries, locks, tools and machine controls are scheduled in [contributor-scale debt](2026-12_contributor-scale-debt.md)
E1, I5, M5 and C2; fix the rest when the next feature would copy it again.


### 1.40 State with no single owner

**Blast radius: high (the most frequent and hardest-to-see bug class) — trend: getting worse**

A 2026-12-04 audit listed every piece of state that two or more classes write. Where one owner combines requests
or reasons, the bug history is quiet: doors (`AirLockOpener`), lights (`LightPower.ApplyLightState`), round state,
ID access, audio volumes, and `RendererHiding` for `forceRenderingOff`. They are the templates. These have several
direct writers, and the last one to write wins:

| State | Writers | Evidence | Owner after the fix |
|---|---|---|---|
| Item holder and parent | **Fixed in Phase D step 1:** the replicated `Item.Holder`, applied by `ItemPlacementApplier` on every peer; `LocalHolder` is gone | RE-SS3D/SS3D#1536, henkhooft/SS3D#208, `5e7bb867d` | `ItemPlacementApplier` (§1.21) |
| Item physics (`isKinematic`, colliders) | **Fixed in Phase D step 3:** named holds (`ItemHolds`: `WallMount`, `Bolted`, `NukeSlot`) combined in `ItemPhysics`, not per-frame re-asserts | `ca91e01dc` (a C4 charge floated after its wall broke) | `ItemPhysics` (D4) |
| Item release and despawn | **Fixed in Phase D step 2:** every release and delete goes through `ItemLifecycle`, which tracks loose items on the map; SS3D0009 flags an Item despawn or a live-item `TryPlaceItem` elsewhere, tests included | `614056cd6`, `ca91e01dc` | `ItemLifecycle` (D2) |
| `Renderer.enabled` | **Fixed in Phase D step 4:** FishNet owns `enabled` on a NetworkObject's renderers; SS3D hides them only through `RendererHiding` (new `Severed`, `Gibbed`, `StyleOff` reasons, later `EffectIdle` and `Staged`), and SS3D0009 lists who may write either property. `PlacedTileObject` no longer re-enables tile renderers: FishNet's cache keeps the ones it switched off | `417fafc1e` | `RendererHiding` (D-16, D-18) |
| Body bone physics: `Collider.enabled`, `Rigidbody.isKinematic` (new 2026-12-20) | Colliders: `StowRegistry` `:143`, `:187` (snapshot and restore), `HumanAnatomyController` `:194` (severed zone), `AnatomyNode` `:58`, `HumanGibbing` `:186`, `GibRemains` `:154`, `OfflineHumanoid`. Kinematic: `Ragdoll.ToggleKinematic`, `RagdollMuscles` `:318`, `:363`, `AnatomyNode` `:63`, `HumanGibbing` `:194`, `OfflineHumanoid`; `RagdollMuscles` `:340` infers who owns a bone from its current value. *Verified:* `RagdollMuscles.Wake()` makes every bone non-kinematic with no stow check, and every push calls it, so a resting stowed body can get bones under physics with colliders off. A limb severed while stowed gets its colliders back on unstow | traced, not run | K1: `BodyPhysics` |
| `Light.enabled` on a body's lights and held lights (new) | `StowRegistry` `:152`, `:195` turns them off on stow; *verified:* `HandheldLightVisuals.ShowLevel` `:216` writes `enabled` every frame gated only on `Item.IsShown`, so a lit flashlight held by a stowed body shines; `LightPower`, `GameplayLightGuard`, `ServerVisualsUtility` | — | K3 |
| `NetworkSystemsHub.prefab` components (new) | The full rebuild (`SessionWorldLifecycleEditorMenus.cs:135`), five append recipes (Admin, FloorLiquid, Napalm, Construction, ActionMessage) and the Substances recipe | §4 | M4: one idempotent hub recipe |
| Body root transform, `CharacterController.enabled` | Standing and Downed bodies: only the server's movement step, which takes movement, wind, shoves, drag and `BodyMover.ServerTeleport` as requests ([body network](systems/body-network.md)). Left: the get-up writes the root on each peer that blends it (`Ragdoll.AlignToHips`, `TurnToHips`, `StandUpClearance.ClearRoot`, `RagdollPoseBlend`); the server's is the one that counts, and the owner takes it from the reconcile. **2026-12-20:** that holds for owned bodies only. A body nobody owns (disconnected, SSD) has three movers, `BodyDraggable.StepController` `:352`, `:566` (which also turns the root in `TurnAfterPull` `:627`), `Ragdoll.MoveUpright` (blast, wind) and `BodyMover`; about 10 classes write the humanoid root in all. `CharacterController.enabled` is computed twice with different rules (`HumanoidLivingController.ApplyCharacterControllerOwnership` `:169-186` checks knockdown, `Ragdoll.ToggleController` `:796` doesn't), and six more classes toggle it around a move and restore it | `16b9f5041`, `ce342326b` | K2: the get-up and unowned bodies as step requests; ghosts and silicons keep their own movers |
| Keyboard focus | `InputArbiter`'s context stack and UI Toolkit's own focus and navigation; 14 views opt in to text capture one by one | `07f6990aa`, `43caeff0d` | I1 |
| Hand actions and "can act" | §1.20 | §1.20 | F1 |
| Animator `enabled` and layer weights | `enabled`: five writers on 2026-12-20, `Ragdoll` `:814`, `AnimationOrchestrator` `:322`, `RagdollPoseBlend` `:109`, `:117` (forces it off), `ProceduralHumanoidAnimator` `:247`, `:336`, `:416` (snapshot and restore; `OnDisable` turns it back on), `OfflineHumanoid` `:93`. Layer 3: `AnimationOrchestrator` `:838` (0 unless Seated or Crawling, every snapshot), `Ragdoll.Downed` `:80`, `:106` (1 for the Downed pose, then turns the orchestrator back on), `RagdollPoseBlend` `:112` (zeroes every other layer, never restores) | inferred remote layer-3 race | F4, moved into K |
| Knockdown timer | `ServerKnockdown` adds, `AtLeast` takes the max, Blast and Wind write `_knockdownTimer`; the ragdoll fall into Downed keeps its own clock (`DownedRagdollFall`), which `AtLeast` and `HealthBodyPresentation` both ask about (`IsRagdollingIntoDowned`); health hands off through a latch; armor blocks stun on ranged hits but not melee | owner decision pending | I2: `KnockdownLedger` |
| HUD surface visibility | `MainHudSubSystem.ApplyVisibility` `:1071` and `StoragePanelHost` `:350` each keep their own reasons; hand-picked sorting orders | `1d51ca7dc` (fixed in both copies) | I3 (November P7.2, pulled forward) |
| Material property blocks | `Selectable` `:263-273` clears the whole block (`SetPropertyBlock(null)`) when it carried a selection colour, over `EmissiveMaterialSlots`, power visuals, airlock lights, paper, style; soot (`CharacterSootView`, `ClothSoot`) reads, merges and rewrites its slots every frame, so it recovers from a wipe a frame later. Two more whole-block wipers by 2026-12-20: `StructuralIntegrityPresenter` `:120` on every child renderer when an object returns to Intact (66 machine prefabs), and `HandheldLightVisuals` `:325` | `faecf6894`, `fab2edb2` (x-ray), `5b00b4d8`, `8154bbe5` | I4 |

Lower: camera FOV (the map editor's isn't restored), the movement-speed formula copied three times in
`HumanoidLivingController` (the coast copy drops gear; the playback copy `:50` has no health or seat factor), a locker's lock
(the public SyncVar `Locker.IsLocked` has four writers: `LockLockerInteraction` `:92` and `UnlockLockerInteraction` `:94` write
`.Value` directly, `RestoreSetup` `:132` and the admin `ServerSetLocked` `:206`), `SimulationChannel.Paused` as a plain bool
beside `WorldSimSuspension` (for atmos: the map editor, `AtmosDebugController` `:140`, a blind toggle that can undo the editor's
pause, and `AtmosSubSystem`'s reset), `ClientConnectionRecovery.FailureUiOwnedElsewhere` (set by two classes, cleared by one), and
`Mind.CharacterName` (`EntitySubSystem` `:357`, admin `CharacterInspectorKind` `:93`).

**Copied predicates of one rule** (2026-12-20), the read side of the same problem:
- "On the floor" (`IsKnockedDown || IsDowned`) in seven places (`HumanoidLightAim` `:113`, `HumanoidPointGesture` `:140`,
  `MopStroke` `:131`, `BodySoles` `:263`, `Spillable` `:249`, `FootstepAudio` `:174`, `HandheldLightVisuals` `:251`); none counts
  getting up, while `CombatDummyBootstrap` `:85` uses `IsKnockedDown || IsGettingUp`.
- "Incapacitated" five ways: `CharacterLootUtility` `:45` (`Dead || !Conscious`), `OperativeUplinkController.IsDowned` `:157`
  (Critical counts), `LocalSpeechEmitter.CanSpeak` `:52` (Critical can't speak), `LocalSpeechListener` `:53` (Critical can hear),
  `BodyWaste` `:224` and `HealthPersonalAudioMapper` `:39`.
- "Dead" from two sources: about 20 sites read `HealthSnapshot.State`; `AirlockDoorway` `:162` and `LocalSpeechEmitter` `:52`
  read `Ragdoll.Presentation`, which can lag it.
- "In reach": `VendingMachineController.InReach` `:528` and `WirePanelController.InReach` `:323` are the same copy;
  `ThrowOutInteraction` `:34` builds its own range.
Fix: shared `IsOnFloor`, `IsIncapacitated` and `IsDead` on the health snapshot (I6), beside F1's `CanAct`.

**Why the body rows came back after body network state.** [Body network state](../archive/architecture/2026-12_body-network-state.md)
(shipped 2026-12-05) gave the body one replicated timeline and the server as its only producer, and its guards (SS3D0006,
`BodyChannelPrefabTests`, the `mppm` body scenarios) hold. Its Decision 5 kept presentation local and named no owner for the
local component state, and A4 ruled out analyzer rules for broad Unity setters such as `isKinematic`. Three later features each
added a writer to that unowned state: gibbing (`b12d27a6c`, 12-10), ragdoll rest (`d9ccfd8bc`, 12-15) and the disposal unit's
stow (`0b65790f2`, 12-16). Each works alone; the bugs are where two meet. Contributor-scale Decision 8 makes a closing effort
name an owner and a lock-in for state it leaves local, and K4 extends SS3D0009 to these properties.

**Rule:** one owner computes the state from requests or reasons; nothing else writes it. A second writer is a
review blocker (November Decision 2), and once an owner lands, `[SingleWriter]` makes it a compile error
([contributor-scale debt](2026-12_contributor-scale-debt.md) A6).

### 1.41 Creatures can't take a mind

**Blast radius: medium (every system that reads `Entity` as "a person") — trend: stable until ghost roles are designed**

NPCs (`Systems/Npc/`, [npcs.md](systems/npcs.md)) are server-run and not `Entity`s: no `Mind`, no owner, no input. That
was deliberate, as the full humanoid stack is too heavy for a rat, but ghost roles (`observer.md` §9: mice, drones,
hostile mobs) will want a player in some of them. What is already ready, and what isn't:

- **Ready:** the brain's only output is an `NpcIntent` (goal, hurry, target, bite), which the mover and bite act on.
  A player driver can fill the same struct on the server from input, so the mover, bite, health and corpse code stay.
- **Not ready:** `Entity` stands for "a person" in about 55 files (interactions, comms, vision, health, gamemodes) and
  `EntitySubSystem.SpawnedPlayers` in about a dozen (round end, gamemode win checks, `GhostJumpRoster`, airlock
  proximity, `TileAoiVisibility`, `LockerDoor`). A creature that became an `Entity` would be counted as crew, open
  airlocks, and get the humanoid HUD. Possession also needs: a mind swap into the creature and back out on death
  (`SwapMinds`), a camera and FOV from its `ViewPoint`, a creature HUD, owner input sent to the server (the NPC mover
  is server-run, so no prediction), bite-by-click, reconnect reclaim, and a creature that keeps its brain off while a
  mind is in it.

**Fix, when ghost roles get a design:** keep `NpcActor` as the body, and add a small possession seam rather than the
humanoid stack: a mind slot on the creature (an `Entity` split into "controllable body" and "crew member", or a separate
`IControllable` the mind code accepts), and a server-side input-to-`NpcIntent` driver that replaces the brain while a
player is in. Before that lands, the `SpawnedPlayers` and `Entity` readers that mean "crew" need an explicit crew
query, so a possessed rat doesn't end the round or count as a survivor. Raised by the owner 2026-12-12; not building
it now, as there is no ghost-role design to build to and the seam above keeps it cheap later.

### 1.42 Peers compute rules from their own inputs

**Blast radius: high (invisible in host play and EditMode) — trend: new as an item, about 22 fixes since October**

A rule that decides gameplay is evaluated on each peer from what that peer has, instead of once on the server and read by
the others: wading read the client's drawn liquid, which a dedicated server doesn't have (`e7108a90`); the server's wind sample
differed from the owner's (`2fbbed7d`); auto-fire rate came out as cooldown plus ping (`898b4670`); stance was never sent
(`99169db7`); inventory taken in `OnStartServer` was false on clients (`6db5f403`); also `1758fca4`, `0e7322f6`, `8e0b31b6`,
`ad9c1fef`, `2850a27f`. FishNet 4's host-only behaviour adds about 8 more (`4ae1fc1a`, `1b207541`, `4c832d82`, `473c39ae`).
§1.10 records that multiplayer verification is optional; this records the cause.

The `[Server]` and `[Client]` attributes make it worse. `DISABLE_QOL_ATTRIBUTES` is defined for Server and Standalone
(`ProjectSettings.asset:885`, `:887`), so they do nothing there (*verified*), yet runtime code carries 570 `[Server]`
attributes, and the audit found an in-code guard after about 13. The code reads as guarded when it isn't (`5c7b0630`,
`ca004bc2`). AGENTS.md states the rule; nothing enforces it.

**Fix** ([contributor-scale debt](2026-12_contributor-scale-debt.md) Phase L): the rule "the server derives it, peers read it",
stated once in the networking map and blocking in review; an analyzer error on `[Server]` and `[Client]` in SS3D code, with the
sites converted to `IsServerInitialized` / `IsClientInitialized` guards folder by folder; a parity check in the PR's PlayMode
set where a remote client reads the value the server computed.

### 1.43 Interactions are identified by name strings

**Blast radius: medium — trend: getting worse (each interaction adds a string)**

153 `GetGenericName()` implementations. Each string does three jobs: the wire identity (`InteractionIdentifier(genericName,
componentIndex)`), the server's fallback match (`InteractionDispatch.cs:33-40` takes the first interaction of that name on any
component), and the animation key (`InteractionAnimation.ChooseClip`, a 49-case switch at `:292`, plus `InteractionFacing.cs:25`
and `InteractionController.Animation.cs:40-44`, which renames "Toggle" to "LightSwitch"). "Pickup", "Dispose", "Wrap" and
"Unwrap" are each used twice; `PickupInteraction` and `StackPickupInteraction` share an identifier on the same item and only
`CanInteract` tells them apart. "SupplyCrateOpen" gets no clip where "OpenLocker" does, and renaming an interaction silently
drops its animation. §1.20's string bullet is one symptom.

**Fix** (I7): a typed interaction id, unique and checked by a test, and an animation kind declared on the interaction instead
of the central switch.

### 1.44 Content recipes are both generator and source of truth

**Blast radius: medium-high (every new item) — trend: getting worse**

93 per-item and per-machine editor recipes, about 21.4k lines (of 178 `*Setup`/`*Recipe`/`*Builder`/`*Baker` files, ~36k lines).
About 60 % of each is one pipeline: copy a template prefab, bake the mesh, `SetItem`, wire examine with C# string literals,
register in the Items database, map folder and sounds, rebuild `MapEditorCatalog`. Across them: 437 path constants, 756
`FindProperty("…")` calls (they fail silently when a field is renamed or becomes a SyncVar, `fb39d9db`), 12 private catalog
rebuilds, 19 direct string-table edits, 11 copies of "keep the owner's rest rotation on a rerun". Only 27 of 665 world-object
prefabs are variants, so a template fix never propagates.

Gameplay data has no single owner here either: an item's weight is set by `SetItem` (24 calls), by 13 recipes writing
`_weight` directly, then overwritten by `ItemSizeWeightTable` (201 entries keyed by prefab path); correctness depends on
aggregator order. Collision materials live in `AudioContentPrefabRecipes` (38 commits since November, the top churn file).
Reruns have overwritten hand tuning (`8cef03a2`, `767144d8`, `6db5f403`) and copied the wrong asset (`27721a05`). About 25
recipes (~5.5k lines) are on no aggregator and no menu, and no CI job runs any recipe. Adding an item touches its recipe, an
aggregator, `ItemSizeWeightTable`, the materials map, `Items.cs` and `MapEditorCatalog.asset`.

**Fix** (Phase M): an `ItemDefinition` asset per item as the only writer of name, examine text, size, weight, material, sounds
and map-editor family; one builder that creates or updates a real prefab variant and touches only fields the definition
declares; one registry-sync pass; the central tables become validators. Custom wiring is done once on the variant and its
script deleted. Removes about 13–15k lines and the per-item central edits.

### 1.45 The UI has no single design system

**Blast radius: medium (visual drift, every new surface) — trend: getting worse**

§1.29 tracks the plumbing; this is the visual layer (2026-12-20).
- **Three token families:** `--ui-*` (the UI bible's target, `Tokens/ui-tokens.uss`, 28 files), the older `--ss3d-*` (66 files,
  58 of them Machine Interface) and `--ss3d-diegetic-*`. The shell's root sheet is still the old one (*verified*,
  `UiShellAssetPaths.cs:22`); the bible's tokens are opt-in per surface. 17 more files define private tokens (`Lobby.uss` 36,
  `ItemHolds.uss` 259).
- **Literals:** about 1,050 hard-coded colours (237 distinct) in 69 of 101 USS files; 774 literal font sizes in 43 values
  (13.6, 17.85, …) against two type tokens; 35 radii; about 125 colour and 19 font-size assignments in C#. Inline-only views:
  `PaperEditorView` (95 inline styles), `CanvasVisuals`, `AlertStackDebugMenuView`, `DelayedProgressRingSubSystem`, `RespawnPrompt`.
- **Building blocks:** `ui-controls.uss` holds one shared control (`UiSelect`) and no button. 26 surface-named button families;
  11 close buttons; about 8 hover-label copies and no shared tooltip; 56 header/title rule pairs in 41 files; the map editor alone
  has 7 panel frames; four toggle and six status-chip widgets, all in `UI/MachineInterface/Components`, which is the de facto
  kit in the wrong assembly.
- **Islands:** Round end (0 tokens, 67 literals), the paper editor, the debug menus; Machine Interface and Examine are a
  parallel system. `ScreenEffectsSubSystem` builds a live uGUI canvas at runtime. Two PanelSettings assets have no references.

**Fix** (Phase N): `ui-tokens.uss` at the shell root with `--ss3d-*` as aliases to retire, about six type sizes, diegetic as a
scoped skin; Button, CloseButton, WindowFrame, Tooltip, Toggle and StatusChip in a widgets assembly with MI's generic components
(P7.1); and a guard first, so the counts only fall.

### 1.46 Physics queries have no conventions

**Blast radius: medium — trend: about 8 fixes since October, new as an item**

Each query picks its own layers and trigger handling: 24 `GetMask("Default")` strings, and 32 of 71 queries leave trigger
handling to the project default (`49f44f35`, `c0e1d563`, `4b44dcde`, `2fce27b1`, `6368814d`). *Verified* live bug:
`CarryRules.IsWallBetween` (`CarryRules.cs:96`, added `a1c52052`) casts against the `Walls` layer, which no prefab, scene or
code uses, so it is always false; `a2b5a87c` fixed the same mistake for the carp on 2026-12-11. **Fix:** named query profiles
(walls, items, bodies, pointer) in one helper, and a test that every layer a profile names is used by some asset (J1, with the
pointer service in §1.39).

---

## 2. Hot-path GC / performance debt (tracked, partially paid down)

PR henkhooft/SS3D#13 fixed a first wave of per-tick allocation ([merge guide](../archive/architecture/2026-11_merge-guide.md#hot-path-performance) § Hot-path
performance): `TileCoord` boxing on dictionary lookups, atmos GPU-upload allocations, pipe-network
list churn, and `SubstanceContainer.AsReadOnly()` on bleed ticks. The pattern keeps recurring in new
code rather than being structurally prevented (no analyzer/test flags a new per-tick `List.AsReadOnly()`
or `new float[]` in a hot loop) — treat every new tick-driven system (atmospherics ports, area
recompute, electricity distribution) as needing the same review pass PR henkhooft/SS3D#13 did, not as automatically
safe because "the pattern was fixed once."

- Full list of pitfalls-with-fixes: [tile.md](systems/tile.md), [atmospherics.md](systems/atmospherics.md), [substances.md](systems/substances.md) § Pitfalls
- **Coimbra PackageCache GC (Editor):** `ServiceLocator.GetChecked` builds `$"..."` assert messages every call (~724 B); `EventSystem.Invoke` pairs with unconditional `String.Format` in deep profiles. Lives in `com.coimbrastudios.core` — do not patch PackageCache; cache `IEventService` / avoid hot-path `GetChecked`, or vendor later. Area/device tile resolution still recomputed per electricity tick (`TileMap.TryGetAreaId` / `GetTileInFront`) — defer a cache pass after re-profile. See [core-subsystems.md](systems/core-subsystems.md).

**Guard (planned, [contributor-scale debt](2026-12_contributor-scale-debt.md) A5):** an analyzer can't judge allocation without a growing exception list, so the
guard is a budget: `mppm:breach-budget` already reads GC per `SS3D.Clock.*` channel, and it asserts a per-channel
limit instead of only logging it. The procedural animation layer (~19k lines, every frame on every peer) and the 30 Hz
`BodyTimeline` motion stream have had no profiling pass yet.

**Per-tick allocation, measured 2026-11-11 (tech-debt P6.2).** Every `SimulationClock` channel fires inside an
`SS3D.Clock.<name>` Profiler marker, so a capture shows each sim's per-tick GC directly (`mppm:breach-budget` with
the Profiler recording; the call-stack recording mode slows the host enough to break the MPPM client's timeouts).
Fixed: electricity 80 → 0 B per tick (two `foreach` over `IReadOnlyList<AreaRecord>`); health ~3 KB → ~0 per body
for the simulation itself: `HealthSnapshot` and `HealthDebugDetail` are `[SyncVar]` structs and FishNet compared
them with `EqualityComparer<T>.Default`, which boxes and reflects without `IEquatable<T>` (now
`BlittableEquality`); `HumanInventory.Containers` copies its list and `AttachedContainer.Items` was a LINQ `Select`
(now a struct enumerator); `OrganSimulation.GetStoredOrganFunction` boxed its enumerator; `TileQueryService.
TryGetOccupancy` allocated a layer array per call (now `TileMap.TryFillTileLocations` into a reused buffer); the pipe
simulation boxed `IReadOnlyDictionary.Values`. Left, in the editor:
- health ~950 B per tick, all in the local player's `MainHudSubSystem` alert update (`SnapshotChanged`), which runs
  twice per tick on a host (the SyncVar `OnChange` and `PublishSnapshot` both raise it). A dedicated server has no HUD.
- atmos at rest ~120 B per tick in `AtmosVisualizationBridge.PublishSnapshot` (host visuals). During a breach with
  a remote client ~2 KB per tick: `AtmosDirtyChunkTracker.Update` ~560 B and FishNet's `RpcApplyChunkPatch` send
  ~380 B (call stacks weren't recoverable; the editor capture also includes Burst's one-time JIT under
  `SS3D.Atmos.Sim`).

**Server ragdolls, measured 2026-12-05 (body network state P5.4).** Every ragdoll runs on the server now. On the editor
host, 16 combat dummies cost 16.2 ms/s of `Physics.Simulate` standing and 34.6 ms/s lying ragdolled (baseline 5.9),
so about 1.2 ms/s each; body update time went from 1.9 to 12.6 ms/s. The `BodyNet` line read the same (11.8 → 33.3 ms/s
physics). None of the 224 lying bones ever sleeps: `Ragdoll.AlignToHips` writes the root and hips transforms every
frame, which moves every bone and keeps the island awake. Turning off `RagdollSmoothing` saves about 6 ms/s, and
the bones still don't sleep. Fix candidate: skip the align while the hips move under a millimetre, then measure again.
Playtest `BodyNet` lines set any budget (body network Decision 14).

**Floor liquid step at scale, measured 2026-12-15 ([matter model](2026-12_matter-model.md) `perf-big-room`).** Already on
develop: a 30 L flood over 5,041 tiles costs 22.7 / 31.9 ms a liquid step (p50 / p95), over the 1.0 ms Decision 58 asks; Firststation's
1,558-tile flood took 5.4 / 10.6 ms on develop and 4.95 / 10.3 ms after the matter model's Burst port. Most of it is
`FloorLiquidHazards` (13.5 ms: `FloorLiquidFloating.Find` runs a `Physics.OverlapBoxNonAlloc` per deep tile every step,
and it and `FloorLiquidHeat.Feel` walk every wet tile through `TileCoord` lookups) and `FloorLiquidSurge` (6.3 ms: a level
flood never settles, so every tile stays awake and takes the extra passes). Benchmark: `Testing/performance/matter_perf.py`
([runbook](../../Testing/performance/README.md#matter-budget)). Paydown is the matter model's phase 7 (Decision 59).

**Body network follow-ups** ([body network](systems/body-network.md)): the motion sample is raw floats, not quantized
(Decision 3 asks for quantized); `CmdMotion` takes every owner sample that arrives, with no rate guard (the server no longer relays them, so a flood costs only server CPU); a teleport bit in the
motion sample (watchers ease a short server move over one tick); a ragdoll on a dedicated server hasn't been run.

---

## 3. Prefab / mega-object composition debt (tracked in [agent-first-composition.md](2026-07_agent-first-composition.md))

That doc is the canonical register for condemned UI and prefab composition debt (§ Condemned UI, §
Prefab composition debt tables). Don't fork a duplicate list here — see 1.1 and 1.8 above for the
two items from that table with the highest current risk, and check that doc directly for the full
tables before starting any redesign that touches `Human.prefab` or a condemned surface.

---

## 4. Known correctness bugs living in shipped infrastructure

- **Dedicated server vs. real client:** selection outline and drop interaction broke when a real
  client connected to a dedicated server build; not root-caused. Tracked as [test-server.md](../milestones/test-server.md)
  T3; origin in [2026-07_headless-dedicated-server.md](../archive/architecture/2026-07_headless-dedicated-server.md) § Known issues.
- **Multiplayer harness gaps:** mouse/screen-space interaction and pocket/container round-trip are
  not covered by the automated harness yet, so regressions there ship silently.
  [Multiplayer testing](systems/networking-session-testing.md).

Found 2026-12-20 (fix list: [contributor-scale debt](2026-12_contributor-scale-debt.md) Phase J):
- **Carrying ignores walls:** `CarryRules.IsWallBetween` is always false (§1.46). *Verified.*
- **Stowed bodies:** `RagdollMuscles.Wake()` ignores stow, a limb severed while stowed gets its colliders back, and a held
  flashlight shines inside a locker (§1.40). The light and the missing check are *verified*; the fall through the floor is traced, not run.
- **The hub rebuild wipes the hub's settings.** "SS3D/Bootstrap/Rebuild NetworkSystemsHub Prefab"
  (`SessionWorldLifecycleEditorMenus.cs:135`) builds a new hub from its type list (complete today) and copies each component's
  settings from `Game.unity`, which no longer contains those systems, so about 14 asset references reset to defaults (player,
  mind and human prefabs, starting roles, the nuke gamemode, the reagent registry, sounds, comms styles). It also opens
  `Game.unity` without asking. [editor-tooling-tiers](2026-07_editor-tooling-tiers.md), networking-session.md and
  agent-first-composition.md still point to it.
- **Cleanbot recipe resets cargo prices:** `CleanbotRecipe.cs:59` runs "Reseed Supply Catalog" by menu path, which rewrites
  `SupplyCatalog.asset`. *Verified.*
- **Reseeding tools that revert later edits:** "Apply Job Kits" (`JobKitSetup.cs:28`) and the Examine localization migration
  (`ExamineLocalizationEditorMenu.cs:28`, `:44`, which rewrites the English table and every ExamineData asset).
- **ID access is bypassed in every editor session:** `IdAccessDevSettings.AllowConsoleAccessEditing` defaults to `true` under
  `UNITY_EDITOR || DEVELOPMENT_BUILD` and the server honours it (`IdAccessSubSystem.cs:226`), so access bugs can't show in editor
  play. *Verified* default; whether release builds define `DEVELOPMENT_BUILD` is unchecked.
- **A client grows about 250 MB a minute** (to 6.7 GB, recorded in `248fa0d1` on 2026-12-16). The commit adds a census
  tripwire; the cause is unknown.
- **Tests that pass with their fix removed** (`d516ebb3`, `1703666d`, `a57e454d`, `8cef03a2`, `2ca6110e`, `9f369ca0`) guard
  nothing.

---

## 5. Accepted design deviations (not debt — do not "fix" without a design change)

Several intentional divergences from design docs are already recorded as accepted, not scheduled for
rework, each directly in its owning system map: Main HUD fully hides rather than layers under machine
UI ([inventory.md](systems/inventory.md) § Design deviation), Area is APC-seeded rather than
auto-detected ([area.md](systems/area.md)), combat's primary click always swings rather than requiring
a hover target ([combat.md](systems/combat.md)). Examine's hover name tooltip used to be listed here; the
2026-11 revision of [examine.md](../design/examine.md) §4 made it the design. Listed
here only so this doc doesn't accidentally get read as "these are bugs" — they are direction calls,
not quality problems.

---

## 6. Resolved

*(Move items here with the PR/commit that closed them, so the register shows real progress rather
than only growing. Keep a one-line stub under the old §1.x number so external citations still resolve.)*

### 1.2 Body presentation authority — 2026-07-23

`Ragdoll` owns replicated `BodyPresentationState` (`Locomotion` / `Collapsed` / `Dead`) and is the
sole applier. Health writes intent via `BodyPresentationIntent`; dual death/unconscious reinforce
RPCs removed. Movement / bridge / orchestrator read `Presentation`.

- **Closed by:** this session's body-presentation refactor (TECH_DEBT 1.2 plan).
- **Not in this close:** ghost/mind-swap redesign; collapse animation content; prefab strip.
- Related: [2026-07_body-presentation-authority.md](../archive/architecture/2026-07_body-presentation-authority.md), [health.md](systems/health.md), [entities.md](systems/entities.md)

### 1.3 Interaction Discover contract — 2026-07-23

Discover semantics locked: candidates vs `FilterAndSort` viability; `InteractionEntry.IsSourceOnly` /
`SourceOnly()` for Drop; `InteractionEvent.HasPoint` replaces zero-point sentinel; source discovery
receives hit `context`. Pickable≠rangeable (missing wall-mount colliders) remains open under the
framework map.

- **Closed by:** `0499ab7cd` on `cursor/interaction-discover-contract` ([2026-07_interaction-discover-contract.md](../archive/architecture/2026-07_interaction-discover-contract.md)).
- **Not in this close:** forcing one extension gate style; wall-mount colliders (pickable≠rangeable).
- Related: [interactions-framework.md](systems/interactions-framework.md), [interactions-runtime.md](systems/interactions-runtime.md)

### 1.6 Crafting dead-code purge — 2026-07-23

Obsolete `CraftingSubSystem`, hand/tool `Craft`, `GirderCraftable`/`RecipeIngredient`, crafting menu
uGUI, recipe assets, `CraftingRecipes` database/Addressables group, and generated recipe refs removed.
Empty-hand outline pollution from `OpenCraftingMenu` discovery is gone with the extension.

- **Closed by:** this session's crafting deletion (TECH_DEBT 1.6 plan).
- **Not in this close:** future freeform crafting per [design/crafting.md](../design/crafting.md);
  optional leftover `InteractionIcons.Crafting` sprite/codegen entry (lookup never used that id).
- Related: [crafting.md](systems/crafting.md), [interactions-framework.md](systems/interactions-framework.md)

### 1.7 Legacy scene-based subsystem registration (gameplay) — 2026-07-23

Gameplay SubSystems are code-owned: `SystemsBootstrap` (DDOL process-wide) + `NetworkSystemsHub`
(Online spawn). Boot/Game no longer place per-system SubSystem GameObjects
([2026-07_session-world-lifecycle.md](../archive/architecture/2026-07_session-world-lifecycle.md) Phase 3h).

- **Closed by:** `b74f47123` (Phase 3h hub + scene strip); post-ship hardening `ab79afee2` (ServerMeta
  boot ownership), `b57f3974e` (PlayerCamera lazy resolve); smoke hardening (Selection/Armed
  `TryGet`, Disconnecting suppress).
- **Not in this close:** UiShell / MainHud / StoragePanel `RuntimeInitializeOnLoad` — agent-first
  follow-on **(b)**. Also residual: content-prefab `SubSystem`s (PlayerCamera / Radial / Armed /
  MapEditor) that still register when Game loads before hub Online — consumers use `TryGet` until
  those move to bootstrap/hub ([2026-07_session-world-lifecycle.md](../archive/architecture/2026-07_session-world-lifecycle.md)).
- Related: [core-subsystems.md](systems/core-subsystems.md), [2026-07_agent-first-composition.md](2026-07_agent-first-composition.md)

### §4 `C` double-bound (Cancel vs Help/Harm) — 2026-07

The default input scheme moved Cancel Interaction to **Backspace** and intent to **F**
([2026-07_default-input-scheme.md](../archive/architecture/2026-07_default-input-scheme.md); [inputs.md](systems/inputs.md)).

### 1.16 Session/world lifecycle — 2026-07-23

Session FSM, Empty offline, world-readiness graph, `PrepareRound` gate, `SystemsBootstrap`, and
`NetworkSystemsHub` shipped under
[2026-07_session-world-lifecycle.md](../archive/architecture/2026-07_session-world-lifecycle.md) (`Status: shipped`).

- **Closed by:** `77f4d9798` / `84401b2fe` / `b74f47123` (phases 1–3h); follow-up Play Mode fixes on
  `cursor/session-world-lifecycle` as above.
- **Deferred elsewhere (do not reopen this item):** reconnect exponential backoff; UI-host bootstrap
  consolidation.
- Related: [networking-session.md](systems/networking-session.md), [core-subsystems.md](systems/core-subsystems.md)

### 1.23 World-simulation suspension — 2026-11-10

`Core/WorldSimSuspension` is one ref-counted, disposable scope. Map load (`TileSubSystem`), station template
restore (`PersistenceSubSystem`) and DMM import (`MapImportApplier`) each take one; atmos and electricity check
`IsSuspended` every tick, and electricity rebuilds its graph once the last scope closes. A load inside another
load no longer resumes the sims early. Opening the Map Editor takes no scope (plan Decision 10), so a host's editor
no longer pauses atmos and power for everyone; `DisposalSubSystem.CapsulesPaused` went with it.

- **Closed by:** tech-debt P2.2 (`WorldSimSuspensionTests`).
- **Not in this close:** pausing channels instead of systems waits for the `SimulationClock` (P6.1); an admin
  "freeze world" control is the owner's call.
- Related: [map-editor-creative-hooks.md](systems/map-editor-creative-hooks.md), [tile.md](systems/tile.md)

### 1.11 Analyzer gate replaces StyleCop — 2026-12-02

One SS3D Roslyn analyzer (`Packages/com.ss3d.analyzers`, source `Tools/Analyzers`) whose five rules are compile
errors: no `SubSystems.Get<T>()?.`, `[AuthorityCheck]` on open ServerRpcs, no `FindObject*`, no uGUI/TMP, naming.
Grandfathered sites carry a reasoned suppression whose count only falls; UNT0007 and UNT0023 are Error.

- **Closed by:** `feature/analyzer-gate` ([plan](../archive/plans/analyzer-gate.plan.md)).
- **Not in this close:** UNT0008 (321 sites, see §1.11 stub).
- Related: [analyzer-gate](systems/analyzer-gate.md)

### 1.25 `SubSystems` registry lifecycle — 2026-11-10

`SubSystems` resets its quit flag, error suppression and registry on `SubsystemRegistration`, so Play Mode
without a domain reload no longer inherits a quit that makes every `Get` return null. `Unregister` removes only
the registered instance, `TryGet` / `Get` treat a destroyed Unity object as missing, and the 35
`SubSystems.Get<T>()?.` sites use the new silent `GetOrNull<T>()`.

- **Closed by:** tech-debt P2.3 (`SubSystemsRegistryTests`).
- **Not in this close:** removing the `FindObjectOfType` fallback from `Get` (P6.4, after a period of logging hits).
- Related: [core-subsystems.md](systems/core-subsystems.md)

### 1.26 `com.unity.entities` — 2026-11-11

`AtmosWorld` (the only `Unity.Entities` user) and the package are gone, so no default ECS World runs in players
or the dedicated server. The Burst job code lives in `Atmospherics/Jobs` (`SS3D.Atmospherics.Jobs`, namespace
`SS3D.Systems.Atmospherics.Jobs`); Burst, Collections and Mathematics were already direct dependencies.

- **Closed by:** tech-debt P3.1.
- Related: [atmospherics.md](systems/atmospherics.md)

### 1.30 `HumanoidPredictedMovement` — 2026-11-11

Deleted with its call sites (`Ragdoll`, `HumanoidLivingController`, `CombatDummyBootstrap`,
`CharacterPreviewBooth`) and `HumanoidController.PublishPredictedLocomotionVelocity`. `HumanPrefabRecipes` now
strips components whose script was deleted (`HumanPrefabHygiene.RemoveMissingScripts`), which took it off
`Human.prefab`. `HumanoidLivingController` is the only movement path. The dead
`HumanoidBodyStateMachine.ApplyKnockback` went too.

- **Closed by:** tech-debt P3.2, P3.5 (protocol 43).
- **Not in this close:** server-authoritative movement; a prediction effort would be its own doc.
- Related: [entities.md](systems/entities.md)

### 1.27 Tick-driven systems share no clock — 2026-11-11

`SS3D.Core.SimulationClock` runs on FishNet's `TimeManager.OnTick` and feeds named fixed-rate channels that keep
the remainder: `atmos` (5 Hz; the simulation and air alarms), `electricity` (5 Hz) and `health` (1 Hz, all bodies on
one channel). Atmos's `Update` accumulator, electricity's `FixedUpdate` timer (which reset to zero, so it ran
nearer 4.5 Hz), the per-body health timers and the air alarm's `InvokeRepeating` are gone. `WorldSimSuspension`
pauses the channels that opt in (atmos, electricity), and electricity rebuilds its graph from the channel's
`Resumed` event. Clients run the electricity channel themselves, so the empty 5 Hz `RpcInvokeOnTick` ObserversRpc
is deleted (protocol 44).

- **Closed by:** tech-debt P6.1 (`SimulationClockTests`).
- **Not in this close:** `UniTask.Delay` loops in Rounds and movement's own `TimeManager.OnTick` use stay as they
  are: neither is a fixed-rate world simulation.
- Related: [core-subsystems.md](systems/core-subsystems.md), [atmospherics.md](systems/atmospherics.md), [electricity.md](systems/electricity.md), [health.md](systems/health.md)

### 1.28 Persistence contributors deserialized by a central switch — 2026-11-11

`IPersistenceContributor.DeserializePayload(string)` replaces the switch in `PersistenceSubSystem`; each
contributor reads its own payload type. No schema change.

- **Closed by:** tech-debt P6.3.
- **Not in this close:** the Persistence↔Tile folder cycle: `PersistenceSubSystem` and the Tile contributors still
  use Tile types directly, and `TileSubSystem` still imports Persistence (P8.6).
- Related: [persistence.md](systems/persistence.md)

### 1.32 Recipes copy FishNet's behaviour-list rebuild — 2026-12-03

- **Closed by:** the FishNet 4 port ([body network state](../archive/architecture/2026-12_body-network-state.md) Phase 3). FishNet 4 lists a NetworkObject's behaviours at runtime, so the eight `RebuildNetworkBehaviours` copies and the `ManagedObjects.InitializePrefab(nob, -1)` calls had nothing left to write and were removed.

### 1.21 Item holder and visibility — 2026-12-15

- **Was:** where an item is held and whether it renders were written by `AttachedContainer`, `ContainerItemDisplay`,
  Disposal and three release-to-world copies, each guarding one more network arrival order with a per-peer
  `Item.LocalHolder` (henkhooft/SS3D#203, #208, RE-SS3D/SS3D#1536). On 2026-12-14 the dedicated server showed it twice:
  machine cells loose at the world origin for clients out of the machine's range, and a client despawning an
  out-of-range locker destroyed the items under it.
- **Closed by:** [contributor-scale debt](2026-12_contributor-scale-debt.md) Phase D, one PR in five steps. FishNet's host
  renderer cache keeps to each object's own renderers and keeps the ones it switched off across a rebuild (step 0,
  `SS3D patch` in `NetworkObject.InitializeRendererCollection`). A replicated holder (`Item.Holder`) that
  `ItemPlacementApplier` applies the same way on every peer; `LocalHolder` is gone (step 1). Every release and delete
  through `ItemLifecycle`, which tracks loose items on the map (step 2). Named physics holds (`ItemHolds`) instead of
  per-frame re-asserts (step 3). `RendererHiding` reasons for every hide on a NetworkObject's renderers, so FishNet alone
  writes their `enabled` (step 4, then the pet heart, liquid stream, icon clone, test automation and `PlacedTileObject`
  moved off `enabled`). SS3D0009 locks each owner; `ItemPlacementCheck` logs a peer whose placement diverged.
- **Still open:** the owner's hand check (locker, medkit, throw, quick equip, host and remote); the
  `[ItemPlacement] diverged` line in `known_unity_bad.patterns` a week after merge (D-23); NetworkTransform sync is still
  toggled on every peer, not server-only as D-21 planned; `HumanHandLeft` isn't severed with its arm (pre-existing).
