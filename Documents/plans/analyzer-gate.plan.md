---
name: Analyzer gate
overview: One SS3D Roslyn analyzer DLL whose rules are compile errors, so the EditMode CI job fails on structural regressions; grandfathered sites carry a reasoned suppression whose count only shrinks
todos:
  - id: toolchain
    content: "Tools/Analyzers: SS3D.Analyzers (netstandard2.0, Microsoft.CodeAnalysis.CSharp 4.3.0) + SS3D.Analyzers.Tests; deterministic build script that copies the DLL to Assets/Plugins/SS3D.Analyzers/ with a RoslynAnalyzer-labelled .meta; analyzer skips non-SS3D code"
    status: in_progress
  - id: ci-workflow
    content: ".github/workflows/analyzers.yml on GitHub-hosted ubuntu: dotnet test, rebuild, fail if the committed DLL differs; paths filter on Tools/Analyzers/** and the DLL"
    status: pending
  - id: rule-get-null-propagation
    content: "SS3D0001: no SubSystems.Get<T>()?. — fix the 5 sites in ConstructionHologramManager"
    status: pending
  - id: rule-authority-check
    content: "SS3D0002: [AuthorityCheck(kind, reason)] required on ServerRpcs in G1's scope; attribute + enum in SS3D.Attributes; move G1's allowlist onto the methods; G1 test keeps only the no-Unchecked check"
    status: pending
  - id: rule-find-object
    content: "SS3D0003: no FindObject* family in non-Editor SS3D.Systems code; fix the sites added since TECH_DEBT §1.12, suppress the listed ones with their reason"
    status: pending
  - id: rule-ugui
    content: "SS3D0004: no UnityEngine.UI / TMPro types in non-Editor SS3D code; suppress today's files"
    status: pending
  - id: rule-naming
    content: "SS3D0005: private instance fields _camelCase (not [SerializeField]), private consts PascalCase, events PascalCase; fix the ~30 field sites; correct .editorconfig to the convention the code follows"
    status: pending
  - id: suppression-ratchet
    content: "EditMode AnalyzerSuppressionRatchetTests: count SS3D suppressions per rule in Assets/Scripts/SS3D, stored numbers may only fall; every suppression has a Justification"
    status: pending
  - id: unity-rules
    content: "Measure UNT0007/UNT0008/UNT0023 counts with the ruleset at warning on a clean compile; promote to error with suppressions if small, else record counts and leave for a follow-up"
    status: pending
  - id: delete-analysers-asmdef
    content: "Delete the empty Assets/Scripts/SS3D/Analysers assembly and its CustomRuleSetInitializer leftovers"
    status: pending
  - id: docs-sync
    content: "TECH_DEBT §1.11 → resolved; paydown P9.1 + Decision 14 done; testing philosophy (analyzer tier); AGENTS.md uGUI tripwire names SS3D0004; system map for the gate; update-system-docs"
    status: pending
isProject: false
---

# Analyzer gate

