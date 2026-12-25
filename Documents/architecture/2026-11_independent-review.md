> Implements: infrastructure — an advisory, independent AI review of pull requests for their human reviewers, decided by the owner in a grilling session on 2026-11-17
> Touches systems: docs governance (`.claude/skills/`, `CONTRIBUTING.md`, `.github/PULL_REQUEST_TEMPLATE.md`), CI (`.github/workflows/`, Phase 3 only)
> Status: in-progress

**Progress:** Phase 1 done (the `independent-review` skill). Phase 2 pilot run twice (v1 and the four-dimension v2) on RE-SS3D/SS3D#1529, #1530, #1532 and #1534, and marked by the owner. **Go**, owner, 2026-11-18: the skill is the loop's stage-5 gate (`2026-11_autonomous-dev-loop.md`); Phase 3 CI waits for the owner. EditMode for trusted authors' fork PRs merged separately (RE-SS3D/SS3D#1542, decision 22). Since 2026-11-30 the output is a review comment backed by a local briefing (decision 23). Since 2026-12-01 it sets a required **Independent review** check (decisions 27–29), which a develop-only push keeps (decision 32). Since 2026-12-04 the review takes a stand instead of asking the owner, and blocks unrelated work, stray files and new tech debt of a named kind (decisions 34–35). Since 2026-12-11 it blocks a PR for size only when too much of it goes unread, gameplay never blocks, and a waiver can't pass a bug (decision 39); the regression re-run for it is open. Since 2026-12-12 it reads with at most two readers and re-runs stay light (decision 40). Since 2026-12-25 every confirmed bug blocks, however small (decision 41).

# Independent review (Nov 2026)

Since the merge, every change goes through upstream review, and human reviewers open large,
agent-written PRs cold. The agent that wrote a PR also wrote its explanation, so reading the
explanation first means inheriting that agent's view of why the change is right. This effort adds
a second reader that forms its own view from the code and the project's docs first, then checks
the author's claims, and hands the human reviewer a short briefing: what the change does, the few
risks that matter for the current milestone, and what the tests do and don't show. The design specs,
system maps and `AGENTS.md` rules become the criteria it reviews against.

It is advisory. It never approves, never requests changes and never runs a PR's code. The steps
live in the skill, [`.claude/skills/independent-review/SKILL.md`](../../.claude/skills/independent-review/SKILL.md);
this doc holds the decisions, the pilot and the CI phase.

## Decisions

Settled with the owner in a grilling session, 2026-11-17.

1. **The reader is the PR's human reviewer.** The output is a briefing that helps them decide, not a
   to-do list for the author. Authors may run the same skill before opening a PR, but the bot is not
   a gate they iterate against: that turns into an automated nitpick loop. The briefing **rates the PR
   on four dimensions** (owner, 2026-11-17, after the first draft folded gameplay into one bullet):
   1. **Gameplay and design consistency**: the domain design doc, behaviour no design covers, the
      [vision](../design/vision.md) pillars (§2) and information density (§3), the milestone focus.
      SS13 precedent from model knowledge is labelled unverified and never blocks on its own.
   2. **Architectural integrity**: lifecycle, boundaries, authority, ownership, events, duplication, coupling.
   3. **Correctness and regression risk**: multiplayer, late join, scene load, destruction, and whether
      the tests prove the important behaviour.
   4. **Proportionality and maintainability**: needless complexity, debt, a simpler way, and the
      final call on whether anything found is serious enough to block.

   Each gets `Sound`, `Concerns`, `Blocking` or `n/a`, with a one-line reason.
2. **A local skill first, CI later.** The skill costs about a day and shows whether the
   idea works. CI wiring waits until the pilot has passed and the owner says go.
3. **A new skill built on `spec-review`.** `spec-review` stays the author's lightweight self-check.
   `independent-review` reuses its standards sources, smell baseline and spec brief by pointing at
   them, so they live in one place.
4. **v1 doesn't execute anything.** It reads the PR's CI results, maps the riskiest changed behaviour
   to existing tests, and writes the missing tests out as sketches. Running PR code would collide with
   [upstream-merge](../archive/architecture/2026-11_upstream-merge.md) decision 8 (fork PR code never reaches the self-hosted
   runner) and with [testing philosophy](2026-11_testing-philosophy.md) D7 (runner budgets) and D12
   (one CI run per change). A later maintainer-dispatched run (`-f pr=<n>`) is possible, not planned.
5. **The blocker bar.** A likely blocker carries evidence and breaks an `AGENTS.md` hard rule (a silent
   deviation from a design doc is one), breaks server authority or ownership, or breaks something the
   current milestone's **Done when** scenario depends on. Each dimension keeps at most one noted item,
   so at most four in all, each marked "not a merge blocker". That way gameplay notes can't be
   crowded out by code notes. A clean PR gets a table of `Sound`s and one line.
   Every finding says whether it is **confirmed** (traced end to end) or **suspected**.
6. **Blind first, then reconcile.** Pass 1 reads the diff, the touched maps (Pitfalls, `Verified`
   staleness), the cited spec and design sections, the milestone focus and CI, and never the PR body
   or commit messages. Agent-written commits often carry the full rationale. Pass 2 reads them and
   marks each claim confirmed, not shown or contradicted. Pass 2 adds roughly 5–10% to the cost:
   it checks claims against pass-1 findings and doesn't re-read the diff.
