> Implements: infrastructure — structural debt that grows with the number of contributors, from the 2026-12-04 re-audit of [TECH_DEBT.md](TECH_DEBT.md); Documents/design/networking.md §10 (server authority over outcomes, for Phase H)
> Touches systems: analyzer-gate, core-subsystems, networking-session, inventory, entities, interactions-runtime, combat, machine-interface, data-codegen, audio, examine, persistence, ui-shell, rendering, health, furniture, cargo, roles, id-access, map-editor-creative-hooks; CI (`.github/workflows/`), review skill (`.claude/skills/independent-review/`)
> Status: in-progress

**Progress:** Planned 2026-12-04 from a re-audit of the 734 commits since the November register, and re-ranked on 2026-12-20 by the bugs each item causes ([TECH_DEBT](TECH_DEBT.md)).

- **Done:** A1, A2, D, E (#1935, with `CellMap<T>` in #1943), I7, J1, J3–J5, J7, K (F4 included) and L (#1949). B1 became rule-planned PlayMode on every PR ([testing philosophy](2026-11_testing-philosophy.md)); J2 was replaced by K1 and K3.
- **Partly done:** N1 (the C# guard only), J6 (a tripwire and census for the client's memory growth, #1873; the cause is unknown).
- **Next:** the rest of I and F. M and the rest of N haven't merged anything yet.
- **Owner's checks open:** the feel of getting up, lying Downed and crawling after F4; Phase D by hand (locker, medkit, throw, quick equip) and D-23's bad-patterns line; Phase E's HUD and storage panels under the machine UI and map editor.

The [November paydown](2026-11_tech-debt-paydown.md) hands its open Phase 4 and P8.1/P8.5 to this effort and defers Phases 5 and 7.

# Contributor-scale debt (Dec 2026)

Five people now commit to SS3D, and three of them are outside contributors working from forks. The November paydown ranked debt by how dangerous it was in the code. This effort ranks it by how fast it grows when more people add features at once. Since the November audit, `SS3D.Systems` grew 65 % (115k → 190k lines). Every Phase 4 target got bigger, and the guardrails were raised or worked around instead of holding. Most bugs that reached develop came from three places: network arrival order, state left over between sessions, and changes that pass in the Editor but break in builds. Contributor PRs also merged bugs that the scenarios would have caught, because the scenarios don't run on PRs.

The order below puts the cheap measures that stop growth first (guardrails, merge gates, extension points), then the ownership fixes that remove the biggest bug clusters. Like the November effort, it changes no gameplay rule.

## Starting state (2026-12-04, `f4f13891`)

Evidence is in [TECH_DEBT.md](TECH_DEBT.md) §1.9, §1.10, §1.20, §1.21, §1.24, §1.31 and the new §1.33–§1.40. In summary:

- **Bugs that reached develop**, out of ~180 fix commits since 2026-10-01:
  - network arrival order or the host's second callback: ~14;
  - state left over between sessions and rounds: ~10;
  - test harness drift: ~9 (the nightly was red 8 days running);
  - Editor passes but build breaks: ~8;
  - shared assets dropped or overwritten in merges: ~10;
  - "address the review" rounds: ~15.

  Two contributor PRs merged regressions that the existing scenarios catch, because those scenarios run nightly, not on PRs.
- **Central files every feature edits:**
  - `ProtocolVersion.cs` (53 edits until trailers replaced it);
  - `AutomationSubSystem` (23 edits; a 43-case switch);
  - four per-item tables;
  - six per-device machine-interface files;
  - the `BodyTimeline` event enum;
  - shared `Sounds.asset` / `Items.asset` / `DefaultPrefabObjects`.
- **Guardrails eroding:**
  - Class-size entries were raised five times in three weeks.
  - The class-size test can't see a partial file whose first type is a struct; `CombatInteractionNetwork` really has 1,622 lines, but G3 sees 1,067.
  - 18 files now sit at 800–899 lines, under the 900 cap.
  - The folder-cycle count is exactly at its cap of 50, and fully qualified names hide 5 more.
- **Review:** the review bot rated "about ten features in one PR" 🟡 and passed PRs where it had read 2–6 % of the lines (RE-SS3D/SS3D#1569, #1615).
- **Contributor path:**
  - Fork PRs wait on a maintainer for EditMode and for the review.
  - `validate.sh` needs Linux, an MCP server and X11.
  - Both fork-PR EditMode workflows failed on their first run.

## Decisions

Proposed by the agent; the owner confirms or overrides them in [Open questions](#open-questions-for-the-owner).

1. **Rank by growth, not by size.** An item goes first when every new feature or contributor makes it worse (central files, missing gates). Large debt that stays still (Map Editor authority, condemned UI, Addressables) waits.
2. **Gates before refactors.** Phases A and B land before C–H, so the refactors are reviewed and tested by gates that work.
3. **A ratchet records today's exact size, with no slack** (owner, 2026-12-04). The 10 % slack let mega-classes creep up a few lines at a time until an entry was raised over growth nobody had questioned. Now a listed type that grows by one line fails G3 until its entry is raised in the same PR. The review blocks every raise until a maintainer waives it with `review-waived` (review decision 35). A type that shrinks by more than 50 lines must lower its entry, so room to regrow can't pile up; smaller shrinks don't force an edit, so the test file doesn't conflict on every touch.
   *Amended 2026-12-06 (owner):* the baseline is develop itself, not a stored list. The entries ran in EditMode on each PR's own tip, so a branch cut before a tightening passed under its old entries and turned develop red on merge (#1621 and #1627 after #1620, #1616 after #1633); every open PR then failed for growth that wasn't its own, and each fix was another PR to review. Now the **Class size** check (`Tools/ci/class_size.py`, GitHub-hosted, seconds) runs develop's copy of the rule on the PR's merge commit, and fails when a type ends over 900 lines and bigger than on develop. Shrinking needs no edit, develop's own size never fails a PR, and growth needs a maintainer's `class-size-waived` label instead of a raised entry. The cost, accepted: two PRs measured against the same develop can together add a few lines, or take a type past 900, and develop simply becomes the new baseline.
4. **Extend by adding a file, not by editing a list.** A new item, device, automation step or body event adds files in its own folder. Central lists are generated or found by reflection, and a CI check fails when a generated list is stale.
5. **One writer per piece of state** (the November Decision 2, still in force). Phases D and F finish what its Phase 4 started.
6. **One PR per phase item, behaviour-preserving, with a characterization test first** (November Decision 6). Several items of one phase may share a PR when they touch the same files. That is one delivery under review decision 34.
7. **Versioning as in November Decision 7.** Phase D and H items that change the wire format carry `Protocol-Bump: yes`.
8. **An effort that takes over state closes with its owners locked in** (proposed 2026-12-20). Before an effort is archived, every piece of state it touched has one named owner and an SS3D0009 entry or `[SingleWriter]`, including state it deliberately leaves to each peer. [Body network state](../archive/architecture/2026-12_body-network-state.md) Decision 5 kept presentation local and named no owner for the body's colliders, kinematic flags, Animator and lights; three features added writers to them within eleven days of its close (TECH_DEBT §1.40). The independent review checks this item when an effort's last PR is reviewed.
9. **Order by bugs caused, then bloat multiplied** (proposed 2026-12-20, refines Decision 1). Live bugs (J), session scope (E), peer parity (L) and single owners (K, I, F) come before the gates and extension work they don't depend on; class size and the assembly split wait.

## Phase overview

| Phase | Goal | TECH_DEBT | Size | Depends on |
|---|---|---|---|---|
| [A](#phase-a--guardrails-that-hold) | Review and ratchets that actually hold | §1.9, §1.24, §1.36, §1.37 | S | — |
| [B](#phase-b--merge-gates-for-every-pr) | Bugs caught on the PR, not on develop | §1.10, §1.35, §1.38 | M | — |
| [C](#phase-c--extend-by-adding-files) | No central file per feature | §1.5, §1.33 | M | A |
| [D](#phase-d--one-item-holder-and-one-visibility-owner) | One owner each for item holder, physics, release and visibility | §1.21, §1.40 | L | B1 |
| [E](#phase-e--session-scope-and-start-order) | Nothing survives a session; nothing starts before its dependencies | §1.34, §1.39 | L | B1 |
| [F](#phase-f--hand-actions-and-upper-body-pose) | One owner for hand actions and pose | §1.20, §1.9 | L | D |
| [G](#phase-g--outer-layers-out-of-ss3dsystems) | Automation and UI views leave `SS3D.Systems` | §1.24 | M | C3 |
| [H](#phase-h--replicate-only-what-a-client-may-see) | Hidden state stays on the server | §1.31 | M | D |
| [I](#phase-i--other-single-owners) | One owner for focus, knockdown, HUD visibility, property blocks, locks; shared predicates and interaction ids | §1.39, §1.40, §1.43 | M | A6 |
| [J](#phase-j--live-bugs-and-dangerous-tools) | Fix the live bugs and remove the dangerous tools the 2026-12-20 audit found | §4, §1.46 | S | — |
| [K](#phase-k--one-owner-for-the-bodys-local-state) | One owner for the body's bone physics, Animator, lights and unowned root | §1.40 | M | A6 |
| [L](#phase-l--peers-read-the-servers-values) | Rules are computed on the server and read by peers; `[Server]` banned | §1.42 | M | B |
| [M](#phase-m--content-from-data-and-one-editor-menu) | Items from one definition each; one editor menu | §1.5, §1.39, §1.44 | L | C5 |
| [N](#phase-n--one-ui-design-system) | One token sheet and one widget kit, guarded | §1.29, §1.45 | M | — |

**Order since 2026-12-20 (Decision 9):** J, then E, L and K in parallel, then I and F; A and B continue alongside; M and N once
the bug phases are under way; C, G and H after. J needs no dependency and is small.

A and B can run in parallel. C, D, E and I can run in parallel once their dependencies land. The root transform and `CharacterController` of an owned body got one owner in [body network state](../archive/architecture/2026-12_body-network-state.md) Phase 4; an unowned body's movers are K2.

## Phases

### Phase A — Guardrails that hold

- **A1 — The review blocks bundled deliveries, stray files and named tech debt, and takes a stand instead of asking; the steering agents read says the same.** Includes review decision 36 (design docs follow the gameplay, judged on SS13 fit) and the AGENTS.md and PR-template changes from the 2026-12-04 audit of 38 PRs. Done: [independent-review](2026-11_independent-review.md) decisions 34–35, the skill's deliveries list, verdicts and blocker bar, plus `CONTRIBUTING.md` and the PR template. Open: re-run the regression set with RE-SS3D/SS3D#1569 and #1615 added.
- **A2 — Class-size ratchet.**
  - The class-size counter (`ClassSizeRatchetTests`, now `Tools/ci/class_size.py`) credits each file to its outermost partial type (a class before a struct), else its first type, so `ThrowReadyState` can't hide `CombatInteractionNetwork.Throw.cs`. It counts `\n`-separated pieces, one more than an editor shows for a file ending in a newline; entries and the sizes below use that count.
  - Add or correct entries at the real sizes:
    - `CombatInteractionNetwork` 1,622
    - `EntitySubSystem` 1,046
    - `RoundSubSystem` 1,000
    - `CommsSubSystem` 959
  - Apply Decision 3: no slack, entries reset to exact sizes, and a shrink of more than 50 lines lowers its entry. An entry's comment names the owner decision that raised it. **Done 2026-12-04**, with every entry reset to exact sizes and the four missing types added. Replaced 2026-12-06 by the **Class size** check against develop (Decision 3).
- **A3 — Folder-cycle ratchet.**
  - `SystemsFolderCycleTests` also counts fully qualified `SS3D.Systems.X.` references, which takes the count from 50 to 55.
  - Store 55, then cut it in C and G. Start with the new Electricity↔StructuralDamage pair and the hidden Combat↔Tile pair (`TileMap.cs:534`, `:900`, `:952`).
- **A4 — Analyzer rules.** Each one can be decided inside one method from exact symbols, like SS3D0001–0007, and has close to zero false positives. They allow no suppressions, or keep a small ratchet:
  - unsubscribing in teardown (`OnDestroy`, `OnStop*`, `OnDespawn*`) behind an `IsOwner` / `IsServerInitialized` / `IsClientInitialized` gate, which is already false there (`51dca3f2d`, `30419e64a`; 1 live site);
  - an event subscription or lifecycle hook inside `#if UNITY_EDITOR` in runtime code (`dac17a6e1`; 2 sites);
  - a struct `SyncVar<T>` / `SyncList<T>` value without `IEquatable<T>`, which allocates on every set (P6.2; 5 sites);
  - `new WaitForEndOfFrame()` without an `Application.isBatchMode` guard (`e85ab7f05`, `53c938481`; about 6 sites);
  - an ObserversRpc or TargetRpc sent from `OnSpawnServer`, which FishNet 4 drops for the joiner (0 sites);
  - a serialized field of a `long`- or `ulong`-backed enum, which Unity drops silently (`1baf72247`; 0 sites);
  - mutating a collection inside a `foreach` over it, unless a `break`, `return` or `throw` follows (`4378ee971`; 0 sites).

  UNT0008 (`?.` on Unity objects, 321 sites) becomes an error only after its sites are fixed folder by folder. Don't suppress them, and don't codemod them blindly: a `ctrl?.Unsubscribe()` on a destroyed host is exactly the teardown leak E1 fixes.

  Proposed 2026-12-20 (L2): `[Server]` and `[Client]` in SS3D code, which do nothing in Standalone and Server builds.

  Not analyzer rules: "server code calls a ServerRpc" and "client code calls a `[Server]` method" need a call graph, and both real bugs crossed a framework callback (B1 and the dedicated-server smoke test catch those); per-tick allocation (a budget in A5 instead); broad Unity setters (`SetParent`, `isKinematic`), whose allowlists would only grow. *Revisited 2026-12-20:* scoped to body and item roots, `isKinematic`, `Collider.enabled`, `Animator.enabled` and `Light.enabled` get short owner lists in K4 (owner question 4). `Renderer.enabled` and `forceRenderingOff` became the exception in Phase D (D-22): FishNet writes `enabled` back on a host, so a stray writer under a NetworkObject is a live bug, not a style issue. Their SS3D0009 lists name the few components whose renderers no NetworkObject caches; a new renderer-owning effect adds itself there or hides through `RendererHiding`. If the lists keep growing, a marker attribute on those owners replaces them.
- **A5 — EditMode audits** for what an analyzer can't see:
  - a player-scripts compile (`PlayerBuildInterface.CompilePlayerScripts`), which catches every editor-only compile break, not only `using`s;
  - every runtime `Shader.Find` literal (34 sites) resolves to an Always Included or referenced shader (`e496b5a3e`, `f61fdfab`);
  - every networked component that holds placement state implements `IPersistentSetup`, or carries an attribute saying why not;
  - `NetworkActorLifecycleAuditTests` widened to any `NetworkBehaviour` whose base declares a hand-written `Awake`.

  - a GC budget: `mppm:breach-budget` already measures GC per `SS3D.Clock.*` channel; it fails over a per-channel limit instead of only logging (TECH_DEBT §2).

  The mutable-statics audit belongs to E2.
- **A6 — Lock single owners in.**
  - `[SingleWriter(typeof(Owner))]` on a field, property or SyncType: an analyzer error for any write from another type, including `ref`/`out`, compound assignment and SyncType mutators. It is also allowed on methods, so a public mutator can't launder the write.
  - An assembly-level table covers the few rare Unity and FishNet members that carry a convention: `Renderer.forceRenderingOff`, NetworkTransform enable, `NetworkObject.SetRenderersVisible` / `UpdateHostVisibility`.
  - Each owner from Phases D, F and I gets the attribute in the PR that creates it. Existing writers are suppressed until that PR removes them.
  - Each owner also gets a dev-build check: in `LateUpdate` it compares the state it applied with the actual state and logs any difference. That catches what the analyzer can't (FishNet, Unity, animation clips, inspector events).
- **A7 — Protocol number.**
  - `BuildInfoGenerator` counts trailers on first-parent, non-merge commits, so a merge that repeats a trailer isn't counted twice (`d4eac0c04`, `b2fb2a57e`, `a11867060`).
  - A shallow clone fails the build with a message instead of falling back to 0.
  - A PR check warns when the diff touches a `ServerRpc`, `ObserversRpc`, `TargetRpc`, SyncType or broadcast signature and no commit carries a trailer.
- **Tests:** A2–A7 are tier 1; each analyzer rule has analyzer unit tests like SS3D0001–0007. `validate.sh --steps compile,editmode`.
- **Done when:** a struct above a partial class can't hide lines from G3, the cycle count includes fully qualified references, and the merge-commit double count is gone.

### Phase B — Merge gates for every PR

- **B1 — PlayMode subset on PRs.** A `pr-smoke` scenario set of 10 minutes or less becomes a required check:
  - the scenarios that caught post-merge bugs since October (AttachedCharge, the container round trips, the hover test, MapRepair);
  - one host and one remote-client smoke test.

  **Replaced 2026-12-08 (owner):** a fixed subset on every PR costs ~5 runner-hours a day on the one self-hosted runner. Instead, PR EditMode moved to GitHub-hosted runners and PlayMode runs on PRs the fixtures their **PlayMode:** line declares, or by rule those their change reaches, capped at ~6 minutes (2026-12-17) ([networking-session-testing](systems/networking-session-testing.md); `Tools/ci/playmode_plan.py`). It starts as an advisory `PlayMode` status for a week, then becomes required. Build + smoke stay nightly or label-only. The original B1 follows.

  It runs automatically on every non-draft PR (owner, 2026-12-04: contributors don't consistently test before opening a PR, so the extra runner time per PR is worth it). Same-repo PRs and trusted contributors' fork PRs get it without a maintainer, the way EditMode is dispatched for them today. Other fork PRs get it when the maintainer dispatches EditMode. The full set stays nightly.
- **B2 — A headless player and server build on PRs.** A script-only build (`BuildOptions.BuildScriptsOnly`) for the Linux client and the dedicated server, as a required check. It catches editor-only code, `#if` mistakes and shader stripping that throws on the server.
- **B3 — Fix the fork-PR workflows.** "EditMode for trusted fork PRs" and "EditMode for docs-only PRs" both ended in `startup_failure` on their first run (2026-12-03).
- **B4 — Hermetic tests.**
  - PlayMode fixtures pin the character, job, quality tier and Game-view size, instead of reading the developer's saved ones (`e8db13ca`, `dc2624cb1`).
  - Ban `WaitForEndOfFrame` in tests and in runtime code reached from batchmode, with an analyzer rule or a test (`e85ab7f05`, `53c938481`).
- **B5 — Failure tracking where contributors look.**
  - `nightly-failure` / `weekly-failure` issues open on RE-SS3D/SS3D, and `AGENTS.md`'s session-start command names `--repo`.
  - Close henkhooft/SS3D#275 if `473c39ae6` fixed it.
- **B6 — A validation path without MCP.** `Tools/run_tests.sh` / `.ps1` runs EditMode (and the PlayMode fixtures `playmode_plan.py` picks) through Unity batchmode `-runTests`, with the Editor closed, on Windows, macOS and Linux. `validate.sh` stays the in-Editor tool. `CONTRIBUTING.md` step 4 offers both.
- **B7 — Renderer contract test.** One EditMode test asserts what the four URP tier assets and the renderer must hold:
  - rendering path Forward+;
  - the required renderer features present, each with a live material;
  - the AO texture format;
  - STP off where software GL can't run it.

  Today each of these got its own test only after it broke (§1.38).
- **Tests:** each gate proves itself once on a PR that breaks it on purpose: a red scenario, a broken player build, a `ulong` enum.
- **Done when:** a fork PR by a trusted contributor gets EditMode, its planned PlayMode (B1, replaced) and the script build without a maintainer, and the same three checks are required on develop. Every PR head already gets a `PlayMode` status, "Not needed" and "Waiting for a maintainer" included, so it can be required.

### Phase C — Extend by adding files

- **C1 — Per-item data on the item.** Done as part of M1, which gives each item one definition asset instead of moving each table separately. Size and weight (`ItemSizeWeightTable`), audio (`AudioContentPrefabRecipes`, keyed by prefab name) and the examine identification key (`ExamineIdentificationKeySetup`) move to serialized fields on the item prefab, or a per-domain ScriptableObject beside it. The tables' tests become audits ("every item prefab declares a size"). `Data/Generated/Items.cs` is generated in CI and checked, not edited by hand.
- **C2 — Machine-interface devices register themselves.**
  - A device is one folder: controller, snapshot, serializer, view model, binder and UXML.
  - It registers through an attribute that `MachineInterfaceNetworkRegistry`, `MachineUiCatalog` and the catalog builder find by reflection or codegen, replacing the six central edits.
  - The 15 device controllers move out of the UI assembly in the same pass (November P7.8, pulled forward because C2 touches the same files). `UiBinderBase` goes (November Decision 16).
  - *Added 2026-12-20:* a device declares each control once (id, range, step), and the device, the server's apply and the client prediction read that declaration; today each clamps it separately and some use literals (TECH_DEBT §1.39). Snapshots share one header and their serializers are generated. Without this, C2 moves the boilerplate without shrinking it (about 19.5k lines over 20 devices).
- **C3 — Automation steps register themselves.** Each `*Automation.cs` family declares its opcodes, and `AutomationSubSystem` dispatches through a table built at start, replacing the 43-case switch and the 9 `Handles(x)` guards. This is a prerequisite for G1. The remote-proof sets do this already (`IRemoteProofSteps`, found by `RemoteProofAutomation`), and the rest can follow the same way.
- **C4 — Body events: closed kinds, open handlers** (agent's call, owner deferred to it on 2026-12-04). `EventKind` stays a closed enum, because each kind is a byte on the wire: a fixed list keeps its numbers stable and makes adding one an obvious `Protocol-Bump` change. What moves out of the central file is the handling. Each kind registers its encoder and `ApplyEvent` handler in its own file, and `BodyTimeline` dispatches through that table instead of a switch. Adding an event then means appending one enum line, which merges trivially, plus a file of its own. `EventsOnSpawn` reads the same table.
- **C5 — Shared registry assets in CI.**
  - `Sounds.asset`, the `Items` database and Addressables group, `DefaultPrefabObjects` and `MapEditorCatalog` are rebuilt from folder scans by their existing recipes.
  - A CI job (batchmode, the same runner as EditMode) runs the recipes and fails on a diff, so a merge that drops an entry is caught on the PR.
  - This is the "did anyone run the menu?" check §1.5 asks for.
- **Tests:** an audit test per moved table; the C5 drift job; `compile,editmode`, plus `scenarios` for the machine-UI devices C2 touches.
- **Done when:** adding an item or a machine-UI device changes no file outside its own folders and generated output. This is checked by adding one of each on a scratch branch.

### Phase D — One item holder and one visibility owner

This is the November paydown's P4.4, widened by the 2026-12-04 ownership audit (physics holds, raw despawns, `Renderer.enabled`; [TECH_DEBT §1.40](TECH_DEBT.md#140-state-with-no-single-owner)) and now unblocked by the FishNet 4 port. The same arrival-order class has had two more order fixes since (RE-SS3D/SS3D#1536), and `Item.LocalHolder` has spread from 2 files to 6. Self-grilled 2026-12-14 (autoplan, three rounds) after the live server showed the class again.

**Why now: two live bugs of the class (2026-12-14).**
- *Machine cells loose at the world origin.* On the dedicated server, players tried to pick up a "high capacity megacell" lying in the middle of Firststation; the server refused every try (`target container CellBank`, 63 m away) and did the same for APC cells (`CellSlot`). Cause: tile objects carry FishNet's `GridCondition` (SMES.prefab, `TileGridObserverConfigurator`; HashGrid `_accuracy: 32` in Boot.unity), items carry no observer condition. A client out of the machine's range spawns the cell at its spawn pose (`SpawnItemInContainer` instantiates at `Vector3.zero`) and never spawns the machine, so neither the container's `SyncList` add nor the item's `_container` reference ever reaches it (`Reader.ReadNetworkObject` resolves an unspawned id once, to null). The host never shows it: its server pass already hid the item.
- *Items lost when a container leaves a client's range.* A client despawns an out-of-range locker or machine with `Destroy` (`ManagedObjects.cs:262-297`). Items parented with plain `SetParent` aren't FishNet runtime children, so they go with it while the server still counts the client as their observer. Bodies are global (`Human.prefab` has no conditions) and aren't affected. Seen in code; the step 1 scenario confirms it in a run.

The rule both break: a client may present an item only from the item's own replicated state, never from a message on another object that the client may not have.

**Decisions** (self-grill; tags as in the autoplan skill: *code* = checked in code, *SS3D* = a doc section, *owner* = said by the owner, *low-confidence* and *taste* are the agent's recommendation until the owner says otherwise).

| # | Decision | Tag | Source |
|---|---|---|---|
| D-1 | Fix the class, no separate hotfix; the live symptom stays until step 1. | owner | 2026-12-14 session |
| D-2 | The holder is one `SyncVar<ItemHolder>` on `Item`: `{ AttachedContainer Container; int ObjectId; byte ComponentIndex; HolderKind Kind }`, `Kind` in `None, Container, Transit`, no pose. A custom writer emits the container's ids at send time (so a pre-spawn add at map load or `RestoreSetup` serializes); equality compares `Kind` plus the reference when both sides hold one, ids only while a client is pending. `_container` goes; `Item.Container` reads the holder. | code + low-confidence | `Reader.cs:984-1040`; `AttachedContainer.cs:610,671` |
| D-3 | One `ItemPlacementApplier`, idempotent, on every peer. The server applies synchronously in `SetHolder` (reach, hit zones and LOS see the parent at once); every client, the host's included, applies from the SyncVar's OnChange and `OnStartClient`, and a host's second pass is a no-op by equality. The `asServer` host skip (`AttachedContainer.cs:313`), `LocalHolders` and `FindOtherLocalHolder` go. | code + low-confidence | `AttachedContainer.cs:300-433` |
| D-4 | An unresolved holder (container not spawned on this peer) means hidden, frozen, not interactable, unparented in place. Resolved from the container's `OnStartClient`; a container's `OnStopClient` unparents its items in place before FishNet's `Destroy`. No holding root, no timeout. | low-confidence | `ManagedObjects.cs:262-297` (Deinitialize runs before Destroy) |
| D-5 | Shown iff (no holder, or the holder doesn't hide items, or its presenter shows its contents) and the owning item is shown; pushed down to contained items when it changes. Door state is the replicated `Locker.IsOpen`. | code | `Item.cs:534-591`, `LockerDoor.cs:13` |
| D-6 | `_storedItems` stays as the contents model (grid, weight, UI, saves) and drives no presentation. No presenter reads `OnContentsChanged`; the applier raises `OnItemAttached`/`OnItemDetached`, and `LockerContents` drops its `OnContentsChanged` subscription. | code + low-confidence | `LockerContents.cs:99-101` |
| D-7 | `IItemPresenter` is a component on the container, with a default (attach at the offset) when there is none; a new display type is a new file (Decision 4). Presenters get (applied old holder, new holder). The server runs the parenting part (hand pivots, attach offset, the locker heap, as today); tweens stay client-only. | SS3D Decision 4 + code | `ContainerItemDisplay.cs:54-235` |
| D-8 | A move that nets to no change within one tick (hand → back → hand) loses its grow/shrink animation on every client, the owner's included. | taste | owner hand check |
| D-9 | `LocalHolder` becomes the applier's read-only `AppliedHolder`, with the same 12 reader files and meaning. No prediction is added; `HumanInventory.Pending` stays. | code + owner | memory: no custom client prediction beyond movement |
| D-10 | `Transit` replaces Disposal's `ObserversSetItemVisibility` RPC, so late joiners see pipe transit right. | low-confidence | `DisposalSubSystem.cs:290-296` |
| D-11 | `SpawnItemInContainer` poses the item at the container before `Spawn`. | code | `ItemSubSystem.cs:178` |
| D-12 | Phase D doesn't touch observers; H1 does. `ClothesDisplayer`'s item list is safe only while items are global, and H1 inherits that. | SS3D | Phase H |
| D-13 | `ServerReleaseToWorld(item, pose, launch?)`: set the world pose, re-enable NetworkTransform, `SetHolder(None)`, track, then launch. A client unparents with `worldPositionStays`; a late joiner takes the transform from the spawn payload. | low-confidence / taste | `ItemUtility.cs:13-51` |
| D-14 | Every release is tracked, throws included. Paths that gain tracking: `HumanInventory.CmdDropItem`, `AttachedContainer.Dump`, `ReleaseForDestruction`, `DisposalOutlet`, Nuke eject and load, `DiskCommand`. | code + SS3D | TECH_DEBT §1.21 |
| D-15 | `ServerDelete(item)` deletes contents first and never releases: no Reveal, LetGo or Unfreeze on any peer, the holder untouched until the despawn. Whoever despawns a container calls it; `Purge` and `SmesBattery.OnStopServer` stay as safety nets on the same path. Every item despawn routes through it (merge, consume to 0, `Item.Delete`, a refused spawn, the raw sites). | code + low-confidence | `AttachedContainer.Setup.cs:26-38`, `ContainerContentsSetup.cs:197` |
| D-16 | **Deviates from this section's earlier D3 text:** `UpdateHostVisibility` stays on. Turning it off also silences `OnHostVisibilityUpdated` (it fires only inside `UpdateRenderVisibility`), so the planned `OutOfHostRange` reason would have no source. SS3D hides only through `RendererHiding` (`forceRenderingOff`) and stops writing `enabled` on NetworkObject hierarchies. | code, owner question | `NetworkObject.Observers.cs:130-161` |
| D-17 | An `// SS3D patch:` in FishNet keeps each object's host renderer cache to its own renderers (not a child NetworkObject's). Today a locker's cached range change can switch off a loose item that once sat in it. A rebuild while hidden also keeps the renderers the object switched off itself, so `PlacedTileObject` no longer re-enables a tile's renderers before showing it. | code + low-confidence | `NetworkObject.Observers.cs` `InitializeRendererCollection` |
| D-18 | New reasons `Severed` (AnatomyNode), `Gibbed` (GibRemains), `StyleOff` (HumanoidStyleApplier); with develop's `InUse` the enum widened to `ushort`. The follow-up added `EffectIdle` (the pet heart and liquid stream, short effects under a NetworkObject) and `Staged` (test automation keeping a body out of its pictures; the automation ships in the runtime assembly). PaperForm keeps Stored through `ItemPlacementApplier.Reapply`. `ServerVisualsUtility` is exempt (UNITY_SERVER only). Components that own their own renderers (tracers, wind view, outlines) keep `enabled`. | code | `RendererHiding.cs:17` |
| D-19 | Reasons stay per renderer. `Reapply(item)` re-derives Stored over inactive renderers too and is called by PaperForm, `ClothingItemPresentation` and gun part swaps; `Item.IsShown` replaces `IsHidden(renderer, Stored)`. | code + low-confidence | `PaperForm.cs:161-189`, `HandheldLightVisuals.cs:169` |
| D-20 | Holds are named flags, not counts. Stored and Transit come from the holder. Every other hold belongs to a component on the item; NukeSlot is the one exception, cleared by the Nuke's eject path, its `OnStopServer` and `ServerDelete`. `ServerReleaseToWorld` clears holds nobody owns. | low-confidence | `Nuke.cs:349-397` |
| D-21 | Only `SyncVar<bool> _anchored` replicates. Client colliders are off only while Stored or in Transit, so a mounted C4 and a seated nuke disk stay clickable. NetworkTransform sync was planned server-only; it is still toggled on every peer, because a client with sync on keeps moving a just-stored item toward its queued local-space goals (deviation, `19b39e395`). `Item.ServerLaunch` covers throw, aimed drop, vending, gib throw and the outlet spit; `ApplySupportGravity` stays separate; `FrozenItem.cs` is deleted. | low-confidence / code | `Item.cs:482-531` |
| D-22 | D5 lock-in under one A6 rule id (SS3D0009). `[SingleWriter]` on the holder, `_anchored`, the hold API and the reasons; the A6 table holds `forceRenderingOff`, NetworkTransform sync, `Despawn` on an Item-typed argument (writer `ItemLifecycle`) and the `ServerVisualsUtility` exemption. A dev-build check in `Item.OnStopServer` catches a despawn through an untyped `GameObject`. No suppression survives Phase D. | SS3D A6 + code | analyzer-gate.md |
| D-23 | The divergence check: dev builds only, 32 items per frame round-robin, skipping in-flight presentation; log-only first, then a line in `known_unity_bad.patterns` a week after step 4. | code + taste | `Testing/multiplayer/lib/logwait.sh:88` |

**One PR, five steps** (owner, 2026-12-14: one PR addresses the architecture; this overrides Decision 6's one PR per item for Phase D, as review decision 35 keeps a coherent change in one PR at any size). The PR carries `Protocol-Bump: yes`. Each step is its own commit or commits and starts from a test that is red on develop, so the history reviews step by step. *Blind* work builds without Unity; *rig* needs the editor (scenarios, MPPM, built smoke).
- **Step 0 — Host renderer cache (D-17).** Blind: the patch, recorded with the others in [networking-session](systems/networking-session.md). Red first: EditMode `HostRendererCacheTests`.
- **Step 1 — Holder and applier (D1 and the Stored part of D3: D-2 to D-12, D-18's PaperForm, D-19, D-22's holder entry).** Blind: `ItemHolder`, `ItemPlacementApplier`, `IItemPresenter` on ContainerItemDisplay, LockerContents and PowerCellCharger, `AppliedHolder`, the doc comment on `Item.Container`. Red first: EditMode `ItemPlacementApplierTests` (the six ContainerMoveOrderTests sequences; item-first, container-first and container-despawn orders; pre-spawn equality). Rig: `mppm:stored-out-of-range` on a fixture station with an SMES, an APC and a filled locker ≥ 100 m from the clone's spawn (far: hidden; in range: hidden and parented; out and back: still there and hidden; late join), the same scripts in the built dedicated smoke; `mppm:late-join`, `mppm:reconnect` and `QuickEquipScenarios` stay green.
- **Step 2 — One release and one delete (D2: D-13 to D-15, D-22's despawn entry).** Red first: rig `mppm:reset-no-loose-items` (after a round reset neither host nor clone has Item roots in the reset-health leftovers, and no cell flew).
- **Step 3 — Physics holds (D4: D-20, D-21).** Red first: PlayMode `ItemHoldScenarios` (a mounted C4 stays anchored through a container release; the nuke disk keeps NukeSlot without the Update re-assert; the `ca91e01dc` wall-break drop).
- **Step 4 — Visibility reasons (rest of D3: D-16, D-18, D-22's `forceRenderingOff` entry).** Red first: a PlayMode host scenario where severed and style-hidden parts stay hidden across a forced `SetRenderersVisible` on the body.
- The divergence check ships log-only in step 1 (holder) and step 3 (holds); its bad-patterns line lands a week after step 4.

**Done when**
- A remote client out of a machine's range never sees a stored item; in range, out and back, and after a late join, every stored item stays hidden and parented (step 1, MPPM + built smoke).
- `ContainerMoveOrderTests`' arrival orders hold with no host skip and no `LocalHolders` (step 1, EditMode).
- A round reset leaves no loose Item roots on host or clone (step 2, MPPM).
- A mounted C4, a seated nuke disk and a C4 on a breaking wall behave as today (step 3, PlayMode).
- No `Renderer.enabled` write on a NetworkObject hierarchy outside FishNet and the exemptions, and SS3D0009 has no suppressions (step 4, analyzer + EditMode ratchet).
- The owner hand check: locker, medkit, throw and quick equip on a host and a remote client.

**Risks**
- *Lost tweens look wrong* (D-8): shows in the owner hand check of quick equip.
- *The renderer-cache patch hides something FishNet used to hide on the host:* shows in step 0's test and a host walk past lockers.
- *A presenter still depends on callback order* (locker heap, PowerCellCharger): shows in `LockerScenarios` and `PowerCellScenarios` on the clone.
- *The container-despawn loss (bug 2) isn't real, or has a second cause:* step 1's out-and-back step settles it before the applier is written.
- *The live server keeps the origin pile until step 1 ships* (D-1).

### Phase E — Session scope and start order

The most frequent bug class ([TECH_DEBT §1.34](TECH_DEBT.md#134-no-session-scope-or-start-order-contract)): about 20 lifecycle leaks and 14 start-order fixes since October. Each static, DDOL host and subscription invents its own reset. Today:
- `LeaveToMainMenu` (`NetworkSessionSubSystem.cs:341`) resets nothing.
- 85 `SubsystemRegistration` hooks run only at a domain reload, not on Leave or between rounds.
- About 450 mutable statics and 270 `static readonly` collections, plus 43 `DontDestroyOnLoad` call sites, have no declared lifetime.
- Ad-hoc `sceneUnloaded`, `OnStopNetwork` and `RoundState.Stopped` clears fill the gaps.
- Start order has `IWorldReady` and `WorldReadyPhase` and nothing generic, so consumers poll `TryGet` or patch defensively (`1cae3c1aa`, `925b6a798`).

State on the `NetworkSystemsHub` already lives exactly one session, because the hub is despawned: `RoundId`, respawn cooldowns, bot claims, ready and observer lists, OOC history, Last Round. Phase E is about statics, process-wide services and lazy DDOL runners.

**Self-grilled 2026-12-20** (autoplan, four rounds, frontier empty). Tags are as in Phase D: *code* was checked in code, *SS3D* is a doc section, *owner* is said by the owner, and *tg* cites /tg/station. *adaptation* changes a /tg/ answer for SS3D, and *taste* and *low-confidence* are the agent's recommendation until the owner says otherwise.

| # | Decision | Tag | Source |
|---|---|---|---|
| E-1 | Every mutable static and static collection declares a scope: Session, Round or Process. The default for state is to reset. /tg/ gets this by rebooting the world every round; SS3D can't, because a listen host, the editor and the tests run many sessions in one process. A dedicated server can still approximate it with `-exit-after-rounds`. | adaptation | /tg/ `SSticker.Reboot` (`code/controllers/subsystem/ticker.dm:770`) → `/world/Reboot` (`code/game/world.dm:354`) |
| E-2 | Four reset points. **Domain** runs at PlayMode entry with domain reload off, and runs Domain, Session and Round resets. **Session** runs Session and Round resets. **Round** runs Round resets only. Process state resets only at Domain. | taste | — |
| E-3 | Classification. State about world objects is Round. State about connections, players or the running session is Session. Input to a session's start, settings, caches and services are Process. So `ClientConnectionRecovery.FailureUiOwnedElsewhere`, `ConnectionNotices`, `SandboxProfile`, `-map` and the main menu's form values are Process, and `BeginSession` never wipes them. | code | `NetworkSessionSubSystem.cs:349`, `ClientConnectionRecovery.cs` |
| E-4 | Examples. Map editor invincibility (`EntityInvincibility.ResetAll`) is Session, so it survives Stop → Start, as `ac6f264b` intended. `SubSystems.ResetForNewSession` and `SimulationClock`'s full clear are Domain. `SimulationClock`'s subscriber clear is Session, `Expect.Empty`. `GibPools`, `HumanHealthController.ServerBodies`, `ClientWallMounts.Members` and the `SceneRegistry` lists are Round. | code | `Subsystems.cs:42`, `SimulationClock.cs:93`, `EntityInvincibility.cs:59` |
| E-5 | The build's first commit classifies all 85 `SubsystemRegistration` hooks in a table, the [appendix](#phase-e-appendix--hook-classification) below. Reviewing that table is the check. | code | — |
| E-6 | `ClientConnectionRecovery` decides when a session begins and ends, from the transport. `BeginSession` fires when either side reports Starting while the other is Stopped; `EndSession` runs once both are Stopped and the session's scene has unloaded (10 s at most), one frame later, because `Destroy` finishes at the end of a frame and services would otherwise still hold the session's last objects; a `BeginSession` in between cancels it. That covers Leave, a lost connection, a dedicated server going straight to Cold, `-testscript` clients, PlayMode fixture boots and the lifecycle pilot. A host's client retries (the server is already Started) don't fire Begin again, so they don't wipe the station the server just loaded. | code | `ClientConnectionRecovery.cs:146-182`, `AutomationSubSystem.cs:864`, `PlayModeTest.cs:243` |
| E-7 | A client that reconnects to the same round resets its Session state. Its client world was torn down with the transport, and replication rebuilds it. Client Session state may be lost on reconnect only if the server resends it or it is UI convenience. | taste / low-confidence | checked by `mppm:reconnect` at PR prep |
| E-8 | `EndRound()` is one idempotent clear-and-count; there is no `BeginRound`. The server calls it 500 ms after `StationUnload` (the settle, so despawns have finished), just before the reset-health line, and again at the top of `StartRoundSequence` when the station is still `NotLoaded`, which covers a stop that a later round operation cancelled. A pure client calls it in `SyncRoundState` on Preparing, after the last round's objects are gone; the host skips the client half. The Stopped clears of marks stay for presentation timing. The calls replace today's `RoundMarks.ClearLocal`, `GibPools.Clear` and `liquids.ServerClear` there. | SS3D + code | [rounds-lobby](systems/rounds-lobby.md) (a superseding operation cancels the stop), `RoundSubSystemBase.cs:271` |
| E-9 | A client runs its round reset before the new round's spawns. That relies on FishNet's reliable channel being ordered, with Preparing set before the template restore spawns anything. The E4 round test settles it. | low-confidence | — |
| E-10 | Resets run after both transports have stopped, and are independent of each other: a reset may not read another registrant's state. EditMode runs them in shuffled order. An `Unregister` on a cleared registry is a no-op. | SS3D | [core-subsystems](systems/core-subsystems.md) Pitfalls ("`Unregister` only removes the instance that is registered") |
| E-11 | `SystemsBootstrap`'s DDOL services that hold session data implement `ISessionScoped` and keep their `SubSystems` entries: `ClientSessionSubSystem`, `StructuralDamageSubSystem`, `FloorDecalView`, `AreaFloorStripeView`, `AirLockProximityService`. The lazy runners are Round-scoped and cleared, not destroyed, so pooled objects stay valid and first use isn't paid again every round: Gib, BloodDrops, GutRope, the liquid runners, `ItemPlacementCheck`. | owner | 2026-12-20 (question 10) |
| E-12 | How state registers. A static registers with a private static method `[SessionReset(Scope, Expect)]` that returns the number of entries it found. An instance implements `ISessionScoped` and registers on enable. `[SessionScoped]`, `[RoundScoped]` and `[ProcessScoped(reason)]` on fields only declare; nothing resets fields by reflection. The editor discovers resets through `TypeCache`; a player scans the `SS3D*` assemblies once, on `CodeWarmup`'s background thread. If the main thread waits more than 20 ms for that scan on the N100 runner, it is replaced by a generated list with a CI staleness check. | SS3D + taste (the 20 ms) | Decision 4 ("generated or found by reflection") |
| E-13 | Load order. The Domain reset is SessionScope's only `SubsystemRegistration` hook. The hooks that register rather than reset (`BotSpawns` and the like) move to `AfterAssembliesLoaded`, which Unity runs after every `SubsystemRegistration` hook. An EditMode audit fails on any other `SubsystemRegistration` hook in an `SS3D*` assembly, runtime or editor. Test assemblies and vendored packages are excluded. | code | — |
| E-14 | Each registrant declares `Expect.Empty` or `Expect.Clears`. **Empty** is state that despawn and unregister should already have emptied, so a non-zero count is a leak. **Clears** is client-local or never-despawned state that the reset exists to drop: decals, `RoundMarks`, `GibPools`, floor liquids. A `Clears` must name that state, or the unregister that is missing. The resets added by `5b8388fd` and `df0e5a28` are `Clears` and are listed as debt. | taste | — |
| E-15 | The same reset behaves differently in each build. **Release:** the reset is the fix, and the counts go to `reset-health.jsonl` as a new `registrants` field; the existing fields keep their meaning. **Dev and editor:** a non-zero Empty count logs a Warning naming the registrant. **CI:** E4 fails on any non-zero Empty count. | owner | 2026-12-20 (question 10) | [rounds-lobby](systems/rounds-lobby.md) (reset-health) |
| E-16 | The independent-review checklist polices `[ProcessScoped]` and `Expect.Clears` reasons: a Process reason that isn't settings, an immutable asset cache, a log sink or a process service blocks. There is no stored approved list (Decision 3's amendment): the Growth check (landed with RE-SS3D/SS3D#1928) gains two total counters, new `[ProcessScoped]` and new `Expect.Clears`, which a maintainer lets through with `growth-waived`. | taste + owner | Decision 3, analyzer-gate (Growth check) |
| E-17 | Static events declare a scope only where one scope clearly applies, for example `AtmosIgnition.Exposed`, `PipeFaultSync.PipeRuptured`, `DragRegistry.Changed` and `TwoHandedWeaponRules.ReservationChanged`, checked event by event. An event with both process-wide and session subscribers stays undeclared and is not split in this PR. E4's scan for destroyed delegate targets covers every static event either way. | taste | — |
| E-18 | Old resets. All 6 `sceneUnloaded` handlers go. `IsOwner`-gated unsubscribes in teardown lose the gate (A4). Unity-null checks stay, because they also guard despawn races, except at `1d51ca7dc` and `6006293f3`, and only once E4 shows those subscribers are gone. | SS3D + code | A4 |
| E-19 | The migration covers the 85 hooks, the 6 `sceneUnloaded` handlers, the §1.34 sites, the §1.39 per-cell registries (Round), the DDOL services and runners, and the existing `RoundState.Stopped` clears. Everything else is grandfathered. Leaks left in unregistered code are caught by E4's checks that don't depend on registration: DDOL roots, destroyed delegate targets, `SimulationClock` subscribers, `SceneRegistry` lists and reset-health's leftover groups. | taste | — |
| E-20 | **E2 is a new rule, SS3D0015:** a `static readonly` collection mutated outside its type initializer (`Add`, `Remove`, `Clear`, an indexer set, `TryAdd`), unless the field declares a scope. Immutable lookup tables built in a static constructor are never flagged. SS3D0013 (landed 2026-12-20 with RE-SS3D/SS3D#1928) already catches the non-readonly half; this PR makes it accept a scope attribute instead of the file pragma, so a declared static needs no suppression, and rebuilds the analyzer DLL. | code | [analyzer-gate](systems/analyzer-gate.md) SS3D0013 |
| E-21 | SS3D0015 (and SS3D0016) grandfather existing sites as SS3D0012–0014 do: one `Grandfathered` pragma per file (in a type over the class-size cap, on the blank line before `namespace`), a file count in `AnalyzerSuppressionRatchetTests` that only falls, and a per-file Growth counter so a grandfathered file gains no site. A file that already carries the SS3D0013 pragma gets the new id on the same line. A file whose statics all declare a scope loses its SS3D0013 pragma, and the ratchet entry falls. | SS3D | analyzer-gate.md (Grandfathered files and the Growth check) |
| E-22 | SS3D0015 misses a local alias, a helper call and a holder object whose fields are collections. These are documented false negatives, backed up at runtime by E4. Closing them needs dataflow analysis, which A4's one-method bar rules out. | SS3D | A4 |
| E-23 | **SS3D0016:** in a `SubSystem` or `NetworkSubSystem` subclass, a member assigned in Unity `Start` and read by a public member is an error. FishNet `OnStart*` stays out of scope. Existing sites are grandfathered as in E-21. It enforces E-27. | owner | 2026-12-20 (question 7: yes) |
| E-24 | **E3 is `SubSystems.WhenRegistered<T>(Component owner, Action<T>)` and `WaitForRegistered<T>(CancellationToken)`, which wait for registration only.** World phases stay on `WorldReadinessSubSystem.WaitUntilAsync` and `IWorldReady`. A wait is cancelled when its owner is destroyed (`destroyCancellationToken`) or the session ends, and cancelling removes it from the pending list. On a host, each call gets one callback. | code + taste | `IWorldReady.cs:13`, `WorldReadyExtensions.cs:13` |
| E-25 | A wait still pending after 30 s logs one Warning per type per process, in the editor and dev builds only. There is no table of which subsystems exist on which peer; waiting on a type this peer never builds is a caller bug the warning names. The text must not match `known_unity_bad.patterns`. | taste | — |
| E-26 | The `UniTask.WaitUntil(() => SubSystems.TryGet(…))` polls convert to `WaitForRegistered`, found by grep: `RoundSubSystem.cs:100` and `:192`, and `Mind.SyncPlayer`'s wait for `PlayerSubSystem`. | code | — |
| E-27 | A subsystem initializes everything its public API reads in `OnAwake`, before `SubSystems.Register`. That is the `1cae3c1aa` `TileSubSystem.Loader` case, which was about initialization in `Start`, not registration. The rule goes in core-subsystems' extension points. | code | `SubSystem.cs:16`, `NetworkSubSystem.cs:17` |
| E-28 | **The OnChange half of E3 moves to Phase L3 (owner, question 9; revises this section's earlier E3 text).** That half is converting presentation handlers to recompute from replicated state. The rule goes in the networking-session map now: state recomputes from the current value, and one-shot effects fire only on a live transition, never on the first sync or a late join (RE-SS3D/SS3D#1594). L3's parity sweep converts handlers. The four known start-order fixes (`1cae3c1aa`, `925b6a798`, `72a58cb9f`, `a277a2494`) stay as they are. | owner | 2026-12-20 |
| E-29 | E4 asserts after Leave: no Empty registrant reports a non-zero count, DDOL roots are within the allowed set, no static event's delegate targets a destroyed `UnityEngine.Object`, `SimulationClock` has 0 subscribers, the `SceneRegistry` lists are empty, and the existing InputAction check passes. After a host round Stop → Start: Round Empty registrants report 0, and reset-health carries `registrants`. | code | `RespawnScenarios.cs:134` |
| E-30 | DDOL roots are enumerated with a probe object marked `DontDestroyOnLoad`, from its `scene.GetRootGameObjects()`. All 43 call sites are classified in this PR. A root that may survive carries `[ProcessScoped(reason)]` on its component class; a runner implements `ISessionScoped` and must report empty. FishNet's `NetworkManager` and vendored roots (DOTween, Coimbra) go on a list on the test side. | low-confidence (count) | — |
| E-31 | Who tests what. **EditMode:** discovery, idempotence and shuffled order, the wait cases, the audit that `[SessionReset]` methods are private, the hook audit, and SS3D0015's rule tests. **PlayMode:** a new `SessionScopeScenarios` fixture (planned as `SessionLeaveScenarios`) with its own boot takes the Leave test, folding in the existing InputAction test moved out of `RespawnScenarios`. The round-restart test joins an existing host round fixture (`TestEndBeatSeconds` = 3). That adds about a minute, within D15's ~6 min; if it runs over, the round test moves to the nightly. `mppm:reconnect` runs at PR prep. | SS3D + low-confidence (timings) | [testing philosophy](2026-11_testing-philosophy.md) |
| E-32 | Decision 8's lock-in: `[SingleWriter("SS3D.Networking.ClientConnectionRecovery", "SS3D.Systems.Rounds.RoundSubSystemBase", "SS3D.Systems.Rounds.RoundSubSystem")]` on `BeginSession`, `EndSession` and `EndRound`. `[SessionReset]` methods are private; tests reach them through SessionScope's internal test entry point. | code | analyzer-gate.md (SS3D0009) |
| E-33 | One unstacked PR, with no `Protocol-Bump` because no wire format changes (owner, 2026-12-20: as few PRs as possible, never stacked; overrides Decision 6 as Phase D did). Every commit compiles and passes EditMode on its own. Develop is merged in just before the PR opens. | owner | 2026-12-20 session |
| E-34 | `CellMap<T>` is out of this PR (owner, question 8; revises TECH_DEBT §1.39's "reset at session scope (E1)"). The per-cell registries only get a Round reset here, which runs after unload and before the next station loads. The `TileCoord` and map-identity change is the next PR, opened after Phase E merges (not stacked). *Built 2026-12-21:* map identity is `TileCoord.MapId`, with no generation number, since the Round reset covers a station reload; chunk and region registries go by their first tile; resets stay per type, so a leak names its registry; SS3D0017 keeps the old shape out. | owner | 2026-12-20 |
| E-35 | A reconnecting builder's client invincibility mirror is cleared to match the server, which already dropped the flag with the old connection id. What damages the player doesn't change. Re-sending the flag on reconnect is out of scope. | code | `EntityInvincibility.cs:23-30` |

**One PR, seven commits.** All of it runs on a machine with the Unity editor (MCP), so there is no separate rig visit.
1. **E4, red first.** Add `SessionScopeScenarios` and the round-restart test, both PlayMode, with the expected failures listed in the commit message. EditMode stays green.
2. **SessionScope core.** Add `SessionScope`, `[SessionReset]`, `ISessionScoped`, the scope attributes and discovery. Wire Begin and End into `ClientConnectionRecovery`, and `EndRound` into `RoundSubSystem` and `RoundSubSystemBase`. Add EditMode tests for discovery, idempotence and shuffled order, the private-method audit, and the `[SingleWriter]` lock-in.
3. **Hook conversion.** Write the classification table (appendix), convert the 85 hooks mechanically, move registration hooks to `AfterAssembliesLoaded`, and add the hook audit.
4. **Hand migrations.** The `sceneUnloaded` handlers, the §1.34 sites, the §1.39 registries, the DDOL services and runners (all 43 classified), the Stopped clears, single-scope static events, and the reset-health `registrants` field.
5. **Analyzer rules.** SS3D0015 and SS3D0016 with their tests, pragmas, ratchet entries and Growth counters; SS3D0013 accepts a scope attribute; the Growth counters of E-16. Rebuild the DLL.
6. **E3.** `WhenRegistered` and `WaitForRegistered`, their EditMode tests, and the poll conversions.
7. **Docs.**
   - Maps: core-subsystems (scopes, the OnAwake rule, `WhenRegistered`), networking-session (Begin and End, the OnChange rule), rounds-lobby (round reset points, reset-health), analyzer-gate (SS3D0015) and networking-session-testing (the fixtures).
   - This section's status, Phase L3's new scope, and TECH_DEBT §1.34 (partially resolved) and §1.39 (`CellMap<T>` still open).
   - One rule for the PR template, CONTRIBUTING and AGENTS.md: "new static state declares a scope".

**Done when:**
- E-29 passes in PlayMode.
- `SubsystemRegistration` hooks outside SessionScope, `sceneUnloaded` handlers, unclassified DDOL call sites and `TryGet` polls are all at 0, checked by EditMode audits and grep.
- SS3D0015 and SS3D0016 are on, and SS3D0013 accepts scope attributes.
- E-32's lock-in is in place.
- `mppm:reconnect` is green.
- TECH_DEBT §1.34 is updated.
- **Validation:** `validate.sh --steps compile,editmode` plus the PR's **PlayMode:** line for the two fixtures. `lifecycle` and `mppm:reconnect` run at PR prep.

**Risks**, with how each would show early:
- **A reset wipes state a live session needs.** A Process input classified as Session would show as a broken join or host in commit 2's first PlayMode run. E-3's rule and the table are the guard.
- **Client round-reset order (E-9).** It would show as the E4 round test going red only with a remote client. If FishNet reorders, move the client's reset to the top of the round-start messages.
- **The reflection scan costs too much in players.** Measure it in commit 2 on a player build; E-12's 20 ms cap switches to a generated list.
- **The PR conflicts with develop at ~85 hook sites.** Each conversion is one attribute line; convert last, merge develop right before opening.
- **SS3D0015's grandfathered file count is larger than estimated (60–100 files).** Count it before writing pragmas. If it's over ~150, ask the owner before grandfathering.

**Implementation notes** (built 2026-12-20, where the build differs from the plan):
- Both PlayMode tests live in one fixture, `SessionScopeScenarios` (Leave, and a host Stop → Start), with its own boot; the Leave test also took the InputAction check from `RespawnScenarios`, as planned. Found in review: a Domain reset only clears (BloodSplats had subscribed in one, so builds lost the handler), and a parentless sound left its pooled source as a `DontDestroyOnLoad` root (`AudioSubSystem`); both have a test now.
- `EndSession` waits for the session's scene to unload (10 s cap) plus a frame, not only for both transport sides to stop: until then destroyed objects still count, so the Empty resets reported live state as leaks.
- The Leave test found process-wide hosts holding session objects through Unity's `== null` (true for a destroyed object, so the unsubscribe returned early). `MainHudSubSystem`, `StoragePanelHost` and `ClientSessionSubSystem` now drop with `ReferenceEquals`; the HUD and storage panel's shared follow logic moved into `SessionModalWatch` to keep both under the class-size cap.
- The leak probe skips public and `[SerializeField]` fields: an unassigned serialized reference is Unity's fake null, not a leak.
- SS3D0015 skips array element writes (fixed-size buffers), which brought its grandfathered files from 154 to 146. SS3D0016 follows private methods called from the start, where 4 of its 5 sites are.
- The round reset and the reset-health line run together in `RoundObservability.EndRound`, the third `[SingleWriter]` caller of `SessionScope.EndRound`.
- E-26: `Mind.SyncPlayer` no longer polled by the time of the build. Converted: `RoundSubSystem` (two), `AtmosSubSystem`, `DisposalSubSystem`. `QuickplaySubSystem` keeps a poll on purpose: it waits from before the session begins, and `BeginSession`'s reset cancels earlier waits. The audit allows only that file.

#### Phase E appendix — hook classification

Commit 3 converted the 85 hooks. Ten of them registered rather than reset, and moved to `AfterAssembliesLoaded`:
`InvariantCultureBootstrap.ApplyInPlayer`, `Paths.CacheExecutableFolder`, the Power, Atmos and Patrol
`SystemsViewDomain.Register`s, `AutomationCharacter.Register`, `BugReportLogTail.Hook`, `ConstructionFloorTiles`,
`PourSlosh.Install`, `NpcSpawnPalette.Register` and `BotSpawns.Register`. `SessionScope.ResetDomain` is the one
`SubsystemRegistration` hook left, and `SessionScope_IsTheOnlySubsystemRegistrationHook_InGameCode` keeps it that way.

The rest became the resets below. Rule: world objects are Round, connections, players and the running session are
Session, and settings, caches, shared materials and bootstrap flags are Domain (reset only when the editor enters Play
Mode). Four resets were added beside a hook, because the leak tests found what the hook only cleared on the next Play:
`AreaCrisis.ClearWarnings`, `RendererHiding.PruneRound`, `BodyNetworkCounters.DropDespawnedBodies` and
`SimulationClock.DropSubscribers`, plus both `WallMountStandoff` resets. An empty "Why it clears" means Expect.Empty:
the owner should already have removed it, so a count is a leak.

| Scope | Type.method | Expect | Why it clears |
|---|---|---|---|
| Round | `AreaCrisis.ClearWarnings` | Empty |  |
| Round | `BloodFall.ResetStatics` | Empty |  |
| Round | `BodyNetworkCounters.DropDespawnedBodies` | Clears | despawned bodies wait for the next telemetry window |
| Round | `BreakableDevice.ResetLooseDevices` | Empty |  |
| Round | `ClientSightTiles.ResetStatics` | Empty |  |
| Round | `ClientWallMounts.ResetStatics` | Empty |  |
| Round | `FloorDrain.ResetStatics` | Empty |  |
| Round | `FloorLiquidStir.ResetStatics` | Empty |  |
| Round | `FloorLitter.ResetStatics` | Empty |  |
| Round | `GibOrgans.ResetStatics` | Empty |  |
| Round | `GibRemains.ResetStatics` | Empty |  |
| Round | `GibSettle.ResetStatics` | Empty |  |
| Round | `HumanGibbing.ResetStatics` | Empty |  |
| Round | `HumanHealthController.ResetServerBodies` | Empty |  |
| Round | `ItemPlacementApplier.ResetStatics` | Empty |  |
| Round | `ItemPlacementCheck.ResetStatics` | Empty |  |
| Round | `PackingSlipReceipts.ResetStatics` | Clears | a round's packing slips end with the round |
| Round | `RendererHiding.PruneRound` | Clears | renderers destroyed with their objects; the map only prunes itself past 4096 entries |
| Round | `StowRegistry.Forget` | Empty |  |
| Round | `TileRemovalSchedule.ResetForNewSession` | Empty |  |
| Round | `WallMountStandoff.ForgetMounts` | Empty |  |
| Round | `WallPanelSides.ResetStatics` | Empty |  |
| Round | `WindPassable.ResetStatics` | Empty |  |
| Session | `AudioSourceOcclusion.ResetListenerCache` | Clears | the cached listener is on the session's camera; it is found again on next use |
| Session | `BodyInputCounters.ResetStatics` | Clears | per-connection telemetry, pruned only at the next window's flush |
| Session | `GhostRosterClient.ResetStatics` | Clears | a count of ghost rosters received this session |
| Session | `IMapEditorLiquids.ResetStatics` | Clears | the map editor's liquids view of the session |
| Session | `InspectClickInput.ResetStatics` | Clears | an inspect click armed in the last session |
| Session | `InteractionOutlineView.ResetInspected` | Clears | the view under inspection belongs to the session |
| Session | `SimulationClock.DropSubscribers` | Empty |  |
| Session | `StationDetonationPresentation.ResetOnPlay` | Clears | when the last detonation played, on this session's clock |
| Session | `TileMutationBatch.ResetForNewSession` | Empty |  |
| Session | `WallMountStandoff.ForgetMap` | Clears | the observed map is destroyed with the session |
| Session | `WorldSimSuspension.ResetForNewSession` | Empty |  |
| Domain | `AdminInspectorSubSystem.ResetStatics` | Empty |  |
| Domain | `AreaCrisis.ClearStatics` | Empty |  |
| Domain | `AssemblyItemIconCache.ResetStatics` | Empty |  |
| Domain | `AtmosIgnition.ResetStatics` | Empty |  |
| Domain | `BloodSplats.ResetStatics` | Empty |  |
| Domain | `BodyNetworkCounters.ResetStatics` | Empty |  |
| Domain | `ConstructionWorkVfx.ResetStatics` | Empty |  |
| Domain | `CornerReadoutView.ResetStatics` | Empty |  |
| Domain | `DebugMenuView.ResetStatics` | Empty |  |
| Domain | `DebugTools.ResetForPlayMode` | Empty |  |
| Domain | `DragContacts.Reset` | Empty |  |
| Domain | `DualGridWallConnector.ResetShells` | Empty |  |
| Domain | `EnergyWeaponVfx.ResetState` | Empty |  |
| Domain | `ExtinguisherSprayVfx.ResetState` | Empty |  |
| Domain | `FlamethrowerVfx.ResetState` | Empty |  |
| Domain | `FloatingLiquidView.ResetStatics` | Empty |  |
| Domain | `FloorLiquidFire.ResetStatics` | Empty |  |
| Domain | `FloorLiquidFlames.ResetStatics` | Empty |  |
| Domain | `FloorLiquidKinds.ResetStatics` | Empty |  |
| Domain | `FloorLiquidWaves.ResetStatics` | Empty |  |
| Domain | `FloorMarkView.ResetStatics` | Empty |  |
| Domain | `GhostJumpAbility.ResetStatics` | Empty |  |
| Domain | `GibChunks.ResetStatics` | Empty |  |
| Domain | `GibPools.ResetStatics` | Empty |  |
| Domain | `GibRunner.ResetStatics` | Empty |  |
| Domain | `GibSpatter.ResetStatics` | Empty |  |
| Domain | `GutRope.ResetStatics` | Empty |  |
| Domain | `InspectItemCatalog.ResetStatics` | Empty |  |
| Domain | `InspectTileCatalog.ResetStatics` | Empty |  |
| Domain | `InspectorFieldReader.ResetStatics` | Empty |  |
| Domain | `LiquidDrops.ResetStatics` | Empty |  |
| Domain | `LiquidLeakRunner.ResetStatics` | Empty |  |
| Domain | `LiquidStream.ResetStatics` | Empty |  |
| Domain | `LocalSpeechDebugTrigger.ResetStatics` | Empty |  |
| Domain | `LockerPileSpace.ResetStatics` | Empty |  |
| Domain | `LogIndicatorView.ResetStatics` | Empty |  |
| Domain | `MachineScreenVideo.ResetStatics` | Empty |  |
| Domain | `MapEditorObjectSettingsServer.ResetStatics` | Empty |  |
| Domain | `NapalmSurfaceVfx.ResetState` | Empty |  |
| Domain | `RendererHiding.ResetStatics` | Empty |  |
| Domain | `SceneRegistry.ResetForNewSession` | Empty |  |
| Domain | `ScreenEffectsDebugMenuView.ResetStatics` | Empty |  |
| Domain | `SimulationClock.ResetForNewSession` | Empty |  |
| Domain | `StructuralHitResolver.ResetStatics` | Empty |  |
| Domain | `Subsystems.ResetForNewSession` | Empty |  |
| Domain | `SystemsBootstrap.ResetStatics` | Empty |  |

### Phase F — Hand actions and upper-body pose

This is the November paydown's P4.1–P4.3 and P4.5, in scope as written there, with two additions found since:

- **F1 — One "can act" rule.** The new predicates join the merge: `Hand.CanActNow`, static `Hand.CanUse`, `BodyDraggable.CanDraggerAct`, `HumanoidDropPoint` / `HumanoidDragHold`'s `IsKnockedDown || reach`, and `HumanoidCombatController.cs:140`.
- **F2 — The procedural pose layer gets an order.** Its seven per-frame pose writers (TurnLean −20 … HandRelease 30) are ordered by one pose pipeline that reads the upper-body activity model (P4.2), not by script execution order.
- **F4 — `AnimationOrchestrator` is the only Animator writer.** Done with K4 since 2026-12-20, because one SS3D0009 entry locks it with the body's other local state; the design below stands. `Ragdoll`, `RagdollPoseBlend` and `ProceduralHumanoidAnimator` stop setting `Animator.enabled`, layer weights and parameters. They request instead: `SuppressPosing(reason)` (enabled while the set is empty), a full-body request with its layer-3 weight, and a capture that restores layer weights. Layer 3 reads `Ragdoll.Presentation` directly, not a `BodyState` copy that can arrive late. *Built 2026-12-23* as `Humanoid/Body/BodyAnimator.cs`, a small owner beside `BodyPhysics` instead of the orchestrator, which sits at the class-size cap: `SuppressPosing` (Fallen, DrawnProcedurally), `ShowFullBody` (Lying, Seated) and `SampleStart`, which shows one layer alone until `ShowAllLayers` gives the asked weights back. Parameters are not covered: the orchestrator writes them, and `JetpackVisuals` its own `FloatRate`.
- **F3 — Owner-sent pose state is validated.** `CmdSetThrowReady` accepts `Active` only when `CanThrow` holds, and `CmdSetMovementIntent` is clamped to legal values. Both pose the server's hit zones (review of RE-SS3D/SS3D#1569).
- **Tests:** as November Phase 4; `visual` for any pose change.

### Phase G — Outer layers out of `SS3D.Systems`

This is the November P8.1 and P8.5, pulled forward because they cut compile time and the size of the cycle graph for everyone.

- **G1 — `SS3D.Automation`.** `Systems/Testing` (5.7k lines, 11 `*Automation.cs` families) moves to an asmdef compiled under `SS3D_AUTOMATION`. The rest is as November P8.1 and its Decision 15.
- **G2 — UI views out of Systems.** The 44 UI Toolkit files in `SS3D.Systems` (15.3k lines, up from 26) move to `SS3D.UI.*` feature assemblies (November P8.5).
- **G3 — The Procedural Animation Viewer leaves the player build** (added 2026-12-20). `Procedural/Viewer` (104 files, 29.6k lines, 5.4k under `#if UNITY_EDITOR`) moves to an editor or dev assembly, and its rule copies (limp threshold, capabilities, one-handed holds) call the real functions (TECH_DEBT §1.24). *Done 2026-12-29:* `SS3D.ProceduralViewer`, constrained to `UNITY_EDITOR`. One restatement stays: `ProceduralAnimationViewer.GunInOneHand` answers from the viewer's own toggles, before there is a `ProceduralCombatState` to ask.
- **Tests:** as November Phase 8, including its Pitfalls list for moved types.

### Phase H — Replicate only what a client may see

- **H1 — Container contents** (§1.31): per-container observer conditions.
- **H2 — Health debug detail:** `HealthDebugDetail` is sent only to admins and to a scanning player's target query, not to every observer. Health scanner data comes from a server reply.
- **H3 — Paper pages:** `NetworkedCanvas` page sides go to a client when it opens or reads the paper, not to every observer. That is up to 96 KB per paper in pockets and bins.
- **H4 — Read permissions on SyncTypes:** owner-only state uses FishNet 4 `SyncTypeSettings` read permissions. The review's dimension 3 asks about it for any new SyncType.
- **Tests:** a hosted PlayMode test per item, where a non-owning client asserts it never receives the hidden state; `mppm:late-join`. `Protocol-Bump: yes`.

### Phase I — Other single owners

Each follows the pattern of the owners with a quiet bug history (doors, lights, `RendererHiding`): one owner combines requests or reasons, and nothing else writes the state. Each ships with A6's lock-in.

- **I1 — Keyboard focus belongs to `InputArbiter`.**
  - One global hook on UI Toolkit `FocusIn` / `FocusOut` pushes and pops the `TextEntry` context for any `TextField`, replacing the opt-in in each of 14 views.
  - Panels in a gameplay context drop directional navigation at their root, which generalizes `MapEditorNavigationGuard`.
  - Views declare "modal" or "holds text"; they never toggle input maps themselves (`07f6990aa`, `43caeff0d`).
  - Small and high-value; it can go first.
- **I2 — `KnockdownLedger` on `Ragdoll`.**
  - Each source adds an entry `(source, until or untimed, hit direction)`: health floors, combat stun, blast, wind, shock, sprint trip, admin, and the player's own hold (`FallDownAction`, untimed until they get up or health downs them).
  - Presentation is derived from the entries. This replaces the add / max / direct-write mix on `_knockdownTimer` and the `_healthOwnsFloor` latch.
  - Combat applies stun through one `ServerApplyStun(zone, seconds)`, which holds the armor rule once. Today armor blocks stun on ranged hits but not on melee. The owner says that's probably not intended (2026-12-04), but armor hasn't been tuned yet. So I2 keeps today's behaviour, moves both into the one function with the difference flagged there, and the rule itself is settled in the armor tuning pass.
- **I3 — `HudArbiter`** (November P7.2, pulled forward).
  - One client-side owner of hide reasons (`MapEditor`, `MachineUi`, `Menu`, `NotInRound`, `Ghost`, `Examine`) and one sorting-order table.
  - MainHud, StoragePanel and the overlays subscribe to its result, and the Map Editor, Machine UI and menu push reasons.
  - Only the arbiter subscribes to per-session subsystems, so the `1d51ca7dc` re-subscribe bug can't recur.
- **I4 — One property-block owner per renderer.** Writers set named slots, and the owner merges them into one `MaterialPropertyBlock`. `Selectable`'s `SetPropertyBlock(null)` can then no longer wipe emissive, power-light or paper properties (`faecf6894`).
- **Lower, fix when touched:**
  - the map editor restores the camera FOV it changed;
  - one movement-speed function, so the coast copy stops dropping gear;
  - a locker's lock goes through a `Locker` method like `SupplyCrate`'s, as its door does (`ServerSetOpen`); folded into I5;
  - `SimulationChannel.Paused` becomes reasons, like `WorldSimSuspension`.
- **I5 — One `Openable` and `IdLock`** (added 2026-12-20, TECH_DEBT §1.39). The about nine open flags and five ID-lock toggles become one pair: the open state and the lock each have one setter, access goes through `IdAccessSubSystem.CheckAccess` with a device for the auth log, and the gate raises a change that the container system answers by closing panels. `Locker.IsLocked` loses its public setter (four writers today). Locker, SupplyCrate, ExtinguisherCabinet, MaintenancePanel, ApcCover and the Emitter move first.
- **I6 — Shared body predicates.** `IsOnFloor`, `IsIncapacitated` and `IsDead` on the health snapshot replace the seven, five and two-source copies (TECH_DEBT §1.40). Behaviour differences between the copies (Critical speech, getting up) are listed in the PR and kept unless the design doc says otherwise.
- **I7 — Typed interaction ids** (TECH_DEBT §1.43). A unique id per interaction type, checked by a test, replaces `GetGenericName()` as the wire identity and dispatch fallback; each interaction declares its animation kind, replacing `InteractionAnimation.ChooseClip`'s switch. The display name stays a localized string. `Protocol-Bump: yes`. *Done 2026-12-20:* `IInteraction.Id` is an `InteractionId` from the type (plus a variant key where one type stands for several interactions), sent as a 32-bit hash; `IInteraction.Clip` declares the gesture, and assembly step rules carry theirs; `GetGenericName()` and the Growth check's interaction-names total are gone. `InteractionIdUniquenessTests` now checks that no two types hash alike and that a declared `Id` or `Clip` is the one the interface calls. Two types the old switch sent by name keep their own: the light switch's `ToggleInteraction` sets `Clip`, and automation finds an interaction by its id's name or a base type's (`InteractionTestRunner.Named`).
- **Tests:** an EditMode test per owner on its combine rule (a fake clock for the ledger); `scenarios:Combat` for I2; `visual` for I3 and I4; a PlayMode focus test for I1 (WASD in a focused field moves nothing and walks no focus); `scenarios` for the lockers and crates in I5; the id-uniqueness test and `mppm:oneshots` for I7.

### Phase J — Live bugs and dangerous tools

Small fixes from the 2026-12-20 audit (TECH_DEBT §4). Each is its own PR or rides with the phase named.

- **J1 — Carrying sees walls.** `CarryRules.IsWallBetween` uses the layer walls are actually on, through the query helper of TECH_DEBT §1.46, with a test that every layer a query names is used by some asset.
- **J2 — Stowed bodies.** `RagdollMuscles.Wake()` does nothing to a stowed body; `HandheldLightVisuals` stays dark while its holder is stowed. Interim fixes with a regression test each; K1 and K3 replaced them (2026-12-22).
- **J3 — The hub rebuild goes.** Delete "Rebuild NetworkSystemsHub Prefab" and its batch entry; fix the docs that point to it ([editor-tooling-tiers](2026-07_editor-tooling-tiers.md), the networking-session and core-subsystems maps, agent-first composition, `NetworkSystemsHub.cs:12`). M4 replaces the append recipes.
- **J4 — Recipes stop reseeding.** `CleanbotRecipe` stops calling "Reseed Supply Catalog"; that menu, "Apply Job Kits" and the Examine localization migration menus are deleted (tier C).
- **J5 — ID access is checked in editor play.** `AllowConsoleAccessEditing` defaults to false, toggled from the F1 menu; check whether release builds define `DEVELOPMENT_BUILD`.
- **J6 — The client memory leak.** Find what grows 250 MB a minute (`248fa0d1`'s census), with `diagnosing-bugs`.
- **J7 — Dead code and tests that guard nothing.** Delete `Tile/UI/AssetSlot.cs` (unreferenced; lower SS3D0004's ratchet), `Assets/Editor/URPMigration`, `Tools/migrate_health_prefabs.py`, the empty `KnownIssueReproduction` assembly and the two unreferenced PanelSettings assets. Rewrite the six tests that pass with their fix removed (TECH_DEBT §4) so each fails without it.
- **Tests:** a test per fix that fails on develop; `compile,editmode`; `scenarios:Environment` for J2.

### Phase K — One owner for the body's local state

What body network state left to each peer (Decision 8, TECH_DEBT §1.40). Each owner combines reasons like `ItemPhysics` and `RendererHiding`; snapshot-and-restore goes.

- **K1 — `BodyPhysics`.** Bone `Collider.enabled` and `Rigidbody.isKinematic` come from reasons: Stowed, Severed (per zone), Gibbed, Resting, NotSimulated (a client, or the server's standing body). `StowRegistry`, `HumanAnatomyController`, `AnatomyNode`, `HumanGibbing`, `GibRemains`, `RagdollMuscles` and `Ragdoll.ToggleKinematic` add and remove reasons; `Wake` clears Resting only. *Built 2026-12-22:* `Humanoid/Body/BodyPhysics.cs`, added to the body on first use, so no prefab changed. Severed holds colliders only: the bone hangs from the torso by its joint, and holding it kinematic, as `AnatomyNode` did for a part with its own rigidbody, would pin the ragdoll in the air.
- **K2 — One mover for a body nobody owns.** `BodyDraggable.StepController`, `Ragdoll.MoveUpright` and `BodyMover` send step requests to the server's movement step, as an owned body's do; the get-up's root writes join them. `CharacterController.enabled` is computed in one place, with the knockdown rule `HumanoidLivingController` uses. *Built 2026-12-23:* `Humanoid/UnownedStep.cs` runs in the living controller's tick and takes a stow, the wind, a shove and a drag's pull. The get-up still moves the root on each peer that blends it, now through `BodyMover.SlipUnder`: the blend samples the clip under the moved root, so the move can't wait for the next tick. `CharacterControllerOwnership` is the only writer of `CharacterController.enabled`.
- **K3 — Stow by reasons.** `StowRegistry` adds a Stowed reason to `RendererHiding`, `BodyPhysics` and a light owner instead of remembering and restoring values; `HandheldLightVisuals` asks the light owner, which hides a held light while its holder is stowed. *Built 2026-12-22:* the light owner is `Humanoid/Body/BodyLight.cs`, one per lamp. A light with a switch of its own that doesn't know `BodyLight` comes back as it stood when it was stowed.
- **K4 — Lock them in.** SS3D0009's table gains `Rigidbody.isKinematic`, `Collider.enabled`, `Animator.enabled`, `Animator.SetLayerWeight` and `Light.enabled` for components under a body or item root, each with its owner list and no suppressions. This takes F4 (one Animator writer) into this phase, because the same rule locks both. *Guard landed 2026-12-20* ([analyzer gate](systems/analyzer-gate.md)): `isKinematic`, `Animator.enabled` and `SetLayerWeight` are in, each listing every writer SS3D has today (15, 8 and 9 types; the table can't see a component's root, so the lists cover all writers, not only bodies and items). K1 and F4 shrink them. `Collider.enabled` and `Light.enabled` were dropped in review (RE-SS3D/SS3D#1928): their writers are mostly furniture, effects and automations no K phase takes over, so the lists would only grow (§1.33). *2026-12-22:* the body's half landed with K1 and K3, scoped by where the writing code lives: body code (`Entities/Humanoid`, `Health` and the held items that shine) switches a collider only through `BodyPhysics` and a light only through `BodyLight`. `isKinematic` went from 15 writers to 10. *2026-12-23:* with K2 and F4, body code switches a `CharacterController` only through `CharacterControllerOwnership`, and the Animator lists hold `BodyAnimator` and the lobby's, viewer's and editor's own bodies.
- **Tests:** characterization first, expected red on develop: stow a resting body, push it, sever a limb while stowed, unstow; assert no bone is simulated with its collider off (a severed limb's aside) and no stowed light shines. `scenarios:Environment`, `scenarios:Combat`, `mppm:ragdoll-observer`, `mppm:drag`, and `mppm:late-join-poses` for K4's Animator part.

### Phase L — Peers read the server's values

- **L1 — The rule, written down.** In the [networking-session](systems/networking-session.md) map and the review skill: a value that decides an outcome is computed on the server from the server's state and replicated; a peer may predict it but never decides it from its own inputs (TECH_DEBT §1.42). A PR that adds such a computation on a client blocks. *Done 2026-12-21.*
- **L2 — `[Server]` and `[Client]` banned.** An analyzer error (A4) on the attributes in SS3D code, with the ~570 sites converted to `IsServerInitialized` / `IsClientInitialized` guards folder by folder under a ratchet that only falls. *Guard landed 2026-12-20* ([analyzer gate](systems/analyzer-gate.md)): SS3D0012; the 631 sites in 131 files are grandfathered per file, and the Growth check keeps each file's count from rising. *Converted 2026-12-21:* server-only entry points open with `PeerGuard.RefuseOnClient` (refuses a remote client's spawned copy and logs; a bare `IsServerInitialized` broke 162 EditMode tests and three teardown paths), private methods only server code calls lost the attribute without a guard, and nine methods without callers went.
- **L3 — Parity checks.** The rule-planned PlayMode set (B) includes a remote-client parity check for each system of the 22 fixes (wading, wind, fire rate, stance, inventory): a remote client reads the value the server computed, never its own. Since 2026-12-20 (E-28) L3 also takes E3's second half: presentation `OnChange` handlers found by the sweep recompute from the replicated state they read, with one-shot effects only on a live transition. *Built 2026-12-21:* `mppm:peer-parity` covers gear, stance, fire rate and wading; wind was already `mppm:wind-door-lag`. The sweep found no handler to convert.
- **Tests:** analyzer unit tests for L2; the L3 checks fail on the pre-fix commits they cite.

### Phase M — Content from data and one editor menu

TECH_DEBT §1.44 and §1.5. Behaviour-preserving: the prefabs it produces match today's, checked by a prefab diff.

- **M1 — `ItemDefinition`.** One asset per item beside its prefab: mesh source, base prefab (a real prefab variant), display name, examine key and text, size class, weight, collision material, sounds, map-editor family. It is the only writer of those fields; the prefab keeps the tuned pose, grip and icon. This is C1.
- **M2 — One builder and one registry sync.** `ItemContentBuilder` creates or updates the variant from the definition and never touches undeclared fields, so no "keep on rerun" code is needed. One `ContentRegistrySync` pass updates the Items database, Addressables, `DefaultPrefabObjects`, `MapEditorCatalog`, the examine string table and sounds (the C5 CI job runs it). `ItemSizeWeightTable` and the collision-material map become validators. Per-item recipes are deleted as their items move; truly custom wiring is applied once to the variant and its script deleted (tier C). *Guard landed 2026-12-20* ([analyzer gate](systems/analyzer-gate.md)): the Growth check fails a PR that adds an editor recipe writing an item prefab, or a new item prefab to an existing one.
- **M3 — One menu.** About 16 human-facing items (TECH_DEBT §1.5): Build, "Rebuild All Generated Content", "Run All Content Recipes" (a registry of every domain's batch entry, replacing 13 submenus), a UI preview picker, the pose editor and icon baker, Import DMM, Perf, and the Testing pilots. Dev toggles move to F1; recipes never call each other by menu path. [editor-tooling-tiers](2026-07_editor-tooling-tiers.md) is updated to match: tier B registers on the one registry instead of adding a menu.
- **M4 — One hub recipe.** An idempotent recipe that appends missing hub components and never resets settings replaces the five append recipes, with an EditMode test that the hub carries every hub system.
- **M5 — One tool resolver.** One `ToolKind` resolver replaces the five ways of identifying a held tool, and a data-driven "tool step on target" interaction replaces the bespoke wrench, pry, cut and screw interactions (TECH_DEBT §1.39).
- **Tests:** a prefab-diff test for each migrated item family; the C5 drift job; `scenarios` for the tools in M5.
- **Done when:** adding an item is one definition asset, its model and an optional variant tweak, with no edit to a central file or a new editor script.

### Phase N — One UI design system

TECH_DEBT §1.45. The guard lands first, so the counts only fall; surfaces migrate when touched, then by sweep. The plumbing stays in the November Phase 7 and I3.

- **N1 — Guards.** AssetAudit tests: no `#hex`, `rgb(` or literal `font-size` in USS outside `Tokens/`, and no new `:root` custom-property block outside it, each with per-file counts that only fall; an analyzer rule (beside SS3D0004) on `style.color`, `style.backgroundColor`, border colours, `style.fontSize` and `new Color(` in UI assemblies, grandfathered per file. *Guard landed 2026-12-20* ([analyzer gate](systems/analyzer-gate.md)): SS3D0014 for C# (197 sites in 49 files grandfathered); the USS counts went to the Growth check instead of AssetAudit tests, so the baseline is develop (Decision 3). It counts custom-property definitions outside `Tokens/` rather than `:root` blocks, which no surface uses.
- **N2 — One token sheet.** `ui-tokens.uss` becomes the shell's root sheet; `--ss3d-*` become aliases of `--ui-*` and are retired surface by surface; diegetic tokens stay as a scoped Machine Interface skin derived from `--ui-*`; about six `--ui-type-*` sizes and font classes replace the 43 literal sizes.
- **N3 — One widget kit.** Button (primary, secondary, icon), CloseButton, WindowFrame (header, title, close, drag), Tooltip, Toggle, StatusChip and one drag threshold, in the widgets assembly with MI's generic components (November P7.1). MachineWindow, StoragePanel, the admin inspector and the map editor's popovers move to WindowFrame first.
- **Tests:** the N1 guards; `visual` for each migrated surface.

## Out of scope

Deferred, not dropped. These stay in the [November paydown](2026-11_tech-debt-paydown.md) and TECH_DEBT:

- Map Editor and tile authority: November Phase 5; TECH_DEBT §1.17, §1.18, §1.22.
- The UI consolidation beyond P7.8, P7.2 and Phase N: November Phase 7; TECH_DEBT §1.4, §1.13, §1.29.
- The Map Editor, console and bug-report assembly splits: November P8.2–P8.4, P8.6.
- Addressables (§1.15), condemned UI (§1.8) and the asset taxonomy (§1.14).
- Merge friction in `INDEX.md`, `ROADMAP.md` and the milestone files. They're generated or append-only, and review decision 32 already carries the review across those merges.

## Open questions for the owner

Settled on 2026-12-04: the ratchet slack goes (Decision 3); `pr-smoke` runs automatically on every PR (B1; replaced 2026-12-08 by rule-planned PlayMode); body events keep a closed enum with self-registered handlers (C4, the owner deferred to the agent); the armor/stun difference is probably not intended, and waits for the armor tuning pass (I2).

None. The A1 scope threshold was replaced by review decision 35 (2026-12-04): size never decides, an unrelated feature or artifact blocks at any size, and a coherent change stays one PR at any size.

From the 2026-12-20 re-audit (Decisions 8 and 9, Phases J–N). Each has a recommendation the work follows until the owner says otherwise:

1. **Confirm Decisions 8 and 9** (closing lock-in; order by bugs caused). Recommendation: yes.
2. **Ban `[Server]` and `[Client]` (L2).** About 570 sites convert to explicit guards over several PRs. Recommendation: yes, folder by folder under a ratchet.
3. **`ItemDefinition` scope (M1).** Every item, or items first and machines later. Recommendation: items first; machines keep their recipes until C2 lands.
4. **Reverse A4's "no broad Unity setters" for body and item roots (K4).** Recommendation: yes, scoped as K4 says; the allowlists are short because K1–K3 give each property one owner.
5. **`--ui-*` as the one token family (N2).** Recommendation: yes; Machine Interface keeps its diegetic look as a skin over it.
6. **Editor ID-access bypass off by default (J5).** Recommendation: yes; testers turn it on from F1.

Settled on 2026-12-20 from the Phase E self-grill (owner): SS3D0016 lands with Phase E (E-23); `CellMap<T>` is the next PR after Phase E, not part of it (E-34); E3's OnChange recompute moves to L3 (E-28); runners are cleared, not destroyed, and release builds clear leftovers while CI fails on them (E-11, E-15).

Phase D, from the 2026-12-14 self-grill. The build follows each recommendation until the owner says otherwise:

1. **Keep FishNet's host visibility on (D-16, blocking for step 4 only).** The earlier D3 text turned `UpdateHostVisibility` off and fed an `OutOfHostRange` reason from `OnHostVisibilityUpdated`, but that event only fires while host visibility is on. Recommendation: keep it on, and have SS3D hide only through `RendererHiding`. Touches steps 0 and 4.
2. **Lost animation on a same-tick round trip (D-8).** A hand → back → hand move within one tick shows no grow/shrink on any client. Recommendation: accept it, checked in the hand test. Touches step 1.
3. **No hotfix for the origin pile (D-1).** The owner chose the class fix; the live server keeps the symptom until Phase D's PR ships. Recorded here so it isn't revisited by accident.
