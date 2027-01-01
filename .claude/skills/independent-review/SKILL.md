---
name: independent-review
description: "Independent review of a pull request, written as a review comment for its author and human reviewer: a blind read of the code and docs, then the author's claims; rates gameplay fit, architecture, correctness and scope, gives a verdict on every decision the PR makes, and blocks on bugs, authority breaks, work too large to review, stray files and named tech debt. Gameplay inconsistencies are flagged, not blocked. Use when asked for an independent, advisory or second-opinion review of a PR."
---

Produces a **review comment** for the PR: a short, plain-spoken note to its author and human reviewer. It rates the PR on four dimensions with a traffic light, lists what must change before merge, and gives a **verdict** on each decision the PR makes. Behind it sits a local **briefing** with the evidence and the check of the author's claims. It approves nothing and never runs the PR's code. Posting sets the required **Independent review** status on the PR head: red while a confirmed blocker stands, green otherwise. The decisions behind every rule here, and the pilot: [2026-11_independent-review](../../../Documents/architecture/2026-11_independent-review.md).

Three leading words:
- **Blind:** pass 1 forms its own view from the code and the docs before anything shows the author's reasoning.
- **Stand:** the review is the repo's main keeper of standards next to CI, so it judges. Every choice gets a verdict, and every finding lands in a bucket. Its job is to stop bugs and poor architecture: its strictest calls are on correctness, architecture and new tech debt. Gameplay fit points out inconsistencies and never blocks.
- **Lean:** it runs on every PR, so each step reads only what its dimension needs, and small PRs use no sub-agents.