Implements [tech-debt paydown](../architecture/2026-11_tech-debt-paydown.md) P9.1 and Decision 14 (amended below), and closes [TECH_DEBT §1.11](../architecture/TECH_DEBT.md#111-stylecop-disabled-repo-wide-with-no-replacement-gate). Pulled forward from Phase 9: none of these rules waits on Phases 3–8, and one of them has already regressed. **One PR** on `feature/analyzer-gate`.

## Starting state

Checked on 2026-12-02 against develop `b7a294e72`:

- **Analyzers already run on every SS3D assembly.** `Library/Bee/artifacts/*/SS3D.Systems.rsp` passes Roslynator, Microsoft.Unity.Analyzers (from `Packages/com.coimbrastudios.internal/CoimbraInternal.Linting/`) and Coimbra's `Coimbra*.Roslyn.dll`. StyleCop's DLL is not passed. Every SS3D assembly has an identical `SS3DRules.ruleset` that only switches StyleCop rules off; Roslynator and UNT rules run at their default severities.
- **`.editorconfig` is not read by Unity's compiler.** There is no `-analyzerconfig` in the rsp, and IDE1006 (naming) isn't in Unity's csc anyway. Its `severity = error` naming lines are Rider-only.
- **The `Analysers` assembly is empty** and can't host an analyzer: Unity loads analyzers only from DLLs labelled `RoslynAnalyzer`.
- **Unity 6000.3.28f1's csc is Roslyn 4.3** (`Editor/Data/DotNetSdkRoslyn/Microsoft.CodeAnalysis.CSharp.dll` = 4.300). An analyzer referencing a newer `Microsoft.CodeAnalysis` silently doesn't load.
- **No .NET SDK on the dev machine** (`dotnet --list-sdks` is empty). Install `dotnet-sdk-8.0` first.
- **The G1 guardrail** is `Tests/AssetAudit/ServerRpcAuthorityAuditTests.cs`: a reflection test with an allowlist of 68 entries (`DeclaringType.Method` → `AuthorityCheck` kind), scope `RequireOwnership = false` or a `Vector3`/`Quaternion`/`NetworkObject` argument.
- **The `AGENTS.md` uGUI/TMP rule** has no check.

Violation counts (grep, rough):

| Rule | Today |
|---|---|
| `SubSystems.Get<T>()?.` | 5, all in `Systems/Tile/TileMapCreator/ConstructionHologramManager.cs` (P2.3 had zeroed it) |
| ServerRpcs in G1's scope | 68 allowlist entries |
| `FindObject*` in non-Editor `SS3D.Systems` | 31 hits in 16 files; 17 under `Systems/Testing/` (automation, leaves Systems in P8.1). `PaperForm`, `PaperLogCommand`, `OocColumnController` and `CommsSubSystem` are not in TECH_DEBT §1.12's list and look new |
| `using UnityEngine.UI` / `TMPro` in non-Editor SS3D code | 13 files |
| Private instance fields not `_camelCase` | ~30 (none `[SerializeField]`-adjacent on the same line) |
| Events | 327; only 55 `On`-prefixed, which is what `.editorconfig` asks for |
| Private static fields | 803: 595 PascalCase (`.editorconfig`), 174 `_camelCase`, 16 `s_` |

## Decisions

Settled with the owner on 2026-12-02:

1. **Every rule is an error or not in the gate.** No warning tier: the Editor.log already holds 100+ Roslynator and CS warnings nobody reads, and the self-hosted runner's warm Library doesn't recompile unchanged assemblies, so warnings don't even show reliably. This amends Decision 14's "warns on style".
2. **Grandfathered sites carry the suppression at the site**, `[SuppressMessage("SS3D", "SS3D0003:…", Justification = "…")]` on the member (or `#pragma warning disable` with a trailing reason comment), never a central list. An EditMode ratchet stores each rule's count; it may only fall (paydown Decision 8).
3. **One PR**, not one per rule.
4. **Our own DLL, not IDE1006 plumbing.** Naming is a small hand-written rule. It encodes the convention the code follows, and `.editorconfig` is corrected to match it.

## Approach

### Toolchain

- `Tools/Analyzers/SS3D.Analyzers/SS3D.Analyzers.csproj`: `netstandard2.0`, `Microsoft.CodeAnalysis.CSharp` **4.3.0** (`PrivateAssets=all`), `<Deterministic>true</Deterministic>`, `EnforceExtendedAnalyzerRules`. One `DiagnosticAnalyzer` class per rule; ids `SS3D0001`…; category `SS3D`; default severity Error; `helpLinkUri` pointing at this plan's rule section until a system map exists.
- `Tools/Analyzers/SS3D.Analyzers.Tests/`: `Microsoft.CodeAnalysis.CSharp.Analyzer.Testing` with a valid and an invalid snippet per rule, plus a suppressed one. FishNet's `ServerRpcAttribute`, `SubSystems` and the Unity types are stubbed in test sources by full name. Stubs, not references, keep the tests Unity-free.
- `Tools/Analyzers/build.sh`: `dotnet build -c Release`, then copy to `Assets/Plugins/SS3D.Analyzers/SS3D.Analyzers.dll`. Commit the `.meta` once: label `RoslynAnalyzer`, every platform off (Editor included), no auto-reference. Pin the SDK in `Tools/Analyzers/global.json` so the rebuild check is byte-stable.
- **Scope.** A DLL outside any asmdef folder applies to every assembly. Each rule first checks `compilation.AssemblyName` starts with `SS3D.` (FishNet, External, packages and `Assembly-CSharp*` are out) and, where the rule says "non-Editor", that the assembly isn't editor-only (path contains `/Editor/` or the assembly name ends `.Editor`). Test assemblies (`SS3D.Tests.*`) are out of every rule except naming.

### Rules

- **SS3D0001: `SubSystems.Get<T>()?.`** Flag a `ConditionalAccessExpression` whose expression is an invocation of `SS3D.Core.SubSystems.Get<T>` (resolve the symbol, don't match text). Message: the subsystem is a destroyed-or-missing Unity object; resolve once and check explicitly. Fix the 5 sites (cache the `TileSubSystem` or early-return).
- **SS3D0002: `[AuthorityCheck]` on open ServerRpcs.** Add `SS3D.Attributes.AuthorityCheckAttribute(AuthorityKind kind, string reason)` and `AuthorityKind` (the 10 values of G1's private enum, with their doc comments). Flag a method with `FishNet.Object.ServerRpcAttribute` where `RequireOwnership = false` **or** a parameter of type `Vector3`, `Quaternion` or `NetworkObject` (G1's scope exactly) that has no `AuthorityCheck`. Move each allowlist entry and its trailing comment onto its method as the attribute. Assemblies holding RPCs need a reference to `SS3D.Attributes`; check each asmdef. G1 then shrinks to: no method carries `AuthorityKind.Unchecked`, and its reflection walk confirms every in-scope RPC has the attribute (a second net under the analyzer, cheap). Verify FishNet's weaver leaves the custom attribute on the original method, as G1's comment says it does for `ServerRpcAttribute`.
- **SS3D0003: `FindObject*`.** Flag invocations of `UnityEngine.Object.FindObjectOfType`, `FindObjectsOfType`, `FindObjectsByType`, `FindFirstObjectByType`, `FindAnyObjectByType` (and `GameObject.Find*`? measure first; add only if the count is small) in non-Editor `SS3D.Systems`. Replace the four sites §1.12 doesn't list with `SceneRegistry<T>` where it fits, or record why not. Suppress the rest with §1.12's reason. `Systems/Testing/` gets suppressions too; P8.1 moving it out of Systems drops them.
- **SS3D0004: no uGUI/TMP.** Flag any reference to a type in namespace `UnityEngine.UI` or `TMPro` in non-Editor SS3D code. Suppress today's 13 files at type level with the condemned-surface reason (link the replacing design doc where one exists).
- **SS3D0005: naming.**
  - private (and `protected`? measure) instance fields: `_camelCase`, except fields with `[SerializeField]`, which Unity serializes by name (the `.editorconfig` `unity_serialized_field_rule` is `none`);
  - private `const`: PascalCase;
  - events: PascalCase, **no** `On` prefix requirement (272 of 327 don't have it; `CLAUDE.md` already says "PascalCase events");
  - local functions: measure; include only if near zero;
  - **private static fields: owner question 1.**
  - Fix the ~30 instance-field sites. Rename with symbol-aware tooling (Rider, or `dotnet format` style fixes outside Unity), not sed; check each isn't referenced by string (`nameof` is fine, reflection by name isn't).
  - Correct `.editorconfig`: drop the event `On` prefix, add the instance-field rule, so Rider and the gate agree.

### Ratchet

`Tests/AssetAudit/AnalyzerSuppressionRatchetTests.cs` (tier 1, beside G3/G4): scan `Assets/Scripts/SS3D/**/*.cs` for `SuppressMessage("SS3D"` and `#pragma warning disable SS3D` per rule id; compare with a stored count per rule; fail if any count rises, and print the new number when it falls so the PR lowers it. Fail on a `SuppressMessage` with no or empty `Justification`, and on a `#pragma` with no trailing comment.

### Unity analyzer rules

Set `UNT0007` (null coalescing on Unity objects), `UNT0008` (null propagation on Unity objects) and `UNT0023` (coalescing assignment on Unity objects) to `Warning` in the rulesets, force a clean compile (delete `Library/ScriptAssemblies` or reimport scripts), and count. If a rule has under ~20 hits, fix or suppress and make it `Error` in this PR. Otherwise record the counts here and in TECH_DEBT, and set the rule back. All `SS3DRules.ruleset` copies are byte-identical except `UI/MainHud` and the `CustomRuleSetInitializer` copy; keep them identical by editing one and copying.

### CI

- **The gate itself is free.** An analyzer error fails the Unity compile, which fails `editmodetestrunner.yml`'s required **EditMode** status. Locally, `Testing/ui/compile.sh` already lists analyzer errors.
- **`analyzers.yml`** (new, `ubuntu-latest`, no Unity licence): on PRs touching `Tools/Analyzers/**` or `Assets/Plugins/SS3D.Analyzers/**`, run `dotnet test`, run `build.sh`, and fail if `git diff --exit-code Assets/Plugins/SS3D.Analyzers/` shows the committed DLL is stale. It's not a required status; the EditMode compile is the gate.
- **The runner's warm Library picks a new DLL up.** Changing an analyzer DLL makes Unity recompile every assembly it applies to. Confirm this once on the self-hosted runner (the PR's own EditMode run is the check).

### Removals

Delete `Assets/Scripts/SS3D/Analysers/` (empty asmdef, its ruleset, `CustomRuleSetInitializer/`) after checking nothing references the asmdef by name or GUID.

## Validation

- `dotnet test Tools/Analyzers` green.
- **Planted violation:** on a scratch commit, add one violation of each rule; `Testing/ui/validate.sh --steps compile` must list `SS3D000N` errors with file and line. Drop the commit.
- `Testing/ui/validate.sh --steps compile,editmode` green (includes G1 and the ratchet).
- The SS3D0002 attribute move changes no RPC behaviour. If any asmdef reference was added to a FishNet-woven assembly, run `--steps mppm:late-join`.
- No protocol bump expected: attributes don't change RPC indices. Confirm `ProtocolVersion` tests stay green.
- The PR's CI EditMode run proves the runner loads the DLL.

## Progress

**2026-12-02, session 1.** Done and committed: `Tools/Analyzers/` with the analyzer (all five rules), 30 xunit tests (green, `dotnet test Tools/Analyzers`), and a dev **runner**. Nothing under `Assets/` has changed yet. Still to do for the toolchain item: `build.sh`, `Assets/Plugins/SS3D.Analyzers/` DLL + `.meta`, and the planted-violation check in Unity.

How the build differs from the Approach above:

- **Scope goes by file path, not assembly name** (`Scope.cs`). SS3D editor code also lives in assemblies not named `SS3D.*` (`CargoEditorAssembly`, `VisionEditor`, …). SS3D code = `Assets/Scripts/SS3D/` or `Assets/Scripts/Tests/`. Editor = a path with `/Editor/`, or an assembly name containing `Editor`. SS3D0003 and SS3D0004 cover all SS3D runtime code, not only `SS3D.Systems`.
- **Tests use a hand-rolled harness** (`Harness.cs`: stubs plus `CompilationWithAnalyzers`), not `Microsoft.CodeAnalysis.CSharp.Analyzer.Testing`. That means no extra package and no reference-assembly download. It checks that `[SuppressMessage]` and `#pragma` suppressions both work without `CODE_ANALYSIS` defined.
- **Runner** (`Tools/Analyzers/SS3D.Analyzers.Runner`, run from the repo root): it loads Unity's own compiler inputs (`Library/Bee/artifacts/*.dag/*.rsp`) for every assembly with SS3D code, builds them in memory in dependency order, runs Coimbra's source generators, then runs the rules. It needs no Editor and takes about 25 s.
  - `dotnet run --project Tools/Analyzers/SS3D.Analyzers.Runner -c Release -- check [--suppressed] [--rule SS3D0005] [--compile-errors]`
  - `… -- rename [--dry-run] [--kind static|instance|const|event]` renames each SS3D0005 field by symbol. It skips a rename when the new name collides with a member, or is shadowed at any use site, or the old name appears in an inactive `#if` branch.
  - The rsp files go stale when files are added or removed without a Unity recompile; the runner warns about this.
- **`GameObject.Find*` is in SS3D0003** (owner question 2: 1 site, `MapEditorGameplayHud`). **Protected fields are out of SS3D0005** (owner question 3: 16 `_camel`, 12 Pascal, 4 camel; no clear convention). **Private statics are PascalCase** (owner question 1: option (a), owner 2026-12-02).

Counts from the runner on `f1efa3520` (open, nothing suppressed yet):

| Rule | Count | Notes |
|---|---|---|
| SS3D0001 | 5 | all in `ConstructionHologramManager` |
| SS3D0002 | 63 | exactly G1's 63 allowlist entries |
| SS3D0003 | 33 | 20 files; 13 under `Systems/Testing/` |
| SS3D0004 | 71 | 10 files (46 hits in `ScreenEffectsDebugMenuView`) |
| SS3D0005 | 293 | 253 private static, 35 private instance, 5 private const, 0 events |

**Rename dry run:** 230 renames over 87 files apply cleanly; 63 are skipped. Most skips are a **static backing field for a property of the PascalCase name** (`_instance` behind `Instance`, `_surfaceMask` behind `SurfaceMask`, `s_Request` behind `Request`) or a name that clashes with a Unity type (`_material` → `Material`). These can't become PascalCase. **Open decision:** either let SS3D0005 accept `_camelCase` for a private static that backs a property, or rename these by hand (`InstanceCache`, `CachedSurfaceMask`). Recommendation: allow `_camelCase` on private statics only when a property of the PascalCase name exists, and flag `s_`/`m_` always. Ask the owner.
- The inactive-`#if` check is too broad: it searches every file of the compilation, so `camera` in `LookAtCamera` was skipped because of `RuntimePreviewGenerator`. Narrow it to the files that declare or use the symbol.
- `RuntimePreviewGenerator` (third-party-style code, `m_` fields behind properties) is probably better suppressed whole with a reason than renamed.

**Next steps, in order:** settle the backing-field question → narrow the `#if` check → run `rename` (check play state first; a recompile mid-play floods NREs) → grep the old names as strings (reflection, `GetField("…")`) → fix SS3D0001 → `AuthorityCheckAttribute` + move G1's allowlist → SS3D0003/0004 suppressions → `build.sh` + DLL/.meta → ratchet test → UNT rules → delete `Analysers` → CI workflow → docs. Validate with `Testing/ui/validate.sh --steps compile,editmode`.

## Owner questions

1. **Private static fields.** `.editorconfig` says PascalCase (595), but 190 use `_`/`s_`. Options: (a) PascalCase, rename the 190 in this PR; (b) accept both PascalCase and `_camelCase` and enforce only "no `s_`" (16); (c) leave statics out of the rule. Recommendation: **(a)** if a Rider bulk rename makes it mechanical (statics aren't serialized), else (b).
2. **`GameObject.Find`/`FindWithTag`** in SS3D0003: in or out? Decide on the count.
3. **Protected fields** in SS3D0005: Rider's default treats them like public (PascalCase). Measure, then decide.
