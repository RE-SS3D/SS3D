> Code paths: Tools/Analyzers/, Packages/com.ss3d.analyzers/, Tools/ci/growth_check.py, Assets/Scripts/SS3D/Attributes/AuthorityCheckAttribute.cs
> Entry points: SS3D.Analyzers (Roslyn DLL), AnalyzerSuppressionRatchetTests, ServerRpcAuthorityAuditTests (G1), Tools/ci/growth_check.py
> Status: shipped
> Verified: 78f1104f3 — 2026-12-21

# Analyzer gate

## Overview

One SS3D Roslyn analyzer whose rules are **compile errors**, so a violation fails the Unity compile and with it
the required **EditMode** CI status. There is no warning tier. A grandfathered site carries a suppression at the
site with its reason (`[System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D000N:…", Justification = "…")]`
on the member or type, or `#pragma warning disable SS3D000N // reason`), and an EditMode ratchet stores the count
per rule, which may only fall. Rules apply to SS3D code by path (`Assets/Scripts/SS3D/`, `Assets/Scripts/Tests/`);
"runtime" rules skip editor code (a path with `/Editor/` or an assembly name containing `Editor`) and test code.

#### SS3D0001
No `?.` on `SubSystems.Get<T>()`: `Get` logs an error on a miss, so `?.` calls the miss both a bug and expected. Use
`SubSystems.GetOrNull<T>()?.` where a miss is expected, else resolve once and branch.