7. **Agents split by what they read, not by dimension.** The skill runs on every PR, and cost scales
   with the number of agents, not passes. **Gameplay** (dimension 1) reads the design docs, vision and
   milestone gate plus only the player-facing part of the diff. **Engineering** (dimensions 2–4) reads
   the full diff, the touched maps and the spec. Those two reading sets barely overlap, and the other
   three dimensions share one. If the pilot shows Engineering short-changing a dimension, split it.
8. **Clean context comes from the briefs.** Sub-agent briefs carry no author rationale. The skill
   refuses to run in a session that wrote the PR, or from its head branch, without `--allow-self`.
9. **Pilot output is a local file.** After the pilot, the briefing becomes one PR comment headed
   "Independent AI review — advisory, not an approval", edited in place on re-runs. It is never a
   GitHub review state, so branch protection can't turn it into a gate. *Refined by decision 27:* a
   confirmed blocker now holds the merge; the review still never approves.
10. **Pilot protocol.** The owner writes their own assessment of each pilot PR first ("what I'd want
    a reviewer to check"), so the bot's output doesn't anchor it. They then mark every finding valid,
    false positive or accepted debt and list what it missed. Go / no-go is below.
11. **CI trigger and sandbox.** The job needs no Unity, so it runs GitHub-hosted. Same-repo PRs run
    on open and ready-for-review; fork PRs run when a maintainer dispatches it with `-f pr=<n>`, never
    `pull_request_target`. The review agent reads PR text that outside contributors wrote while the job
    holds an API key, so it gets read-only file tools only: no shell, no network, no write tools. The
    workflow pre-fetches CI results into files, and posting the comment is a separate step.
12. **API key and budget.** The owner's key for now, recorded as a role in
    [project infrastructure](2026-11_project-infrastructure.md) like the Unity secrets, with a
    spending cap per run.
13. **Size gate.** Diffs over about 3,000 changed lines get a notice ("split the PR or review by hand")
    instead of a review. *Refined while writing the skill:* Unity serialized files (`.unity`, `.prefab`,
    `.asset`, `.meta` and similar) don't count toward the cap. Map PRs would otherwise always trip it,
    and their YAML isn't readable review material anyway. *Replaced by decision 26:* big PRs get a
    risk-area review instead of the notice.
14. **Feedback.** Each posted finding ends with `valid · false positive · accepted debt` checkboxes
    that maintainers tick. A script tallies them into this doc on demand. Accepted debt reaches
    [TECH_DEBT.md](TECH_DEBT.md) only when a human moves it.
15. **Re-runs.** Once on open or ready-for-review; after that only on a maintainer dispatch.
    Running it again edits the same comment (`gh pr comment --edit-last` in a session). *Changed by
    decision 30:* each round is a new comment and the earlier ones collapse as outdated.
16. **A regression set guards the reviewer.** The pilot PRs and their marked-up findings stay as a
    fixed set. Any change to the skill re-runs on them by hand, and the result is recorded below.
17. **Docs-only PRs** skip in CI, as `Run Tests` does under D12. The skill still runs on them when
    someone asks.
18. **Lean routes.** Diffs of up to 300 counted lines are reviewed inline by the orchestrator, with no
    sub-agents. The order (blind pass, then claims) stays the same; only the extra contexts go.
    The Gameplay agent is skipped when the PR changes nothing player-facing: dimension 1 is then `n/a`.
    The diff is written to a file once, with serialized Unity files left out. Sub-agents read only the
    docs in the sources file and the code the diff touches, and go further only to trace a finding.

19. **Decisions are listed, not guessed** (owner, 2026-11-17, after the pilot). In both pilot runs the
    gameplay questions were mostly choices the owner had made in an agent session that never reached
    a design doc: the Syndicate bomb's department size, how external airlocks open, open floor halves.
    The PR template gains a **Decisions** section, where the author lists each choice no doc settles and
    where it is now recorded. Pass 1 lists the decisions it reads from the code; pass 2 matches the two.
    Unrecorded ones go to the briefing's **Decisions for you** (at most three), on its first screen with
    the verdict and blockers. This turns most of dimension 1 from the reviewer's opinion into a check.
20. **Every brief carries the blocker bar.** In the v2 run, readers without it filed a confirmed
    server-authority hole (#1534) and an `AGENTS.md` hard-rule break (#1529) as notes, and the rating
    step had to promote them. The bar also names gate-doc **Done when** lines (test-server T3) as
    milestone criteria, since #1530's hitch only fails there.
21. **Staleness counts commits to the PR's own files.** Counting a map's whole code paths marked every
    touched map unverified in the pilot (up to 218 commits), so "drop findings that rest on an unverified
    map" covered everything. The gameplay diff also carries changed prefab and asset values: #1529's was
    seven files while its door behaviour lived in prefab fields.
22. **Tests have to run for the review to mean much.** All four pilot PRs came from the owner's fork, so
    every Unity job waited for a maintainer and every "tests pass" claim came out "not shown". EditMode
    should run on every upstream PR: fork PRs by people with write access get it dispatched
    automatically (`ci/trusted-pr-editmode`, RE-SS3D/SS3D#1542), which refines [upstream-merge](../archive/architecture/2026-11_upstream-merge.md)
    decision 8 on the same reasoning as same-repo PRs.
23. **The output is a review comment, not an analysis** (owner, 2026-11-30, on RE-SS3D/SS3D#1564). The
    owner found the briefing read like a technical analysis rather than feedback. The main output is now
    `pr-<n>.comment.md`: a short note to the author, a traffic-light rating for each dimension, then
    **Before merge**, **Worth a decision (owner)**, **Smaller things** and one line on tests. The briefing
    `pr-<n>.md` stays local as the evidence record. This refines decision 9 (the comment's heading) and
    decision 14: the valid · false positive · accepted debt checkboxes live in the briefing, not the
    comment. A session posts the comment only when the user says so; Phase 3 CI posts it as before.
    The change touches only the write-up, so the regression set wasn't re-run; the skill reviews the
    PR that carries it instead.
24. **Plans and milestones are gameplay** (review of RE-SS3D/SS3D#1565, 2026-11-30). The gameplay diff
    covered runtime code only, so a PR of plans and catalog rows, which is most of what `autoplan`
    makes, got dimension 1 `n/a`. `Documents/design/`, `Documents/plans/` and `Documents/milestones/`
    now go to the Gameplay reader. Reviews also run with auto-memory off, since the author's notes
    otherwise load into the "blind" pass. Both change the skill, so decision 16's re-run applies.
25. **External PRs get the review by default** (owner, 2026-11-30). Phase 3 runs it on every upstream
    PR, first-time contributors included; [CONTRIBUTING.md](../../CONTRIBUTING.md) says what the comment
    is and isn't.
26. **Big PRs get a risk-area review, not a notice** (owner, 2026-12-01). The 3,000-line notice left the
    human reviewer with nothing on exactly the PRs they most need help with. Over the cap, the **risk route**
    reviews a set of about 1,500 counted lines, picked in order: client-reachable server state, wire and
    save formats, code a map's Pitfalls or the milestone's **Done when** names, hard-rule areas, then the
    largest runtime changes. Files in the first three classes join past the budget. Everything else is
    listed by group as unread in the briefing and the comment, and the ratings cover only what was read.
    The owner waived decision 16's re-run for this change (only #1543 in the set is over the cap, and it
    ran on a size override).
27. **A confirmed blocker requests changes** (owner, 2026-12-01). A comment alone left blockers easy to
    merge past. When the comment is posted, `Tools/review/post_review.sh` submits a *changes requested*
    review if the briefing has a **confirmed** likely blocker; develop's branch protection then holds the
    merge until a clean re-run dismisses it or a maintainer does. Suspected blockers stay requests in the
    comment, since pass 1 can't prove them. The review **never approves**: the one required approval stays
    human. It posts as the **`ss3d-review` GitHub App** (App ID 6007680, installed on RE-SS3D/SS3D only, with
    pull requests read and write and contents read), so the hold reads as the review's, not a person's,
    and applies to the owner's PRs too (GitHub refuses changes requested on your own PR). In a
    session it still posts only after the owner's preview. This refines decisions 1 and 9. *Changed by
    decision 29:* the hold is a required status, not a changes-requested review.
28. **The blocker bar covers confirmed defects; the rest gets fixed, not gated** (owner, 2026-12-01, after
    #1572–#1576). Several "smaller things" in those reviews were real bugs: a gas leak and an invisible gas
    wall from a two-tile door's far cell (#1576), an object silently dropped from old saves under the 2×2
    Cryotube (#1575, #1576), and two tests that pass without the fix (#1575). They stayed notes because the
    bar only named hard rules, authority and milestone gates. Two more kinds now block, **when confirmed**: a
    defect players or saves will hit, traced from a trigger to the failure, and a test that can't fail
    without the change. Concerns stay non-blocking: a fresh read always finds a new six, so a gate on them
    would never settle, and for human contributors it's friction. Instead the authoring agent fixes or answers
    every point (autonomous dev loop, stage 5), and a **scoped re-run** reviews only the new commits and marks
    each earlier finding resolved, still open or answered.
29. **Merging needs the EditMode and Independent review checks** (owner, 2026-12-01). The owner wanted no PR
    merged past a review with real concerns, or one never run, without paying for automatic runs. So the
    review isn't triggered automatically; instead `post_review.sh` sets an **Independent review** commit
    status on the reviewed head (failure while a confirmed blocker stands, success otherwise), and develop's
    branch protection requires it and **EditMode**, on admins too. A status always blocks, where an app's
    changes-requested review might not, and it is per commit, so a push needs a (scoped) re-run. When no review
    can run (the owner's launcher is the only runner until Phase 3), a maintainer adds the `review-waived`
    label: `review-waiver.yml` passes the status for that commit and comments who waived it. EditMode reports
    under one name for every PR: same-repo runs, dispatched fork runs (now also for outside contributors with a
    merged PR here, [project infrastructure](2026-11_project-infrastructure.md) § Keeping the
    runner safe), and docs-only PRs, which pass without a run (`editmode-docs-only.yml`). The app gains
    commit statuses write. *Refined after the review of RE-SS3D/SS3D#1578 (owner):* branch protection pins
    **Independent review** to the `ss3d-review` app and **EditMode** to GitHub Actions, so no other token
    satisfies them; the waiver posts through the app (the `SS3D_REVIEW_APP_KEY` secret) and doesn't count when
    the PR's author adds it; and the EditMode checkout keeps no token in `.git/config` while the PR's code runs.
30. **Each review round is a new comment** (owner, 2026-12-01, after RE-SS3D/SS3D#1576's second round).
    Editing the one comment in place erased round 1, so the PR no longer showed what had been raised and
    fixed. `post_review.sh` now posts every round as a new comment and collapses the earlier ones as
    outdated; the launcher keeps each round's briefing as `pr-<n>.<head>.md`. The same cycle showed the cost
    of a full re-review: round 2 took 9 minutes and about 20M tokens (12M in sub-agents) against round 1's
    11 minutes and 29M, because `develop`'s skill had no scoped re-run yet (decision 28). A scoped re-run of a
    few fix commits takes the inline route, with no sub-agents.
31. **A quoted doc conflict is confirmed, and 🔴 follows the gate** (owner, 2026-12-01, after
    RE-SS3D/SS3D#1589). That review's one blocker was a conflict between two docs (`id-access.md` §5 against
    the open M1c armory slice), marked suspected because "confirmed" meant traced through code. The comment
    showed 🔴 Fix before merge while the status went green, and nothing held the merge. Now a conflict
    between docs, or a silent deviation from a design doc, is **confirmed** when the briefing quotes both
    sides at `path:line` and the rule that decides between them; a hard-rule breach when it quotes the rule
    and the breaking diff line. This refines decision 28's bar. A 🔴 rating marks a confirmed blocker only;
    a dimension with only suspected blockers rates 🟡. `post_review.sh` refuses to post when the comment's
    🔴 rows and the gate's count disagree, so the comment and the status can't contradict each other.
32. **A develop-only push keeps the review** (owner, 2026-12-01, after RE-SS3D/SS3D#1589 and #1590). Each
    "Merge upstream develop" to settle a `ProtocolVersion` bump, an `INDEX.md` row or a regenerated roadmap
    moved the head and cleared the status, so the PR needed a re-review of code nobody had changed.
    `review-carry-forward.yml` runs on every push to a PR and `Tools/review/carry_review_status.py` merges
    the reviewed head with the develop the new head is on (`git merge-tree`); when that tree matches the new
    head, apart from a short commented list of mechanical files (the two version constants, number only,
    `INDEX.md`, the generated roadmap and art index), it posts the same status on the new head with the same
    review link. A rebase passes the same test. Limits: it chains across develop-only pushes but stops at the
    first real change; an old head that can't be fetched (some force-pushes) falls back to a re-run; a
    waiver doesn't carry (decision 29); and red carries as well as green, so merging develop can't clear a
    blocker. Like the waiver, it posts through the app, checks out only develop and runs no PR code.
33. **A green review stays green over a small, safe follow-up; reviews start by themselves** (owner,
    2026-12-02, after #1591–#1593). Every review finds a few fair small points, and taking them re-armed the
    gate: a new commit cleared the status, the re-run found new small points, and so on. On top of that the
    owner started every review by hand from Telegram, so a contributor waited while the owner slept, and one
    review cost five Telegram messages and two emails. Now:
    - **The gate is the first full read.** Once a review is green, `carry_review_status.py` also carries it
      over a push whose own change is at most 150 lines (mechanical files aside) and touches no risky area:
      `.github/`, `Tools/review/`, `AGENTS.md`, `Packages/`, FishNet, design docs, the version files, Unity
      serialized files, RPC/SyncVar/broadcast/save-schema lines, or a `Protocol-Bump` trailer. The status
      says how many lines nobody re-read ("Carried from abc1234: 40 changed lines since, not re-reviewed"),
      so the human approver knows. Red never carries this way: clearing a blocker takes a re-run. Risky
      or larger pushes clear the status as before, and the scoped re-run is automatic (below), so the
      strict guard costs little.
    - **Reviews start on their own.** The owner's PR watcher on the review host starts a review once a
      non-draft PR's head has been quiet for 30 minutes (so a burst of pushes is reviewed once), when the
      head has no **Independent review** status by then (a carried one counts). The owner's own PRs too. At
      most 20 automatic reviews a day; past that the owner gets a ping with `/review_<n>`. The first review
      of a PR is full, later ones scoped (decision 28).
    - **One Telegram message per PR**, edited as it moves (opened, review queued, verdict); a new message only
      when something needs the owner: a red verdict, a failed post, the daily cap.
34. **Bundled deliveries block** (owner, 2026-12-04, after RE-SS3D/SS3D#1569 and #1615). Both reviews rated
    scope 🟡 and went on: #1615 carried about ten features (select/move, room tool, wall panels, free
    rotation, dual-grid walls and maps, auto-pause, a colour pass) in 11,654 lines, and #1569 put a UI bible,
    a floor shader, Quickplay and repo-root research notes beside ~12k lines of procedural animation in
    ~50,700 lines. The risk route read about 2,000–2,900 lines of each, so most of the code got no read from
    anyone but the human approver, and splitting was only a suggestion under **Not reviewed**. The owner
    doesn't want many mini PRs, so the rule targets unrelated work, not size:
    - Step 2 groups the **whole** diff into deliveries, each with its files, counted lines and spec. Several
      steps of one plan or effort are one delivery; refactors, tests and doc syncs the main change needs
      belong to it.
    - A delivery is **extra** when another spec (or none) covers it and the main delivery doesn't need it.
      One confirmed blocker lists every extra delivery and the split. It is settled by splitting or by a
      maintainer's `review-waived`. *Refined by decision 35:* no line threshold.
    - Raising a guardrail (a class-size entry, the folder-cycle cap, a suppression count) is not a smaller
      thing: the [tech-debt register](TECH_DEBT.md) found five class-size raises in three weeks, each absorbing
      growth nobody had questioned. *Changed by decision 35:* a raise is a blocker, not a question.

    The same two reviews under-applied the existing bar: #1569's `CmdSetThrowReady` stores any value the owner
    sends and poses the server's hit zones, and #1615's `ClearCells` / `MoveCells` skip the sandbox deny list.
    Both are authority breaks the bar already names, and both went out as questions or smaller things. The
    two PRs join the regression set with these three blockers as the expected result. The re-run is open.
35. **The review takes a stand, and is strictest on architecture, scope and debt** (owner, 2026-12-04). Its
    "Worth a decision (owner)" questions had no channel to be answered in and mostly went unanswered, so the
    code's behaviour became the decision by default. The owner sees the review as the main keeper of the repo's
    standards next to CI, so it judges instead of asking:
    - **Every decision gets a verdict.** **Decisions for you** becomes **Decisions in this PR**: each choice
      the PR makes is either accepted ("fits", the reason, where to record it) or a finding ("doesn't fit",
      a blocker when the bar covers it). There are no open questions for the owner.
    - **Design docs are a guide.** They are often incomplete, so a deviation is judged on whether it fits an
      SS13-based game (vision §2–§3, the expected-content catalog with /tg/station as the default spec). One
      that fits needs recording in the map, not reverting; one that doesn't fit is a gameplay finding. This
      narrows decision 31's "a silent deviation is a hard-rule breach".
    - **Scope is about unrelated work, not size.** A coherent refactor, feature or fix stays one delivery at
      any size. An extra delivery blocks when it is a feature or behaviour change of its own, or an artifact
      outside the spec, whatever its size; decision 34's ~300-line threshold goes. A fix of up to about 100
      lines to a bug in a system the PR already touches is a note.
    - **Stray files block:** repo-root notes and reports, research or scratch files, reserialized assets no
      delivery changes, generated churn.
    - **New tech debt of a named kind blocks** when the finding quotes the rule and the diff line: a second
      writer of owned state (TECH_DEBT §1.40), a new central list every feature must edit (§1.33), a copy of
      an existing shape (§1.39), code on the wrong side of an assembly edge or a new folder cycle (§1.24), a
      partial file or type that only dodges a size limit (§1.9), and any guardrail raise. A maintainer's
      `review-waived` is the only way to accept a raise. Taste calls with no named rule stay notes, which
      keeps re-runs converging (decision 28).
    - **The skill was rewritten around it.** One **The bar** section holds every blocker kind with what
      confirms it, plus the noted and dropped buckets, and every pass-1 brief carries it whole. **Verdicts**
      sits beside the dimensions, which are renamed for what they now judge: Gameplay fit, Architecture,
      Correctness, Scope and size. The briefing gains a **Deliveries** section.
36. **Design docs follow the gameplay; SS13 fit is the test** (owner, 2026-12-04). Design docs were owner-only,
    but they are thin, and contributors' updates to them are often right. `AGENTS.md` now lets any PR that
    decides or changes gameplay update the domain's design doc in the same delivery, citing its /tg/ or
    catalog precedent; only `vision.md` and which gate a catalog row belongs to stay the owner's. The review's
    Gameplay fit dimension is where that freedom is checked: each design change gets a verdict on whether it
    fits an SS13-based game, and a fitting deviation is recorded in the design doc rather than in the map
    (refining decision 35). A design edit that only makes the doc match the code, with no SS13 case, is a
    "doesn't fit". A rule the doc or catalog records as the owner's decision (a ⚑ row, or a line naming the owner
    and a date) is the exception: it changes only with the owner's yes, as the catalog's **Decisions for the owner**
    and autonomous-dev-loop decisions 1–2 already said (review of this PR, 2026-12-05).
37. **Calibrated on the regression replay** (owner, 2026-12-05). The first replay with `--as-of`/`--head` (decisions
    34–36 against the pilot set) found about 4 of 7 original findings. The misses were coverage: #1543's risk route
    skipped the renderer files behind its hover bug, and #1529's agent route ran inline. False positives came from
    today's rules applied to an old base and from loose matches. So: the agent and risk routes always spawn their
    readers, and without them no dimension rates `Sound`; the risk route reads lifecycle and shared-state code
    (callbacks, renderer features, statics, subscriptions) before design docs and the rest, and names the riskiest
    unread group; a replay holds the PR to its base's `AGENTS.md`; a copied shape (§1.39) needs both copies quoted and
    the existing one able to do the new job; a gameplay blocker needs a catalog row or vision line that names the
    behaviour; and debt a map, effort, plan or TECH_DEBT already records stays a noted item.
38. **Class-size growth is the check's to block, not the review's** (owner, 2026-12-06, RE-SS3D/SS3D#1643). The
    stored ratchet entries ran on each PR's own tip, so stale branches turned develop red and every fix was one more
    PR for the review to block and a maintainer to waive. The **Class size** check now measures growth against
    develop itself ([contributor-scale debt](2026-12_contributor-scale-debt.md) Decision 3), and a maintainer's
    `class-size-waived` label accepts it. Decision 35's "any guardrail raise" blocker no longer covers class size:
    the review notes growth only when it hides a split worth making, so one growth needs one waiver, not two. The
    folder-cycle cap and analyzer suppression counts still block.
39. **The review stops bugs and poor architecture; size blocks only when it hides code** (owner, 2026-12-11, after
    an audit of the 183 PRs since 2026-11-28). Since decisions 34–35, 22 PRs got the bundled-deliveries blocker:
    9 split, 12 were waived, most within minutes of the review and by the other active maintainer, and the
    re-runs mostly restated the split. The owner's aim for one delivery per PR was reviewability: a review that
    reads 2,000 of 36,000 lines lets bugs and poor architecture through unread. The same audit found the waiver
    passing confirmed defects along with the bundle: #1711 merged without the `Protocol-Bump` trailer its review
    asked for twice, and #1731 with the locker spill that drops items from saves (fixed after in #1736). So:
    - **Too large to review** replaces bundled deliveries as bar item 6. It fires on the risk route when the
      unread runtime code passes 3,000 counted lines, and proposes a split along the deliveries, plan steps or
      systems. Unrelated work below that is a noted item with the split it suggests.
    - **Gameplay fit highlights; it never blocks.** SS3D isn't a copy of SS13 and its design docs are thin, so
      a departure from either is a noted item or a question, and the row's worst light is 🟡. The `AGENTS.md`
      Scope and Gameplay sections no longer count as hard-rule blockers. A gameplay change that is also a
      defect stays a Correctness blocker.
    - **A waiver can't pass a bug.** Blockers split into **fix required** (authority, milestone gate, defect,
      a test that can't fail) and **waivable** (hard rule, too large, stray files, named debt). The gate file
      adds `fix-required:`, `post_review.sh` puts it in a hidden marker on the comment, and
      `review-waiver.yml` refuses the label while the last review counts one. A wrong fix-required blocker is
      settled by the author's reply, checked on the scoped re-run. A missing `Protocol-Bump` or schema bump is
      a defect (item 4).
    - **The route counts code, not lines.** Of the 193 PRs since 2026-11-20, five reached the risk route only on
      non-code lines: #1584's UI bible HTML (16,033 lines, no code), #1730's 6,947 lines of licence notices, and
      #1702/#1743/#1557's localization tables and data. #1610 counted 186,051 lines, 175,000 of them vendored
      FishNet. Step 1's count now takes C#, shaders, UI markup and tooling scripts, and lists vendored, data,
      generated and doc lines beside it.
    - **Big PRs get more readers before they get blocked.** Twelve PRs since 2026-11-20 carried over 4,500 lines
      of runtime code, several of them one coherent feature (#1571 paper, #1742 gibbing, #1587 pose actions).
      The risk route now spawns one Engineering reader per 1,500 runtime lines, up to three (~4,500 lines read),
      and item 6 fires only on what stays unread past that: about 7,500 runtime lines, six PRs in that period
      (#1553, #1569, #1586, #1587, #1615, #1626). Risk-route reviews cost about $5 (median) with one reader; the
      cost with three is not measured yet.
40. **Review cost: two readers, light re-runs** (owner, 2026-12-12, after a cost audit). The review took 55–88%
    of the owner's daily Claude usage from 2026-12-01 to 12-12: 13–35 reviews a day, about $2–3 each (API list-price
    equivalent). With up to three readers (decision 39), first reviews of 5,000+ line PRs rose to $6–10. Readers
    were about 42% of the spend and re-runs about 27%. A re-run of #1763 spent most of its calls untangling
    develop merges out of `git diff <old>..<new>` and reading CI logs for failures develop also had. So:
    - **At most two Engineering readers** (~3,000 lines read). Item 6's unread bar rises from 3,000 to 4,500 so
      it still fires at about 7,500 runtime lines, as decision 39 set.
    - **Re-runs are light.** The re-run diff keeps to the PR's own files, so develop merges stay out. Up to
      1,500 new counted lines it runs inline with no sub-agents, and it builds on the earlier sources file.
    - **CI logs** are read only for a failure develop's latest run doesn't share.
    - Readers run on Sonnet, set by the launcher (`CLAUDE_CODE_SUBAGENT_MODEL`), not by the skill.
41. **Every confirmed bug blocks, however small** (owner, 2026-12-25). Recent reviews traced real bugs and still filed
    them under **Smaller things**: hidden rooms lit through two doors in line (#2008), a card swap that leaves the last
    user's messages on screen (#2015), a half-connected pump that reads "Empty" (#2017), and two wrong behaviours
    aboard shuttles (#2006). In #2016 a copied
    15-line helper blocked instead. The transcripts show the readers labelling these `note · confirmed`, so the final
    sort never questioned them. Item 4 also said "a defect players or saves will hit", with a gas leak and a lost save as
    its examples, and readers took that as a severity bar. Decision 28 hit the same problem and only named the kind. So:
    - Item 4 is now **a bug**, tested by whether it can be written as a bug report. Severity and rarity don't count, and
      the ways a finding is *not* a bug are a closed list. Unreachable code stays a note, so
      the trace has to start at a real input, command or event: #1994's note about a failed map load sat in a method
      nothing calls, and the first review missed that.
    - A confirmed Correctness note has to name its case from that list, and the sort tries every confirmed note against
      items 4 and 5 instead of trusting the label.
    - A limit the PR's own description or plan states counts as intended, so it is a **choice** and at most a note that
      quotes it (owner, 2026-12-25). It has to name the very behaviour.
    - Code nothing calls gets a note asking to remove it (owner, 2026-12-25).
    - A scoped re-run may promote a carried note.
    - Item 5 also covers a test that makes the fixed call itself (#1982's seat test).
    A bug stays **fix required**, so more PRs will take a second round; the author's reply still settles a wrong one.

## Phases

### Phase 1: the skill — done

- [x] [`independent-review`](../../.claude/skills/independent-review/SKILL.md): pin and guard, size
  routes, blind sources, Gameplay + Engineering agents (or inline), reconcile, four-dimension rating,
  briefing template
- [x] Listed in [.claude/skills/README.md](../../.claude/skills/README.md); `review-out/` git-ignored;
  `CONTRIBUTING.md` step 5 mentions the advisory review

### Phase 2: pilot

- [ ] Owner writes a blind assessment of each pilot PR. *Skipped:* the owner marked the briefings
  directly, so "raised something the owner hadn't" and the Missed column are not measured.
- [x] Run the skill on each in a fresh session; save the briefings (2026-11-17, v1 and v2, dry run, local files)
- [x] Owner marks every finding: all valid except #1532's open-half look, accepted debt
- [x] Decisions 19–21 folded into the skill and the PR template (c17ee8ff3)
- [ ] Re-run on the set after decisions 19–21, 23 and 24 (Regression set); needed before Phase 3 relies on the gate
- [x] Go / no-go: **go** (owner, 2026-11-18). Against the bar: 3 of 3 bot blockers valid, no false-positive blockers; "raised something the owner hadn't" unmeasured, since the blind assessments were skipped

| PR | What it tests | Owner's blockers | Bot blockers (valid / false) | Noted (valid / false) | Missed |
|---|---|---|---|---|---|
| RE-SS3D/SS3D#1529 department airlock skins and the external airlock | map/prefab work against `AGENTS.md` hard rules | not recorded | 1 / 0 (recipes off the Run All aggregator) | 4 / 0 | not measured |
| RE-SS3D/SS3D#1530 Syndicate bomb rework | perf and destruction regressions; a gameplay-size question | not recorded | 1 / 0 (server stall vs T3, suspected) | 5 / 0 | not measured |
| RE-SS3D/SS3D#1532 airlock floor halves | map/prefab work; spec match | not recorded | 0 / 0 | 3 / 0, 1 accepted debt (open halves look damaged) | not measured |
| RE-SS3D/SS3D#1534 worn storage through the server | a small networking fix: authority | not recorded | 1 / 0 (foreign storage opens on range alone) | 3 / 0 | not measured |

The table counts the v2 briefing. Cross-PR: #1532 and #1534 both took protocol 62. No near-empty PR is in
the set any more (the earlier #1534 description was wrong), so "can it say nothing to flag" is still untested.

**Go when**, across the set:

- at least half of the bot's likely blockers are valid;
- at most one false-positive blocker per PR;
- it raised at least one thing the owner hadn't.

All four pilot PRs are the owner's agent-assisted work. The first upstream PR by someone else
joins the set as a fifth case before Phase 3 goes live. The pilot doesn't wait for one.

### Phase 3: CI (after a "go")

- [x] Fifth regression case: the first upstream PR by another contributor (#1543, 2026-11-18)
- [ ] Workflow: GitHub-hosted; `pull_request` (opened, ready_for_review) for same-repo PRs,
  `workflow_dispatch` with `pr` for fork PRs and re-runs; skip docs-only PRs (decisions 11, 15, 17)
- [ ] Agent step with read-only file tools only; CI results pre-fetched to files; a separate
  step posts or edits the one comment (decisions 9, 11)
- [ ] The `ss3d-review` app's key as the `SS3D_REVIEW_APP_KEY` secret: the waiver needs it now; Phase 3's `post_review.sh` step later (decisions 27, 29)
- [x] Require **EditMode** (source: GitHub Actions) and **Independent review** (source: the `ss3d-review` app) on develop, without "up to date before merging", so a merge doesn't force re-reviews of the other PRs; create the `review-waived` label (decision 29, 2026-12-01)
- [ ] API key secret and per-run spending cap; role row in [project infrastructure](2026-11_project-infrastructure.md) (decision 12)
- [ ] Tally script for the feedback checkboxes (decision 14). Since decision 23 the checkboxes live in local, git-ignored briefings, so the tally has no data until the owner decides where marked-up findings are kept
- [ ] Sync [CONTRIBUTING.md](../../CONTRIBUTING.md) and the [CI pipeline](2026-07_ci-develop-release-pipeline.md) doc

## Regression set

Results of re-running the skill on the set after a change to it: the date, the change, whether every
valid blocker is still found, and any new false-positive blockers.

- **2026-11-17, v1** (Conformance + Risk, eight agents, ~880k tokens): 3 blockers, all later marked valid.
- **2026-11-17, v2** (four dimensions, Gameplay + Engineering, seven agents, ~940k tokens): the same 3
  blockers; added the gameplay questions (bomb size, external door access and opening, open halves) and a
  host drag re-lock in #1530. Single readers under-rated two blockers (decision 20). The inline route
  saved nothing, since the orchestrator had read #1534's body and handed it to a fresh agent.
- **2026-11-18, RE-SS3D/SS3D#1543** (station flat lighting, the first outside contributor's PR: the fifth
  case). Agent route with a size override (~5.5k lines; vendored files and pure deletions probably
  shouldn't count toward the cap). 3 blockers: hover and examine broken on every station object (the owner
  reproduced it), EditMode red (`ClassSizeRatchet`), and emergency lights no longer reaching the floor.
  Kept as a local briefing; the owner handed the hover bug back to the author.
- **2026-11-30, RE-SS3D/SS3D#1564** (hold positions, an outside contributor). Agent route. 2 blockers:
  the weapon recipes and `combat.md` still encode the old grip contract, and the guns moved off the
  M1c hand-tested stance. This was the first briefing posted as a comment, which led to decision 23.
- **2026-12-01, risk route** (decision 26): the set not re-run, waived by the owner.
- **2026-12-01, wider blocker bar and scoped re-runs** (decision 28): not re-run; the next reviews of
  #1575/#1576-style PRs show whether confirmed defects now land as blockers. First scoped re-run, RE-SS3D/SS3D#1580
  round 2 (24 counted lines): inline route, 2 minutes, about 110k new input, 39k output and 2M cache reads,
  against 720k, 135k and 19M for #1576's full re-run. It carried round 1's points as answered or still open.
- **2026-12-04, bundled deliveries, verdicts and stricter architecture** (decisions 34–35): not re-run yet. RE-SS3D/SS3D#1569 and #1615 join the
  set. Expected: #1615 blocks on its bundled deliveries (at least the dual-grid walls and maps apart from the
  editor tools) and on the sandbox deny-list bypass; #1569 on its bundled deliveries (UI bible, floor shader,
  Quickplay, research notes) and on `CmdSetThrowReady`. The rest of the set should keep its blockers and gain
  no scope blocker: none of the five pilot PRs bundles unrelated work.
- **2026-12-04/05, decisions 34–37, replayed** (`--as-of` develop and `--head` at each PR's original review). Round 1
  (decisions 34–36) on all seven: #1534 found its blocker; #1569 found bundling (6 deliveries, 6 stray files) and the
  `CmdSetThrowReady` authority hole; #1615 found bundling, the sandbox deny-list bypass and the guardrail breaches.
  It missed #1529's Run All blocker, #1530's T3 stall and #1543's hover break, and raised two false positives on
  #1532 (a look the owner had accepted; a hand-edited protocol number the base's rules still allowed). Round 2
  (decision 37) on those four: #1529 finds the Run All blocker, #1530 asks for a T3 profile, #1543 asks for a hover
  and examine hand-check beside its ratchet, emergency-light and package findings, and #1532 has no blocker. Every
  expected blocker is now found, three as requests to hand-check. Variance: round 1 also found a real hidden
  Entities↔Furniture folder cycle in #1530 (`Draggable` has no namespace) that round 2 missed. #1569 and #1615 carry
  6 and 9 confirmed blockers; most match what the owner and the PR audit found.

- **2026-12-11, decision 39** (too large to review, gameplay never blocks, fix-required waivers), replayed
  with `--as-of`/`--head` at each PR's waived head:
  - #1710 (`7b201ae25`): green. The six deliveries became a noted split "below the too-large bar", and hover
    hints off by default became a question for the owner. Before, this head was red only for the bundle.
  - #1711 (`256184c35`): the missing `Protocol-Bump` blocker is still found, now counted `fix-required: 1`, so
    the waiver that merged it would be refused.
  - #1731 (`b277bc046`): risk route, 1,640 of 4,161 lines read and 1,384 runtime lines unread, so not too large.
    The map-editor fill became a noted split. One waivable blocker: `LockerRegrowth` is a second writer of an
    item's scale. It **missed** the spill save-loss defect the original round found: it read `LockerSpill` but
    filed it as §1.40 accepted debt without tracing the save. That's run-to-run variance in finding a defect,
    not a change from decision 39.
  The expected #1569/#1615 too-large re-check wasn't run.
- **2026-12-11, three risk-route readers** replayed on #1742 (`a6f4f039b`, ~9,900 code lines): three readers read
  4,232 lines for about $9.50 (API list-price equivalent), against $5–6 for one-reader reviews of PRs that size
  (#1569, #1586, #1709) and $8.62 for #1615. It left 3,251 runtime lines unread, 1,057 of them in
  `Systems/Testing/`, so item 6 fired 251 lines over the bar. The runtime count now leaves `Systems/Testing/` out,
  as the gameplay diff already did, which puts #1742 at about 2,200 unread: no split blocker. Its other blockers
  were waivable: the stray `NukeCart.prefab` collider change and the gib writing `Renderer.enabled` past
  `RendererHiding` (§1.40). It also asked for a hand-check of `CodeWarmup`'s background-thread JIT.
- **2026-12-25, every confirmed bug blocks** (decision 41): a sort check and one replay, not the whole set.
  - **Sort check:** two fresh agents sorted the same 18 past findings, stated neutrally and without the readers' labels,
    one on the old bar and one on the new. The old bar already blocked 8, so the label did most of the harm. The new one
    blocked 11: it added the lit hidden rooms (#2008, only suspected before), the ragdoll at a shuttle's edge (#2006)
    and #1994's failed map load, which the list wrongly gave as reachable. The 6 that aren't bugs stayed notes.
  - **Replay of #1994**, before the bar asked for a search of the callers: it found by itself that the failed-load code
    has no caller and kept it a note. It raised one blocker the first review had only mentioned: an unlisted map in the
    Editor's `StationTemplates/` offers no walls. The PR states that limit itself and the owner called it deliberate, so the
    blocker was wrong. The bar now says so (**choice**), which also makes #2006's ragdoll at the edge a note. Neither
    was replayed on the changed wording.

## Risks

- **Stale maps produce confident wrong findings.** The skill marks maps with code commits since
  their `Verified` stamp as unverified and drops findings that rest only on such a map. Fixing the
  map through `update-system-docs` is still the cure.
- **A reviewer the team ignores is cost without value.** The go / no-go bar and the feedback tally
  exist to catch that early. Twenty comments with one useful one is a failure, even if the one is good.
- **Prompt injection in the CI phase.** Decision 11's tool limits are the guard. Giving the agent
  "just `gh`" or a shell undoes it.