Arguments: a PR number on `SpaceStation3D/SS3D` (required); `--out <dir>` (default `review-out/`, git-ignored); `--allow-self` to override the self-review guard; `--as-of <sha>` and `--head <sha>` for the [regression set](../../../Documents/architecture/2026-11_independent-review.md#regression-set) (see step 1).

## The four dimensions

1. **Gameplay fit.** Does the player-visible behaviour belong in an SS13-based game?
   - Which [vision](../../../Documents/design/vision.md) pillar (§2) does it serve? Does it make something harder to read than the 2D original would (§3)?
   - Does it fit the current milestone focus and the systems it touches?
   - Evidence: the vision, the [expected-content catalog](../../../Documents/milestones/expected-content.md) (/tg/station as the default spec, SS14 for numbers) and the domain's design doc.
   - Design docs are a guide, often incomplete, and any PR may edit them. A deviation from one, behaviour no doc covers, and every design-doc edit in the diff are judged on fit like anything else. An edit that makes the doc describe the code, with no SS13 case for the change, doesn't fit.
   - SS13 precedent from model knowledge alone is labelled "SS13 precedent, unverified".
   - This dimension **highlights; it doesn't block.** SS3D isn't a copy of SS13 and its design docs are thin, so a gameplay finding is a noted item or a question for the owner, never a blocker. Its rating is at most `Concerns`. A gameplay change that is also a defect (a player can't do what the feature promises, a save loses something) is a Correctness finding.
2. **Architecture.** The strict dimension.
   - Lifecycle, dependency boundaries, server authority and ownership, event patterns, duplication, coupling. Standards and smells: `.claude/skills/spec-review/SKILL.md` § 3. Conformance to the plan or effort the PR implements: that skill's Spec brief in § 4.
   - Above all, **new tech debt of a kind the project already names**, the list under [The bar](#the-bar). Sources: the [TECH_DEBT register](../../../Documents/architecture/TECH_DEBT.md), the [composition policy](../../../Documents/architecture/2026-07_agent-first-composition.md), and the touched maps' **Extension points** and **Pitfalls**.
3. **Correctness.**
   - Multiplayer: client-reachable `ServerRpc`s and input handlers that change server state without validation; state late joiners and observers miss, such as RPC-only state or SyncVar initial values.
   - Scene load, despawn and destroy order, hot paths, and each touched map's **Pitfalls**.
   - Old saves and clients: a `Protocol-Bump: yes` commit trailer for wire changes; `PersistenceEnvelope.CurrentSchemaVersion` for save changes.
   - **Tests:** do the tests and CI prove the riskiest changed behaviour? Each gap becomes a test sketch in the cheapest tier that proves it ([testing philosophy](../../../Documents/architecture/2026-11_testing-philosophy.md) § Tiers).
   - **Test cost:** each new PlayMode fixture, MPPM pair or smoke scenario meets testing philosophy rule 4, high-stakes behaviour no cheaper tier proves; one that doesn't is a noted item naming the cheaper tier or the existing fixture it joins. The **PlayMode:** line covers the diff: a networked change declaring none, or leaving out the fixture its change reaches, is a noted item naming the fixture.
4. **Scope and size.**
   - Could this review read the PR properly? On the risk route, how much runtime code went unread (bar item 6)? Are there **stray** files?
   - Is this one **delivery**, or several riding together? A bundle of unrelated work is a noted item with the split it suggests, not a blocker on its own: it blocks only through bar item 6, when it makes the PR too large to read. The deliveries list in step 2 feeds both.
   - Needless complexity, a simpler approach that would do.
   - Any guardrail pushed past or raised: the `SystemsFolderCycleTests` cap, the analyzer suppression counts. Class-size growth is the **Class size** check's to block, settled by a split or a maintainer's `class-size-waived` label: note it if the growth hides a split worth making, never block on it again. Likewise the **Growth** check owns grandfathered-site, item-recipe and interaction-name growth, settled by a fix or a maintainer's `growth-waived` label: don't block on it again.
   - This dimension owns the final sort in step 5.

**Ratings:**
- `Sound`: nothing worth a reviewer's time.
- `Concerns`: noted items only, or blockers that are only suspected.
- `Blocking`: at least one **confirmed** blocker.
- `n/a`: the PR doesn't touch this dimension; say why in three words.

## Verdicts

Every decision the PR makes gets a verdict. A decision is a choice players will notice (a number, a rule, who can do what), or a choice in the code (a new pattern, a new dependency direction), that no design doc, effort or map already settles.

- **Fits:** accepted. Give the reason in a few words, citing a vision §, a catalog row, an architecture rule or SS13 precedent, and name where the author records it: the domain's design doc for gameplay, the system map, effort or plan for code. Recording it is a smaller thing.
- **Doesn't fit:** a finding in its dimension, sorted by [The bar](#the-bar). It says what to do instead.

The comment carries verdicts only: the owner reads them and overrides one when they disagree.

## The bar

Every pass-1 brief carries this section word for word, plus the `AGENTS.md` hard rules as inlined there. A reader that knows the bar files an authority break as a blocker candidate; one that doesn't files it as a note.

### Blockers

Each kind names what makes it **confirmed**. Anything less is **suspected**: a suspected blocker becomes a request to hand-check, with its **Confirm by** step, and doesn't count toward the gate. When reading more code would settle it, read it: suspected is for what only a run, a second client or a map can show.

1. **Server authority or ownership broken.** Confirmed when the call path from the client input to the server state is traced. A value that decides an outcome but is computed on a client from the client's own inputs, instead of on the server and replicated, is one ([networking-session](../../../Documents/architecture/systems/networking-session.md) Extension points; TECH_DEBT §1.42); predicting it from replicated state is not. Confirmed when the client-side computation and the input it reads are quoted.
2. **A milestone gate broken:** something the current milestone's **Done when** depends on, including a **Done when** line of a gate doc the focus names. Confirmed when the gate line and the breaking code are quoted.
3. **An `AGENTS.md` hard rule broken.** Confirmed when the rule and the diff line are quoted. Its **Scope** and **Gameplay** sections don't count here: bundling is judged by item 6 and gameplay fit is never a blocker, so a design-doc deviation or an unrecorded departure from SS13 is a noted item.
4. **A bug.** You can write it as a bug report: "do X, expect Y, get Z", where Y is what the PR promises, a doc states, the game did before, or is plain without a source (a pressurised pump doesn't read "Empty"), and Z is something a player, mapper or admin could notice. Confirmed when the code is traced from X to Z, starting at the input, command or system event that is X: search for the callers up to it, since a method nothing calls is unreachable. It doesn't need a run or a reproduction.
   - **How bad it is doesn't matter.** Rare, brief, cosmetic, self-healing, map-editor-only, in a layout no shipped map has, or a one-line fix: each is still a blocker. Say how bad in the finding, so the author can judge the hurry.
   - A wire or save change without its `Protocol-Bump: yes` trailer or schema bump is one: old clients or saves break.
   - **Not a bug**, so a noted item at most: **unreachable** (no player, mapper, admin command or other system can do X in this build; name what is missing, and ask for code nothing calls to be removed), **old** (develop does the same and the PR doesn't make it worse), **cost** (slower, with no measured hitch or documented budget broken), **choice** (it works as the PR intends, and the finding is that it should intend something else; a limit the PR's description or plan states itself counts as intended when it names this very behaviour, so quote it in the note), **text** (a wrong comment, doc or PR line), **test gap** (no test covers it, and nothing is shown to go wrong).
5. **A test that can't fail** without the change it claims to cover. Confirmed when the reason is traced, such as a test that makes the fixed call itself. That it also guards something else doesn't clear it.
6. **Too large to review.** The PR is on the risk route and the unread runtime code (counted lines in `pr-<n>.unread.md` under `Assets/Scripts/SS3D/`, outside `Editor/`, `Tests/` and `Systems/Testing/`) passes **4,500 lines**, after the readers have taken their full budget (so about 7,500 lines of runtime code with two readers). Code nobody but the human approver reads is where bugs and poor architecture get in, so the review asks for a split it can read. Confirmed by the unread count. Raise **one** blocker that gives the count and proposes the split: along the deliveries from step 2 when there are several, else along the plan's steps or the systems touched. A bundle of unrelated work below this bar is a noted item.
7. **Stray files:** files that belong to no delivery, such as repo-root notes and reports, research or scratch files, Unity reserialization of assets no delivery changes, or generated churn. Confirmed by listing them. One blocker lists them all; the fix is to delete them or move them to their own PR.
8. **New tech debt of a named kind.** Confirmed when the finding quotes the rule (a TECH_DEBT §, a plan phase, the composition policy, a map's Extension points or Pitfalls) and the diff line that breaks it:
   - a second writer of state that has an owner, or that TECH_DEBT §1.40 lists as getting one;
   - a new central list, switch or table that the next feature of the same kind must edit (§1.33). Appending to an existing one is a noted item until its plan phase lands;
   - a copy of a shape the codebase already has (§1.39): both copies quoted, and the existing one could do the new job as it is or with one added parameter. Code that only resembles another (a cache, a registry, a loop over cells) is a noted item;
   - code on the wrong side of an assembly edge §1.24 names, or a new `SS3D.Systems` folder cycle;
   - a partial file or new type whose only purpose is to stay under a size limit (§1.9);
   - a raised guardrail: the `SystemsFolderCycleTests` cap or an analyzer suppression count.

Blockers come in two kinds, and the gate file counts the first apart:
- **Fix required** (items 1, 2, 4 and 5): a broken authority path, a broken milestone gate, a defect, a test that can't fail. These are bugs; only the fix settles them, and the `review-waived` label is refused while one stands. A blocker the author shows is wrong (their reply names why the traced failure can't happen) is checked on the scoped re-run and dropped when the reply holds.
- **Waivable** (items 3, 6, 7 and 8): a hard-rule breach, a PR too large to review, stray files, named tech debt. A fix settles them, or a maintainer's `review-waived` label accepts them (the only way to accept a guardrail raise or deliberate debt).

An answer in the PR's comments settles a noted item, not a blocker.

### Noted and dropped

- **A confirmed finding that matches a bar item is never noted or dropped.** The cap below is for what is left after that.
- **Noted:** the single most consequential remaining finding per dimension, so at most four. Gameplay findings and bundles of unrelated work below item 6 land here. Each ends "not a merge blocker". A judgement with no named rule behind it ("could be cleaner") is noted at most. That keeps re-runs converging.
- **Dropped:** analyzer-enforced style, improvements with no concrete failure, and findings that rest only on an unverified map's claim.
- **Accepted debt stays noted:** a finding that a touched map, effort, plan or TECH_DEBT entry already records as accepted or scheduled debt is a noted item that cites that record, not a blocker. The record has to be on develop at the merge base and name this very debt. A behaviour limit the PR states itself is item 4's **choice** instead.

## 1. Pin the PR

1. Find the remote that points at `SpaceStation3D/SS3D` (`git remote -v`), or use the URL directly. Fetch `develop` and `pull/<n>/head` into local refs (`refs/review/…`). Work with `git diff` and `git show <ref>:<path>`, and leave the working tree and the current branch as they are.
2. Read the PR's metadata **without its body**: title, head and base branch, files, CI check conclusions. Use `gh pr view <n> --repo SpaceStation3D/SS3D --json title,headRefName,baseRefName,files,statusCheckRollup`, or the GitHub MCP `pull_request_read` tool. Without API access, carry on and mark the claims and CI sections "not available".
3. **Self-review guard:** stop and ask for a fresh session when this conversation wrote or edited any of the PR's commits, or the current branch is the PR's head branch. `--allow-self` overrides; say so in the header.

   Run with auto-memory off, since the author's session notes would load into a fresh session and break the blind pass. If memory notes about this PR or its branch are in your context, say so in the header.

   **`--as-of <sha>`** replays a review against develop as it was then. That commit stands in for `develop` in every step: the merge base, map stamps, milestone focus, and the code and docs you read, which come through `git show <sha>:<path>`, not the working tree. That includes `AGENTS.md`: the PR is held to the rules of its own base, so a convention it followed then (a hand-edited protocol number before the trailer rule) is not a finding. The exception is what the run tests: this skill and the registers The bar cites (`TECH_DEBT.md`, the composition policy, the testing philosophy) come from the working tree. Skip CI conclusions, open nightly issues and the re-run check, and review the whole PR. Say "as of `<sha>`" in the header. **`--head <sha>`** reviews that commit of the PR (one its `pull/<n>/head` history contains) in place of the current head.
4. **Size and route.** Count the changed lines of **code a reviewer reads** in the merge-base diff (`git diff --numstat`): C# (runtime, tests, editor), shaders and UI markup (`*.shader`, `*.hlsl`, `*.compute`, `*.uss`, `*.uxml`), and scripts and workflows under `Tools/`, `Testing/` and `.github/`. Leave out, and list under the count with their line totals:
   - Unity serialized files (`*.unity`, `*.prefab`, `*.asset`, `*.mat`, `*.meta`, `*.controller`, `*.anim`) and binaries;
   - vendored code: `Assets/Scripts/External/**`, `Assets/FishNet/**`, `Packages/**`, any folder holding a third-party licence;
   - data and generated files: localization tables, licence and notice texts, `*.json`/`*.csv`/`*.txt` data, `*.svg`, the bibles' HTML/JS/CSS, regenerated indexes;
   - docs: `Documents/**`, `*.md`, `.claude/`. The readers still read the docs the PR touches; docs don't decide the route.

   The left-out files still go through stray files and the hard rules (a vendored package without its README). "Counted lines" means this count everywhere in this skill. Then:
   - up to **300** → **inline route**: you run pass 1 yourself, with no sub-agents;
   - up to **3,000** → **agent route**;
   - over **3,000** → **risk route**: the agent route on a **review set** of the riskiest files. The budget scales with the PR: about **1,500 counted lines per Engineering reader**, one reader per 1,500 lines of runtime code (`Assets/Scripts/SS3D/` outside `Editor/`, `Tests/` and `Systems/Testing/`, plus shaders and UI markup), at most **two**, so at most about 3,000 lines. Take whole files in this order until the next one would pass the budget; files in classes 1–3 join even past it:
     1. client-reachable server state: files that add or change a `ServerRpc`, an input handler that changes server state, or a `SyncVar`/`SyncType`;
     2. wire and save formats: `ProtocolVersion`, `PersistenceEnvelope`, serializers, anything old clients or saves read;
     3. code a touched map's **Pitfalls** name, and code the current milestone's (or its gate docs') **Done when** depends on;
     4. lifecycle and shared state, where a change breaks systems the PR never touches: Unity callbacks (`Awake`, `OnEnable`/`OnDisable`, `OnDestroy`, `Create`/`Dispose`), renderer features and pipeline setup, static fields and caches, event subscriptions, and anything that rebuilds or replaces objects other code holds;
     5. `AGENTS.md` hard-rule areas: `Documents/design/**`, and the plans and maps the PR changes;
     6. the remaining runtime code under `Assets/Scripts/SS3D/`, largest change first.

     Write `pr-<n>.unread.md`: the files outside the set, grouped by system or folder, one line per group on what changed and its counted lines, read from `git diff --stat` and file names only, then the **unread runtime total** that bar item 6 checks. Done when every counted file is in the set or in a group. The comment's Correctness row names the riskiest unread group, with a hand-check request for it.
5. **Re-run.** When `--out` holds `pr-<n>.md` for an older head that is an ancestor of the new one, this is a **scoped re-run**:
   - The diff files, the route and pass 1 cover only the PR's own new changes: `git diff <old head> <new head> -- <files>`, where `<files>` are the paths in the new head's merge-base diff, so code merged in from develop stays out.
   - A re-run is **light**. Up to **1,500** counted lines it takes the inline route, with no sub-agents; above that, step 4's routes apply to the new changes, and Gameplay stays inline.
   - Step 2 builds on the earlier `pr-<n>.sources.md`: add the maps and spec only for systems the new changes reach first, re-check CI on the new head, and keep the rest.
   - The earlier blockers, requests and noted items become **carried findings**. Pass 2 marks each **resolved**, **still open** or **answered** (the author replied in the PR with a reason, or reported a hand-check). A carried noted item that the bar calls a blocker becomes one now: an earlier round's bucket doesn't bind this one.
   - New findings come only from the new commits, so a re-run converges.
   - After a rebase (the old head isn't an ancestor), review the whole PR again.
6. Write two diff files to `--out`, leaving serialized files out of both and listing their paths instead. On the risk route they hold the review set only.
   - `pr-<n>.diff`: everything else.
   - `pr-<n>.gameplay.diff`: player-facing changes only:
     - runtime code under `Assets/Scripts/SS3D/` outside `Editor/` and `Systems/Testing/`, UXML/USS, and `Builds/Game/Data/`;
     - `Documents/design/**`, `Documents/plans/**` and `Documents/milestones/**`, since a plan or a catalog row decides gameplay before any code does;
     - then the changed serialized **values** of prefabs and assets: `git diff -U0` on `*.prefab` and `*.asset`, keeping only `+`/`-` lines of the form `  <field>: <value>`, and dropping `fileID`, `guid`, transform and `m_` engine fields. Content PRs keep their behaviour there (a door's `_autoCloseDelay`, an access fallback).

     Empty means dimension 1 is `n/a` and its agent doesn't run.

## 2. Collect the blind sources

Collect **paths and short facts**; pass 1 does the reading.

- **System maps:** each `Documents/architecture/systems/*.md` whose `> Code paths:` header covers a changed file. Use one grep over the headers, and split file lists on newlines, since asset paths contain spaces.
  - For each map, count develop commits since its `> Verified:` stamp that touch **the files this PR changes** under its code paths: `git log --oneline <sha>..<develop> -- <those files>`.
  - If the stamp isn't on develop (`git merge-base --is-ancestor` fails), use `--since=<stamp date − 1 day>` ([Documents/SKILL.md](../../../Documents/SKILL.md) § Verified stamp).
  - Any commit → **unverified**: check its claims against code before relying on them.
- **Spec:**
  - a plan or effort matching the head branch, title or domain;
  - `Documents/…` paths the PR body links, extracted without reading the prose: `… --jq .body | grep -oE 'Documents/[A-Za-z0-9_./-]+\.md(#[A-Za-z0-9_-]+)?' | sort -u`;
  - the design sections their `Implements:` lines cite, and the domain's `Documents/design/<domain>.md`.
- **Milestone:** `Documents/milestones/INDEX.md` § Current focus, the milestone's **Done when**, and the gate docs it names. A slice's own "done when" line (such as T4 in `playing-together.md`) counts too.
- **Deliveries:** over the **whole** diff, the risk route's unread files included. Group the changed files into deliveries from `git diff --stat`, the file names and the spec, not from the PR body or commit messages.
  - A delivery is a change that could ship, and be reverted, on its own.
  - For each, record its files, counted lines, the systems (maps) it touches, the spec that covers it (plan, effort, milestone slice, or "none"), and whether the main delivery needs it (calls into it, or needs it to compile or pass its tests).
  - The **main delivery** is the one the head branch, title and spec name; when they disagree, the largest.
  - Everything that serves the main delivery belongs to it: refactors it needs, its tests, its doc and map syncs, fixes to code it touches. Several steps of one plan or effort are one delivery too.
  - List files that belong to no delivery as **stray**.
- **CI:** conclusions, the last ~30 lines of a failed log when develop's latest run of that workflow passes (when develop fails it too, say so and skip the log), and open `nightly-failure` / `weekly-failure` / `editmode-nightly-failure` issues. A failure develop already has isn't the PR's.

Write these to `pr-<n>.sources.md`. Done when every changed code file is under a map or listed as unmapped, and every counted file is in exactly one delivery or listed as stray. On the risk route, "changed" means the review set for the maps; the deliveries always cover the whole diff.

## 3. Pass 1 (blind)

Every reader works from the sources file and its diff file, with [The bar](#the-bar) in its brief. Read the docs listed in the sources file and the code the diff touches; go further only to trace a specific finding. Form the view from code and docs (`git diff`, `git show`, not `git log`), since the PR description and commit messages wait for pass 2.

**Inline route:** apply all four dimensions and give both kinds of decision their verdicts yourself, then go to step 4.

**Agent route:** spawn these in parallel. The agent route and the risk route always spawn them; reviewing alone is the inline route only, since one reader that holds every dimension skims. If you can't spawn agents, say so in the header and rate every dimension at most `Concerns`, so the review isn't read as complete. Each brief carries the sources file path, its diff file, its dimensions' text, [Verdicts](#verdicts), [The bar](#the-bar), the finding format, and the line on withheld context.

- **Gameplay** (dimension 1): `pr-<n>.gameplay.diff`, `vision.md` §2–§5, the expected-content rows for the domain, the domain design doc, the milestone gate. Skipped when the gameplay diff is empty. Returns its findings plus the gameplay decisions, each with its verdict.
- **Engineering** (dimensions 2–4): on the risk route, one reader per 1,500-line slice of the review set (step 1.4), each slice whole systems or folders, so a call path stays in one reader; every reader gets the whole deliveries list and the findings format, and you merge their findings in step 5. `pr-<n>.diff`, the deliveries and stray list, the maps and their Extension points and Pitfalls, the spec, the TECH_DEBT sections The bar cites, and `2026-07_agent-first-composition.md` when the diff adds a SubSystem, entity behaviour, UI surface or prefab wiring. Returns its findings, a 2–4 line summary of what the change does written from the code, the tests mapping, and the architectural decisions, each with its verdict.

**Finding format** (every finding, each field no longer than its evidence needs):

```
- [D<1-4>] <title> · <blocker-candidate | note> · <confirmed | suspected>
  Evidence: <path:line on the PR head> — <quote or traced call path>
  Rule: <the bar item, and the doc rule it rests on>
  Impact: <the concrete failure: who sees what, when>
  Confirm by: <test, reproduction or file to check> (suspected only)
  Action: <smallest fix or next step>
  Why a note: <confirmed D3 notes only: which "not a bug" case of bar item 4, and what shows it>
```

A reader reports what a finding **is**; it doesn't weigh whether it is worth holding the PR for. A confirmed bug is a `blocker-candidate` however small.

## 4. Pass 2: the author's claims

Now read the PR body and the commit messages (`git log --format=%B <merge-base>..<head>`).

- **Claims:** list each checkable claim and mark it **confirmed**, **not shown** or **contradicted**, citing the evidence. Claims include behaviour, "handles X", tests run, the **PlayMode**, **Remote client** and **Server and rejoin** lines, "follows design §N" and docs synced. A contradicted claim becomes a finding in its dimension. Open only the files a claim needs: this pass checks claims, it doesn't re-review.
- **Decisions:** match the pass-1 decisions against the PR's **Gameplay decisions** and **Code decisions** sections (older PRs: **Decisions**) and the docs.
  - A decision recorded at the merge base, in a design doc, effort or map, is settled; leave it out. One this PR writes into a doc is still a decision: the doc edit is how it gets recorded, not why it fits.
  - Each remaining one keeps its [verdict](#verdicts), marked "listed in the PR" or "not mentioned in the PR".
  - Keep the three that most change how the game plays or how the code grows.

## 5. Sort (dimension 4's call)

Merge duplicates, then put every finding in one bucket of [The bar](#the-bar): blocker (confirmed or suspected), noted, or dropped. Sort by what the finding says, not by the reader's label: readers tend to file small bugs as notes. Try every confirmed note against bar items 4 and 5, in any dimension, and keep it a note only when you can name its "not a bug" case. Read the code that would settle a suspected finding before you file it. Each dimension's rating follows from what it kept. Done when every finding has a bucket, every confirmed D3 note names its case, and each dimension has a rating with a one-line reason.

## 6. Write the briefing

Write `pr-<n>.md` in `--out`: the evidence record behind the comment, and the home of the feedback checkboxes. Leave out empty sections.

```markdown
## Independent AI review — advisory, not an approval

PR #<n> · head `<sha>` · against develop `<sha>` · focus: <milestone focus, one line> · route: <inline | agents | risk (<read> of <counted> lines)><· self-review override>

**Verdict:** <No likely blockers | N likely blocker(s)> — <one sentence>

| Dimension | Rating | Why |
|---|---|---|
| 1. Gameplay fit | <rating> | <one line> |
| 2. Architecture | <rating> | <one line> |
| 3. Correctness | <rating> | <one line> |
| 4. Scope and size | <rating> | <one line; deliveries and stray files> |

### What this PR does (read from the code)
<2–4 lines>

### Deliveries
- **Main:** <name> · <systems> · <counted lines> · spec: <doc>
- **Extra:** <name> · <systems> · <counted lines> · spec: <doc | none> · <noted | part of the too-large split>
- **Stray:** <paths>

### Decisions in this PR
1. **<the choice>** — <fits | doesn't fit>: <reason, citing vision §, catalog row, rule or SS13 precedent> · <listed in the PR | not mentioned in the PR> · record in: <doc §>

### Since the last review (scoped re-run)
- **[D<n>] <title>** — <resolved | still open | answered: the reply, one line> · head `<old sha>`

### Likely blockers
1. **[D<n>] <title>** — <confirmed | suspected> · bar item <1–8>
   Evidence: `<path:line>` <quote or call path>
   Rule: <the rule it breaks>
   Next step: <confirm-by and/or fix>
   - [ ] valid · [ ] false positive · [ ] accepted debt

### Noted (not merge blockers)
- **[D<n>] <title>** — <one line, evidence> · [ ] valid · [ ] false positive · [ ] accepted debt

### Author's claims
| Claim | Check |
|---|---|

### Tests and CI
- CI: <green | failing: check — cause (already red on develop?) | not available>
- Covered: <behaviour → test>
- Missing: <behaviour → tier, test sketch>

### Not reviewed (risk route)
<the groups from `pr-<n>.unread.md`, one line each>

### Sources
<maps with verified/unverified status · spec · design §§ · catalog rows · unmapped files>
```

## 7. Write the comment

Write `pr-<n>.comment.md` in `--out` from the briefing. It is the main output: show it to the user in full and give both paths. The comment is **feedback**, a reviewer talking to the author in plain words. Evidence blocks, confirmed/suspected labels, checkboxes and the claims table stay in the briefing; a contradicted claim appears only as the finding it became.

- **Opening:** two or three sentences: what the PR gets right, then the overall call ("N things should be settled before merge", or "good to merge from what I read"). On the risk route, start with the scope ("This PR is too large to read whole, so I reviewed the riskiest <read> of <counted> lines"), since the ratings cover only those lines.
- **Table:** one row per dimension, with a light and a few words.
  - `Sound` → 🟢 Looks good · `Concerns` → 🟡 Some concerns · `Blocking` → 🔴 Fix before merge · `n/a` → ⚪ Not touched.
  - 🔴 marks a confirmed blocker only, so the table and the status the gate sets agree.
  - The Scope and size row always counts the deliveries and stray files, and on the risk route the unread runtime lines: "one delivery", "3 deliveries, could split", "one delivery, 4 stray files", "5,200 runtime lines unread: split".
  - Gameplay fit is never 🔴: its worst light is 🟡.
- **Since the last review** (scoped re-run only): one line per carried finding, with resolved ones struck through.
- **Before merge:** the blockers, numbered.
  - Each is a bold one-line claim, then what goes wrong, with one `path:line` and the smallest fix.
  - The too-large blocker gives the unread count and names each proposed PR.
  - A suspected blocker becomes a request ("Could you hand-check …?") that the author answers in the PR.
- **Decisions in this PR:** the accepted decisions, one bullet each: the choice, "fits" and the reason in a few words, and where to record it. A decision that doesn't fit already appears under **Before merge** or **Smaller things**.
- **Smaller things (not blocking):** one line each, six at most: the noted items first, then the most useful dropped ones. A line here that reads as "do X, get the wrong Z" is a bug in the wrong list: go back to step 5.
- **Tests that would help:** the one or two cheapest missing tests, in a sentence.
- **Not reviewed** (risk route only): the unread groups, one short line each, so the human reviewer knows where their read is the only one. When bar item 6 fires, the groups are already under **Before merge** as the proposed split.
- **Footer:** a `<sub>` line saying this is an automated second opinion from a fresh read of the code and docs, that it approves nothing, and that the human reviewer decides. Add a note when CI didn't run.

Skeleton:

```markdown
### Independent review (AI, advisory)

<opening>

| | Rating | In short |
|---|:---:|---|
| Gameplay fit | <light + label> | <few words> |
| Architecture | … | … |
| Correctness | … | … |
| Scope and size | … | <deliveries, stray files> |

**Before merge**

1. **<claim>** <what goes wrong, `path:line`>. <fix or request>

**Decisions in this PR**

- <the choice>: fits, <reason>. Record it in <doc §>.

**Smaller things (not blocking)**

- <one line>

**Tests that would help:** <one sentence>

**Not reviewed:** <risk route only: one line per unread group>

<sub>…</sub>
```

Then write `pr-<n>.gate` in `--out`, three lines:
- `head: <full sha of the reviewed head>`
- `confirmed-blockers: <count>`: the confirmed blockers, carried ones still open included. Suspected blockers don't count.
- `fix-required: <count>`: how many of those are of the fix-required kind (bar items 1, 2, 4 and 5). A waiver is refused while it is above 0.

`post_review.sh` refuses to post a 🔴 with a count of 0, or a count above 0 with no 🔴.

## Posting

Post only when the user says to:
1. Run `Tools/review/post_review.sh <n> <out>` with `GH_TOKEN` set to an installation token of the `ss3d-review` GitHub App and `REVIEW_LOGIN` set to the login the app posts as (`dr-slopmop[bot]`; it follows the app's name).
2. The script refuses a bare `@name`, since GitHub notifies that user; put such names in backticks.
3. It posts the comment as a new one, collapses the earlier rounds as outdated, and sets the **Independent review** status on the reviewed head from `pr-<n>.gate`.

Give the user the comment URL and the status it set. When the PR has moved past the reviewed head, say a re-run is needed before it can merge, with two exceptions where `review-carry-forward.yml` carries the status to the new head:
- the new commits only merge develop;
- they are a small, safe follow-up to a green review.