#### SS3D0002
A ServerRpc with `RequireOwnership = false`, or a `Vector3`, `GridPoint`, `Quaternion`, `GameObject`, `NetworkObject` or
`NetworkBehaviour` parameter (or array of one), carries `[AuthorityCheck(AuthorityKind.…, "reason")]` naming the
server-side check. Same scope as guardrail G1, which re-checks it by reflection and allows `Unchecked` only for
Phase 1 items. It doesn't cover client-to-server broadcasts
([TECH_DEBT §1.19](../TECH_DEBT.md#119-server-trusts-client-input-in-several-serverrpcs)).

#### SS3D0003
No `FindObjectOfType`/`FindObjectsOfType`/`FindObjectsByType`/`FindFirstObjectByType`/`FindAnyObjectByType`,
`GameObject.Find*` or `Resources.FindObjectsOfTypeAll` in SS3D runtime code. Register in `SceneRegistry<T>`, use a SubSystem or a serialized reference.
Reasoned exceptions: [TECH_DEBT §1.12](../TECH_DEBT.md#112-scene-wide-findobjectsbytype-calls-in-gameplay-code-not-just-editor-tooling).

#### SS3D0004
No `UnityEngine.UI` or `TMPro` types in SS3D runtime code; new UI is UI Toolkit ([AGENTS.md](../../../AGENTS.md)). The nine
grandfathered views are suppressed at type level, so the rule doesn't catch new uGUI inside them; review does.

#### SS3D0005
Private instance fields `_camelCase` unless `[SerializeField]`/`[SerializeReference]`; private static fields and
private constants PascalCase, except a private static `_camelCase` field backing a property of its PascalCase name;
events PascalCase (no `On` prefix required). Protected and public fields are out of scope. Applies to tests too.
`.editorconfig` encodes the same convention for Rider.

#### SS3D0006
A humanoid body's replicated state goes through its one tick-stamped timeline ([body network](body-network.md)
Decision 1). Runtime code under `Systems/Entities/Humanoid/` declares no SyncVar or SyncObject (FishNet 3's attributes, or
FishNet 4's `SyncVar<T>` and synced collections) and names no `NetworkTransform` or `NetworkAnimator`. It landed after
that effort's Phase 2 had moved every body channel onto `BodyTimeline`, so it has no suppressions and allows none. The rule reads code only: the components on `Human.prefab`
are checked by that effort's EditMode prefab test (`BodyChannelPrefabTests`).

To send new body state instead (Protocol-Bump: yes either way):

- **A discrete change** (something that happens at a tick): a new `EventKind` in `BodyTimeline.Events.cs`, a `[Server]` method that calls
  `ServerEvent`, its case in `ApplyEvent`, and a line in `EventsOnSpawn` if a late joiner needs the current value.
- **Continuous state** (a value every tick while it changes): a field on `BodyMotionSample` (`BodyMotion.cs`) with its `Differs` check and
  its line in `BodyMotionSampleSerializer`, captured in `HumanoidBodyStateMachine.MotionNow` and shown in `ShowMotion`/`ApplyMotion`.

The rule's scope is the folder: a body-motion SyncVar on a `Human.prefab` component that lives outside `Entities/Humanoid/` gets past both
checks.

#### SS3D0007
No FishNet 3 patterns in SS3D code (game, editor and tests): the project is on FishNet 4 ([body network](body-network.md)
Decision 12). Each diagnostic names the 4.x replacement, so code written from 3.x examples is turned around rather than shimmed. It flags
`[SyncVar]` and `[SyncObject]` (a `readonly SyncVar<T>` field read through `.Value`; a synced collection needs no attribute); a
`SyncVar<T>` field used as its value (compared, interpolated or passed on without `.Value`); any FishNet member FishNet marks
`[Obsolete]`, with the replacement its message names (`IsServer`, `IsClient`, `IsHost` → `…Initialized`, `ReadString` →
`ReadStringAllocated`, `ReadByte`/`WriteByte` → `…UInt8Unpacked`, …); prediction v1 (`PredictedObject`, a `[Replicate]` or
`[Reconcile]` method with an `asServer` parameter); and `using` on a `PooledWriter` or `PooledReader` (FishNet 4's go back with
`Store()`). Some of these are compile errors on FishNet 4 as well. It landed with the port, with no suppressions, and allows none.

#### SS3D0008
No Coimbra player-loop event raised by Coimbra's async loops in SS3D runtime code: `PreLateUpdateEvent`, `FirstUpdateEvent`,
`PostTimeUpdateEvent`, `FirstFixedUpdateEvent` and the rest of `Coimbra.Services.PlayerLoopEvents`. Coimbra starts those loops
from `Actor.Start`, which it compiles only with `UNITY_ASSERTIONS`, so they fire in the editor and development builds and
never in a release build. v0.22's owner root draw listened to `PreLateUpdateEvent`: in release builds the root jumped once per
tick, the procedural gait read each running jump as a teleport, and running bodies snapped to idle. For a per-frame hook at a
player-loop phase, add a UniTask `IPlayerLoopItem` with `PlayerLoopHelper.AddAction` (`HumanoidLivingController.OwnerRootDraw`).
Coimbra's `UpdateEvent`, `LateUpdateEvent` and `FixedUpdateEvent` come from MonoBehaviour listeners and stay allowed. Editor
code and tests are out of scope. It landed with the fix, with no suppressions, and allows none.

#### SS3D0009
State with one owner is written only by its owner (contributor-scale debt A6). A field, property or method marked
`[SingleWriter("Full.Type.Name", …)]` (`Assets/Scripts/SS3D/Attributes/SingleWriterAttribute.cs`) may be written only from
its declaring type, the named writer types and types nested in them: an assignment, `ref`/`out`, increment or compound
assignment, a mutating call (`Value`, `Add`, `Remove`, `Clear`, `Dirty`, …) on a SyncType or collection the member holds, or
any call of a marked method, so a public mutator can't launder the write. Writers are full type names rather than `typeof`,
so naming one adds no reference between folders. Unity and FishNet members with the same convention go in the analyzer's
`Table`, since they can't carry the attribute. SS3D code (game and editor) is in scope; tests set state through reflection.
Owners so far, from Phase D: the item holder (`Item.SetHolder`, its writers the containers, `ItemLifecycle` and the
disposal pipes), what `ItemPlacementApplier` applied (`AppliedPlacement`, `AttachedContainer.AppliedItems`),
`Item.Deleting`, and the holds (`Item.ServerSetHold`: `TimedCharge`, `SyndicateBomb`, the `Nuke` and `ItemLifecycle`). The
`Table` holds FishNet's `NetworkTransform.SetSynchronizePosition` and `SetSynchronizeRotation`, writer `ItemPlacementApplier`,
and Unity's `Renderer.forceRenderingOff` and `Renderer.enabled`. Matter ([matter model](../2026-12_matter-model.md) Decision 72): `IMatterReservoirs` and `IMatterHolder`'s `Take`, `Put` and `AddHeat` have the ledger (`MatterLedger`, `MatterHolderReservoirs`) as their only writers, which reaches every implementation through the interface mark, and each reservoir's own mutators (atmos's cell writes, the floor's tiles and store, canister and pipe-network stock, a container's ledger members) name only the ledger site or their own solver. `forceRenderingOff` is written through `RendererHiding`,
plus a few components that own a renderer nothing else hides or reset a local copy. `enabled` is FishNet's on a host
(`SetRenderersVisible`), so only components whose renderers no NetworkObject caches (outlines, wind, tracers, local copies,
editor bakes) and the dedicated-server-only `ServerVisualsUtility` and `EmissiveMaterialController` write it. The same rule keeps Item despawns in `ItemLifecycle`: a FishNet `Despawn` of an Item, its `gameObject`,
`GameObject` or `NetworkObject` anywhere else is flagged, and a despawn through an untyped GameObject logs
`[ItemLifecycle] … despawned without ItemLifecycle.ServerDelete` from `Item.OnStopServer` in editor and development builds.
Releases go the same way: a `TryPlaceItem` on the map's construction service that passes a live item (`existingItem`) is a
hand-rolled release (take it out of its container, pose it, track it) and is flagged outside `ItemLifecycle` and the tile
system's own plumbing; placing a new item from an asset, as the map editor does, passes none. A release that skips the map
altogether can't be seen statically: `ItemPlacementCheck` logs it at run time (`is loose but not on the map`).
The body's and items' local state is frozen too (contributor-scale debt K4, 2026-12-20): `Rigidbody.isKinematic`,
`Animator.enabled` and `Animator.SetLayerWeight`. The table can't see whether a component sits under a body or item root,
so each entry lists every type that writes it; a body's bones have one, `BodyPhysics` (K1), and so has its Animator, `BodyAnimator` (F4)
(`AirlockPanelMotion` is listed too: it owns the doors' animators, not a body's). `Animator.enabled` is
`Behaviour.enabled`, matched by the type it is reached through; a write through a variable typed `Behaviour` isn't seen.
`Collider.enabled` and `Light.enabled` have no entry: most of their writers are furniture, effects and test automations, so a
list would only grow (TECH_DEBT §1.33). The rule looks at where the write is instead: code in `Systems.Entities.Humanoid`,
`Systems.Health` or a held item that shines (`HeldLights`: flashlight, welder, stun baton) switches a collider only through `BodyPhysics` and a light only through
`BodyLight`. It switches a `CharacterController` only through `CharacterControllerOwnership` (K2). Body code that lives elsewhere isn't seen.
It allows no suppression.

#### SS3D0010

Reagents go by registry index at runtime ([matter model](../2026-12_matter-model.md) Decision 60 (3)): every reservoir and
network message names a reagent by its `ushort` index, and string ids are for authoring and saves. In SS3D runtime code, a
call that passes a `string` to a parameter named `reagentId` is an error, unless it passes on the enclosing method's own
`reagentId` (its callers are checked) or sits in a member or type marked `[ReagentIdBoundary("why")]`
(`Systems/Substances/ReagentIdBoundaryAttribute.cs`): saves, authored data read at load (a container's starting contents,
`ReactionResolver`'s recipes), console commands, the map editor's liquids (its files name them by id) and test automation
that reads ids from a script. Gameplay code takes the core reagents' indices from `CoreReagents` (resolved once a
registry); others resolve once at a boundary and keep the `ushort`. It landed with the conversion, with no suppressions:
the boundary attribute is its only exception, so `AllowedSuppressions` has no entry.

#### SS3D0011

Matter stays in reservoirs ([matter model](../2026-12_matter-model.md) Decision 81 (1)). A reservoir is a type marked
`[MatterReservoir]` (cell air's `AtmosSimulation`, the floor's `FloorLiquidStore`, `FloorLiquidTiles` and `FloorReservoirs`,
`SubstanceContainer`, `BodyReagents`, a pipe network's `GasPipeNetworkRecord`, `CanisterContents`, `GasTankItemExtension`);
a value that is matter is a type marked `[MatterState]` (`MixtureEntry`, `FloorLiquidMix`, `FloorLiquidCell`,
`FloorLiquidChange`, `GasTankMix`). In SS3D product code three things are errors. (1) A field of a matter-state type, or of
an array or collection of one, outside a reservoir, another matter-state type, `MatterLedger` or a job struct, unless it
carries `[MatterCopy("why")]`: a view's copy (a client's picture of a tile, a map ball's authored mix, a sole's print
strength) or scratch the ledger moves. (2) A reservoir's non-private field or property that is a writable view of its matter
(an array, list, other mutable collection, native container or span of a mix or of floats, or a `ref`), or a method that
returns a `ref`, without `[SingleWriter]`. (3) A reservoir's non-private method or setter that changes its matter (its
instance fields of those kinds, read-only wrappers aside), itself or through a helper of its own type, without
`[SingleWriter]`; overrides, `Dispose` and the ledger interfaces' members (marked under SS3D0009) are left to their own
checks, and a method marked `[MatterCopy]` refreshes a copy (a synced list's working mirror) and changes nothing. The
attributes live in `Systems/Substances/Ledger/MatterReservoirAttribute.cs`, in the main assembly: Burst can't resolve an
attribute on a job struct from `SS3D.Attributes`. It allows no suppression. Raw `float` arrays handed to a helper still
escape it: the run-time `MatterAudit` is the net under both rules.

#### SS3D0012

No FishNet `[Server]` or `[Client]` in SS3D code (game, editor and tests). `DISABLE_QOL_ATTRIBUTES` is defined for
Standalone and Server builds, so they guard nothing there and the method only reads as guarded
([TECH_DEBT §1.42](../TECH_DEBT.md#142-peers-compute-rules-from-their-own-inputs--resolved-2026-12-21), contributor-scale debt L2). Guard in
code with `this.RefuseOnClient()`, `this.RefuseOffClient()` ([networking-session](networking-session.md#extension-points))
or `IsOwner`. L2 converted every site on 2026-12-21, so no file is grandfathered.

#### SS3D0013

No new mutable static state in SS3D runtime code: a static field that is neither `const` nor `readonly`, a static
auto-property with a setter (`Instance { get; private set; }`), or a static field-like event. Static state outlives the
session, so each one needs its own reset (TECH_DEBT §1.34, contributor-scale debt E2). Keep the state on an instance a
session owns (a SubSystem or a component), or declare its lifetime: a member with `[SessionScoped]`, `[RoundScoped]` or
`[ProcessScoped("reason")]` passes, and `SessionScope` resets it through a `[SessionReset]` method
([core-subsystems](core-subsystems.md)). Editor code and tests are out of scope. 438 sites grandfathered in 228 files.

#### SS3D0015

A `static readonly` collection changed outside its initializer: a mutating call on it (`Add`, `Remove`, `Clear`,
`TryAdd`, `Enqueue`, …) or a write through its indexer. `readonly` stops reassignment, not mutation, so it outlives the
session like any mutable static (contributor-scale debt E-20). Accepted: the declaring type's static constructor and
field initializers, a `[SessionReset]` method, and a field that declares a scope. Array element writes are out of scope
(fixed-size buffers); `SessionScopeTests` checks instead that a static array of components declares a scope. It misses a local alias, a helper that takes the collection, and a holder object whose fields are
collections (E-22); the leak scenarios catch those at run time. 495 sites grandfathered in 146 files.

#### SS3D0016

In a `SubSystem` or `NetworkSubSystem`, a field or property assigned in `OnStart` or `Start` (or a private method of the
type they call) and read directly by a public member. A subsystem registers in `OnAwake`, so a caller can reach its API
before its start (E-23, E-27; the `TileSubSystem.Loader` case). Initialize it in `OnAwake`. FishNet's `OnStart*`
callbacks are out of scope. 5 sites grandfathered in 3 files (`TileSubSystem.CreateMap`, `AudioSubSystem`,
`MapEditorSubSystem`).

#### SS3D0017

A static registry of tiles is a `CellMap<T>` (`Systems/Tile/CellMap.cs`, [TECH_DEBT §1.39](../TECH_DEBT.md#139-copied-shapes-in-new-features)).
In SS3D runtime code, a static field or auto-property that is a dictionary keyed by `Vector2Int`, `Vector3Int` or
`TileCoord` (or a tuple holding one) is an error, and so is a static set of bare cells: use `CellMap<T>`, or
`HashSet<TileCoord>` for a set. A bare cell doesn't say which map it is on, so the same cell of two maps would share an
entry. SS3D0015 still asks the `CellMap` for its scope. A grid that isn't tiles (half-tile paint squares, the 4 m cells of
the cursor pick) says which grid with `[NotTileKeyed("…")]`, which is the only exception: it landed with every registry
moved, so it has no suppressions and allows none. It misses a static object that holds such a dictionary, and cells
packed into a number.

#### SS3D0018

UI hung on something in the world is placed through `ScreenProjector` (`Systems/Inputs/ScreenProjector.cs`). In SS3D runtime
code, `Camera.WorldToScreenPoint`, `RectTransformUtility.WorldToScreenPoint` and `RuntimePanelUtils.CameraTransformWorldToPanel`
are errors anywhere else. A body is drawn in PreLateUpdate and the camera moves in LateUpdate, so UI placed in `Update` is a step
behind both and shakes while a body walks: the speech chips (#1660) and the progress ring (#2009) both did.
`ScreenProjector.EachFrame(owner, place)` calls `place` after both, with the projector; it is a ref struct, so it can't be kept
for another time. Three suppressions, for one-off reads that hang nothing on the world. It misses `WorldToViewportPoint` (used
for culling and the character preview) and anything drawn in the world itself. `ScreenProjectorTests` (PlayMode) guards the timing.

#### SS3D0014

UI colours and font sizes come from the USS tokens ([TECH_DEBT §1.45](../TECH_DEBT.md#145-the-ui-has-no-single-design-system),
contributor-scale debt N1). In SS3D runtime code it flags a write to an inline style's `color`, `backgroundColor`,
border colours, `unityBackgroundImageTintColor`, `unityTextOutlineColor` or `fontSize`, except a reset to a
`StyleKeyword`; and in UI code (a path with a `UI` folder) any `new Color(…)` or `new Color32(…)`. Toggle a USS class
instead. 197 sites grandfathered per file. USS literals are counted by the Growth check, not the analyzer.

### Grandfathered files and the Growth check

SS3D0012–SS3D0016 had sites when they landed (SS3D0012 has none left), so each grandfathered file carries one pragma line (rules of one file share it),
`#pragma warning disable SS3D00NN // Grandfathered 2026-12-20: …`, on its first line (in a type already over the class-size cap,
on the blank line before `namespace` instead, so the type doesn't grow), and `AnalyzerSuppressionRatchetTests` counts those files
(0, 227, 49, 135, 3), which may only fall: a new file can't opt out. Inside a grandfathered file the pragma would let new sites
in, so the **Growth** check (`Tools/ci/growth_check.py`, `.github/workflows/growth.yml`, GitHub-hosted, seconds) counts
the sites per file on the PR's merge commit and fails when a file has more than on develop. As with the class-size check,
develop is the baseline, not a stored list (contributor-scale debt Decision 3). It also counts, per file, USS colour
literals, literal font sizes and custom-property definitions outside `Tokens/` (N1), and the item prefabs an editor
recipe writes, so a new item adds no recipe and joins none (M); the reads of `TileSubSystem.CurrentMap`
(`station-map`), because what stands on a shuttle is on another map; the changes to undeclared static readonly collections
(`static-collections`, SS3D0015, `Clear` left out so a reset never counts) and the assignments in a SubSystem's start
(`start-writes`, SS3D0016); and in total the `[ProcessScoped]` declarations and `ResetExpect.Clears` resets
(`process-scoped`, `clears-resets`), so a maintainer reads each new reason (E-16). Its total of `GetGenericName()`
implementations went when typed interaction ids landed (I7). The `statics` count skips members that declare a scope. A moved file (a git rename) is compared with its old path; a file split in
two is not a rename, so a split that carries grandfathered sites needs the waiver, or move the sites out first and split
after. A maintainer lets one PR's growth through with the `growth-waived` label. Its
regexes approximate the rules; both sides of the comparison use the same ones. When a file's last site goes, delete its
pragma and lower the ratchet entry.

## Start here

- `Tools/Analyzers/SS3D.Analyzers/` — one `DiagnosticAnalyzer` per rule; `Descriptors.cs` (ids, messages), `Scope.cs` (path scope)
- `Tools/Analyzers/SS3D.Analyzers.Tests/` — xunit, one valid/invalid/suppressed snippet set per rule against stubs (`Harness.cs`)
- `Tools/Analyzers/SS3D.Analyzers.Runner/` — runs the rules outside Unity from `Library/Bee` rsp files (needs one Unity compile):
  `dotnet run --project Tools/Analyzers/SS3D.Analyzers.Runner -c Release -- check [--suppressed] [--rule SS3D0005] [--external UNT0008] [--compile-errors]`;
  `-- rename [--dry-run] [--kind static|instance|const|event] [--as Type.field=NewName]` renames SS3D0005 sites by symbol
- `Tools/Analyzers/build.sh` — deterministic build, copies the DLL to `Packages/com.ss3d.analyzers/SS3D.Analyzers.dll`
- `Assets/Scripts/SS3D/Attributes/AuthorityCheckAttribute.cs` — `AuthorityCheckAttribute`, `AuthorityKind`
- `Assets/Scripts/SS3D/Attributes/SingleWriterAttribute.cs` — `SingleWriterAttribute` (SS3D0009)
- `Assets/Scripts/SS3D/Systems/Substances/ReagentIdBoundaryAttribute.cs` — `ReagentIdBoundaryAttribute` (SS3D0010)
- `Assets/Scripts/SS3D/Systems/Substances/Ledger/MatterReservoirAttribute.cs` — `MatterReservoir`, `MatterState`, `MatterCopy` (SS3D0011)
- `Assets/Scripts/Tests/AssetAudit/AnalyzerSuppressionRatchetTests.cs` — per-rule suppression counts (any category); every
  suppression has a reason; no bare `#pragma warning disable`, no SS3D entry in a ruleset or `csc.rsp`; Unity's rsp for
  `SS3D.Systems` passes the analyzer DLL
- `Assets/Scripts/Tests/AssetAudit/ServerRpcAuthorityAuditTests.cs` — G1, the reflection net under SS3D0002
- `Tools/ci/growth_check.py` (+ `test_growth_check.py`, `.github/workflows/growth.yml`) — per-file counts that only fall
- `Assets/Scripts/Tests/EditMode/InteractionIdUniquenessTests.cs` — no two interaction types hash to one wire id, and a
  declared `Id` or `Clip` is the one `IInteraction` calls (I7)
- `.github/workflows/analyzers.yml` — every PR; when it touches the analyzer: tests, rebuild, fail if the committed DLL is stale. Fit to be a required status (that is a branch-protection setting)

## Extension points

- **New rule:** add a descriptor (`SS3D000N`, Error) and an analyzer class, tests in `RuleTests.cs`, a `#### SS3D000N`
  section here (the descriptor's help link points at it), a `AllowedSuppressions` entry, then `build.sh`, commit the DLL.
  Measure first with the runner; fix or suppress every site in the same PR.
- **New compiler guardrail file** (a config the compile reads that isn't the DLL, a ruleset, `csc.rsp`,
  `.editorconfig`, `.globalconfig`, `Directory.Build.*` or an asmdef): add a row to `GUARDRAILS` in
  [guardrails.py](../../../Tools/ci/guardrails.py), so a change to it re-runs open PRs.
- **Unity's analyzers:** `SS3DRules.ruleset` in each SS3D asmdef folder sets severities; UNT0007 and UNT0023 are Error.
  Keep the copies identical (template: `Assets/Scripts/EditorTools/RuleSetTemplates/`, applied by `Tools/SS3D/RuleSetManager`).

## Pitfalls

- **An analyzer under `Assets/` reaches one assembly.** `Assets/Assembly-CSharp-Assets.asmdef` sits at the Assets root, so
  any DLL below it is scoped to that asmdef; `Assets/Plugins/` is also git-ignored (Rider). The DLL lives in an embedded
  package with no asmdef, which Unity applies to every assembly.
- **Microsoft.CodeAnalysis newer than 4.3.0 makes Unity skip the analyzer silently** (Unity 6000.3's csc is Roslyn 4.3).
  `PackagingTests.AnalyzerTargetsUnitysRoslyn` pins the reference.
- **The SDK stamps the git commit into the DLL's informational version**, so no commit matched its own DLL;
  `IncludeSourceRevisionInInformationalVersion` is off. A rebuild from any path must be byte-identical.
- **The source order and the SDK change the DLL's bytes too.** The default `**/*.cs` glob returns files in file-system
  order, which differed between a local checkout and CI's (#1610's DLL check failed with identical sources), so the
  csproj lists its files alphabetically: add a new rule file there. `build.sh` runs from `Tools/Analyzers`, so
  `global.json`'s SDK pin (8.0.4xx) applies; with only another band installed it fails instead of building other bytes.
- **A new analyzer DLL is only picked up after an asset refresh and a script compile request**; the runner reads
  rsp files, which go stale when files are added without a Unity compile (it warns).
- **Assemblies without a ruleset** (`CargoEditorAssembly`, `VisionEditor`, …) run UNT rules at their default severity;
  only the SS3D rules are errors there.
- **Player-only code is analyzed only in player builds.** A site inside `#if !UNITY_EDITOR` (or `UNITY_SERVER`) never
  reaches the editor compile, so the runner and the Editor miss it and the build fails. When grandfathering a new rule,
  also grep for its sites (the Growth regexes do) and compile the player scripts (`PlayerBuildInterface.CompilePlayerScripts`,
  Player and Server subtargets); `Data/Paths.cs` was the one case for SS3D0013 (its static now declares `[ProcessScoped]`).
- **A new rule turns open PRs red that passed on the old DLL.** Their EditMode pass is per commit, so before
  `guardrail-revalidate.yml` they merged green and broke develop's compile (#1928 -> #1930, #1932). It sets each stale
  pass back to pending and re-dispatches it. A PR merged in the same minute as the rule is still not caught: check the
  open PRs' EditMode before merging a second PR right after a rule change.
- **Renaming a private field breaks reflection by name** (`GetField("…")`, test `SetPrivateField`) without a compile error.

## Tests

`dotnet test Tools/Analyzers/SS3D.Analyzers.Tests`; `python3 -I -B Tools/ci/test_growth_check.py`;
`python3 -I -B Tools/ci/test_guardrails.py` (which develop changes re-run open PRs' EditMode);
`Testing/ui/validate.sh --steps compile,editmode` (G1, ratchet, interaction ids).
A planted violation of each rule must fail `--steps compile` with `SS3D000N`, file and line.

## Depends on / Used by

- Depends on: Unity's Roslyn 4.3 compiler; `SS3D.Attributes`; FishNet's weaver keeping custom attributes (G1 checks).
- Used by: every SS3D assembly at compile time; [core-subsystems](core-subsystems.md) (`SubSystems`, `SceneRegistry<T>`).

## Related docs

- [TECH_DEBT §1.11](../TECH_DEBT.md#111-stylecop-disabled-repo-wide-with-no-replacement-gate) (resolved), §1.12
- [tech-debt paydown](../2026-11_tech-debt-paydown.md) Decision 14, P9.1; [testing philosophy](../2026-11_testing-philosophy.md)
- Plan (archived): [analyzer-gate.plan](../../archive/plans/analyzer-gate.plan.md)
