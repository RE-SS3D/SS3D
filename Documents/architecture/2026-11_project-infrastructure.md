> Implements: infrastructure — the machines and accounts the project depends on beyond GitHub itself
> Touches systems: networking-session (CI, releases, test servers), rounds-lobby (sandbox and Nuke Ops servers)
> Status: shipped

# Project infrastructure (Nov 2026)

What the project runs outside this repository's code: one line per role, who runs it, and what
stops working without it. Docs elsewhere name the role ("the self-hosted runner"), never a
machine, so this page is the one place to update when hosting changes hands. How each role is
set up lives in the linked doc.

## Roles

| Role | What it does | Run by | Without it |
|---|---|---|---|
| **Self-hosted runner** (labels `self-hosted, linux, x64, unity`; Docker, user systemd) | Nightly EditMode and branch dispatches (EditMode on PRs runs GitHub-hosted), `develop-release.yml` builds with a warm `Library`, the multiplayer smoke set, the weekly graphical pilots. Setup: [2026-07_multiplayer-testing-self-hosted-ci](2026-07_multiplayer-testing-self-hosted-ci.md) § Ops | Maintainer (BroodjeKipcorn) | EditMode and releases still run GitHub-hosted with `runner: github` (cold `Library`, slower). Smoke (`multiplayer-smoke-test.yml`) and `weekly-graphical.yml` do not run at all: both need the runner's host editor and real input. |
| **Nightly release dispatcher** | Dispatches `develop-release.yml` with `tag_suffix=nightly` at 04:00 UTC (which then starts the nightly PlayMode and smoke run), skipping a day that already has one ([2026-07_ci-develop-release-pipeline](2026-07_ci-develop-release-pipeline.md) § Triggers). Runs on the runner host with a GitHub token that can dispatch workflows on this repository | Maintainer | No `develop-nightly` prerelease; run `gh workflow run develop-release.yml --ref develop -f tag_suffix=nightly` by hand. |
| **Project test servers** | The sandbox server ([2026-11_sandbox-server](2026-11_sandbox-server.md)) and the 24/7 Nuke Ops server ([playing-together](../milestones/playing-together.md) T3): Docker containers next to the runner, deployed from release builds outside this repository | Maintainer | No public place to play between playtests; T3 regresses. |
| **Unity license secrets** (`UNITY_LICENSE`, `UNITY_SERIAL`, `UNITY_EMAIL`, `UNITY_PASSWORD`, `unity_tests` environment) | Activate Unity in every CI job that opens the editor. A Unity Personal license (`.ulf` with `LicenseVersion 6.x`) plus the account's email and password, in the `unity_tests` environment | Maintainer (BroodjeKipcorn's Unity account) | Every Unity job fails at activation; the preflight step says which secret is missing. |
| **GitHub Releases on this repository** | Where players' updaters and the in-game release banner look (`SS3D.Utils.ProjectRepository`, [Tools/updater/README.md](../../Tools/updater/README.md)) | Maintainers, via `develop-release.yml` | Players stay on their installed build; the updater reports no newer release. |
| **ss3d.space** | Project website; its download link points at this repository's releases page | Central team | Players find releases through GitHub instead. |
| **Discord** | Community, playtest announcements ([milestones](../milestones/INDEX.md)) | Central team | Playtests have no announcement channel. |

## Keeping the runner safe

