> Implements: infrastructure — an advisory, independent AI review of pull requests for their human reviewers, decided by the owner in a grilling session on 2026-11-17
> Touches systems: docs governance (`.claude/skills/`, `CONTRIBUTING.md`, `.github/PULL_REQUEST_TEMPLATE.md`), CI (`.github/workflows/`, Phase 3 only)
> Status: in-progress

**Progress:** Phase 1 done (the `independent-review` skill). Phase 2 pilot run twice (v1 and the four-dimension v2) on RE-SS3D/SS3D#1529, #1530, #1532 and #1534, and marked by the owner. **Go**, owner, 2026-11-18: the skill is the loop's stage-5 gate (`2026-11_autonomous-dev-loop.md`); Phase 3 CI waits for Playtest 1. EditMode for trusted authors' fork PRs merged separately (RE-SS3D/SS3D#1542, decision 22). Since 2026-11-30 the output is a review comment backed by a local briefing (decision 23). Since 2026-12-01 it sets a required **Independent review** check (decisions 27–29), which a develop-only push keeps (decision 32).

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
2. **A local skill first, CI after Playtest 1.** The skill costs about a day and shows whether the
   idea works. CI wiring waits until Playtest 1 ([milestones](../milestones/INDEX.md)) has shipped
   and the pilot passed.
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
    under one name for every PR: same-repo runs, dispatched fork runs (now also for contributors listed in
    `.github/trusted-contributors`, [project infrastructure](2026-11_project-infrastructure.md) § Keeping the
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

### Phase 3: CI (after Playtest 1 and a "go")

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

## Risks

- **Stale maps produce confident wrong findings.** The skill marks maps with code commits since
  their `Verified` stamp as unverified and drops findings that rest only on such a map. Fixing the
  map through `update-system-docs` is still the cure.
- **A reviewer the team ignores is cost without value.** The go / no-go bar and the feedback tally
  exist to catch that early. Twenty comments with one useful one is a failure, even if the one is good.
- **Prompt injection in the CI phase.** Decision 11's tool limits are the guard. Giving the agent
  "just `gh`" or a shell undoes it.