The self-hosted runner executes whatever a workflow tells it to, on the maintainer's machine and network.
Our workflows keep PRs from forks off it, but on `pull_request` events GitHub runs the workflow files from
the PR's own branch, so a fork PR could edit those gates away. What stops that is the repository setting
that holds every outside contributor's workflow run until a maintainer approves it. **Before approving a
run on an outside PR, check whether it changes anything under `.github/`.** If it does, read that change
first, or test the PR with a maintainer dispatch (`-f pr=<number>`) instead, which runs the workflow files
from `develop`. Like a PR event, the dispatch tests the PR merged into `develop`, not its bare head, so
an old branch isn't failed for tests `develop` has fixed since; a PR that conflicts with `develop` gets a failed
status asking for a merge instead (#1674, 2026-12-10). The run makes that merge itself from `develop`'s tip with
`.github/actions/merge-pr`, before any PR code is in the workspace: GitHub's cached test merge can lag `develop` by
hours, and a re-run on it tested the old `develop` (#1926, 2026-12-20).

**Trusted authors' fork PRs.** `trusted-pr-editmode.yml` dispatches that same `-f pr=<number>` EditMode run
by itself when a fork PR's author has write access here and the PR comes from the author's own fork. It
trusts no one new: those authors can already push branches here, which run on the runner, and dispatch any
workflow. It runs from `develop` on `pull_request_target`, checks out nothing, and the dispatched run uses
`develop`'s workflow files, so a PR can't edit it away. It used to wait for the PR's own Run Tests run, but
the approval setting below holds that run for every outside contributor, so trusted ones still needed a
maintainer's click (EikoBiko's #1585, 2026-12-02); `pull_request_target` isn't held. Two limits follow from trusting the author: commits
someone else pushed to that fork (its own collaborators) run too, and removing a person's write access here
is what stops it. The same trust plans PlayMode for a ready PR ([playmode_plan.py](../../Tools/ci/playmode_plan.py),
run from a checkout of `develop`) and dispatches `multiplayer-smoke-test.yml -f pr=<number>` with the chosen
fixtures and `smoke: false` (owner, 2026-12-08); an edit to the description's **PlayMode:** line plans again. That run checks out the PR's code without persisting the token
(`persist-credentials: false`, as EditMode does), so PR code can't set its own required statuses. The
multiplayer smoke set still needs a maintainer's dispatch.

**Returning contributors.** An outside contributor with at least one merged PR in this repository gets the same
automatic dispatch without write access (owner, 2026-12-01: approving every run of a regular contributor was the
cost; 2026-12-10: by that rule, not a hand-kept list of names, which `.github/trusted-contributors` was). This
does add trust: their PR code runs on the runner with the Unity license. The bar is that a maintainer has already
read and merged their code once, and only a maintainer can merge, so a PR can't earn it for its own author. A
merged typo fix clears it as well as a feature does, so read a first PR's diff knowing it opens the runner to that
author's later ones. The dispatcher asks GitHub's search API; if that fails, the PR waits. Everyone else still waits for a maintainer and sees pending `EditMode` and `PlayMode` statuses saying so;
the repository setting that holds their workflow runs stays on.

**Stale passes after a guardrail change.** A required status belongs to a commit, so a PR that passed on yesterday's
analyzer stays green after develop tightens it, and merging it breaks develop (#1928 merged a rule; #1929 and #1904
merged green on the old one and needed #1930 and #1932, 2026-12-20). `guardrail-revalidate.yml` runs on every push to
`develop`, from `develop`, and asks [guardrails.py](../../Tools/ci/guardrails.py) which open PRs passed EditMode on a
`develop` that has since changed a compiler guardrail: the analyzer DLL, a ruleset or compiler setting, or an assembly
definition that was deleted, renamed or lost a line (a new one, or one that only gains a reference, breaks no one).
The list is `GUARDRAILS`. Each such pass goes back to pending. A trusted author's PR (the rule above, in
[trusted_author.py](../../Tools/ci/trusted_author.py), which `trusted-pr-editmode.yml` also calls) is re-dispatched
with `-f pr=<number>`, which cancels its older run; anyone else's names the dispatch a maintainer runs. A draft only
goes pending and re-runs when marked ready. A pass names the `develop` it tested ("EditMode passed on develop <sha>"),
and Run Tests posts an error instead of a pass when a guardrail changed while it ran. Branch protection's "require
branches to be up to date" would do the same for every merge, at the cost of a re-run per PR per merge; this re-runs
only when a compiler guardrail moved (8 of 256 develop commits from 2026-12-06 to 12-20: five analyzer rebuilds and
three deleted or added asmdefs and rulesets). Two PRs
merged within the same minute still slip through: nothing has re-run yet. Class size and Growth are not re-measured:
they compare against develop at the PR's last push.

## When hosting changes hands

1. Register a new runner with the same labels and work through the § Ops setup in
   [2026-07_multiplayer-testing-self-hosted-ci](2026-07_multiplayer-testing-self-hosted-ci.md).
2. Move the nightly dispatcher and its token, and redeploy the test servers from the latest release.
3. Update the **Run by** column here. No other doc names the host.

If the repository itself moves, as it did in 2026 ([merge effort](../archive/architecture/2026-11_upstream-merge.md)):

1. Push every `v*` tag to the new repository before its first release. Version numbers come from local tags
   ([2026-10_game-versioning](2026-10_game-versioning.md)); without them the first release numbers itself v0.1.0.
2. Run `python3 Tools/updater/set_project_repo.py <Owner/Name>` with the casing GitHub uses in release URLs,
   because the updaters compare those URLs case-sensitively.
3. Cut one patch release from the old repository with the switched slug, so installed updaters follow the move,
   and push its tag to the new repository too. The new repository's releases then continue from that number.

Renaming the organization or the repository needs steps 2 and 3 as well, with the release cut **before** the rename.
GitHub redirects the old name, but release download URLs carry the new one, so installed updaters refuse them. The
rename from `RE-SS3D` to `SpaceStation3D` on 2026-12-31 skipped this: installs up to v0.28.1 need one manual download.
Afterwards, keep the old organization name registered, without a repository of the same name in it. Whoever holds that
repository name takes over the redirect and what old installs download.

## After the 2026 move

Steps left open when the merge effort was archived (2026-11-16):

- [x] Cut v0.17.2 on this repository.
- [ ] The central team points ss3d.space at this repository's releases page.
- [x] Protect `develop` with the EditMode run as a required check: now with **Independent review** too, tracked in [independent review](2026-11_independent-review.md) Phase 3 (decision 29).
- [x] Give the nightly release dispatcher a token for this repository.
- [ ] Old fork: disable Actions, Issues and Discussions. The scheduled workflows are already off.
- [ ] Decide what happens to the bounties on issues the merge completed (#1464, #1394, #1377, #1373, #1333,
  #1283, #1280, #1258, #1246, #1184).
