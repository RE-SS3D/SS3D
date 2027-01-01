# Contributing to SS3D

SS3D is built **docs-first and agent-assisted**. The recommended way to contribute is with an AI coding
agent: the repository is laid out so an agent can find the right code, follow the project's rules and
check its own work. You stay the author. You choose the work, steer the agent, and own every line you
submit.

New here after working on SS3D before November 2026? Read the [merge guide](Documents/archive/architecture/2026-11_merge-guide.md) first.

## Before you start

- **Questions and ideas** go to [Discussions](https://github.com/SpaceStation3D/SS3D/discussions) or
  [Discord](https://discord.gg/Z3sPhyS). **Bugs** go in [issues](https://github.com/SpaceStation3D/SS3D/issues/new/choose);
  in game, press **F8** to bundle a report with logs and a screenshot.
- **What to work on:** the current focus is in [Documents/milestones/](Documents/milestones/INDEX.md). Say on the
  issue or in Discussions what you're picking up, so two people don't build the same thing.

## Set up

```bash
git clone https://github.com/SpaceStation3D/SS3D.git
cd SS3D
git checkout develop
Tools/merge/setup.sh   # once per clone: lets git merge asset database lists and station maps by itself
```

Open the folder in Unity Hub with editor **`6000.3.28f1`**. The project adds **Scene Switcher** (left) and
**Launcher** and **Network Settings** (right) to Unity's main toolbar; if they're missing, right-click the
toolbar and enable them under **Tools**.

Then set up your agent:

| Agent | Reads | Skills |
|---|---|---|
| [Claude Code](https://claude.com/claude-code) | [CLAUDE.md](CLAUDE.md), which sends it to [AGENTS.md](AGENTS.md) | [.claude/skills/](.claude/skills/README.md) |
| [Cursor](https://cursor.com) | [AGENTS.md](AGENTS.md) | [.cursor/skills/](.cursor/skills/) |
| Any other agent | Point it at [AGENTS.md](AGENTS.md) first | Read a skill's `SKILL.md` when the task calls for it |

`AGENTS.md` is the contract: where to look before searching code, what may and may not be edited, and the
traps that compile and run but misbehave. For rendered UI checks, also set up the Unity MCP bridge in
[Testing/ui/README.md](Testing/ui/README.md).

## How work flows

Every change takes the same loop. The skill column is what to ask your agent for at each step.

| Step | What happens | Skill |
|---|---|---|
| 1. **Design** | Gameplay lives in [Documents/design/](Documents/design/) as WHAT and WHY. They are a guide and often thin: update the doc in the PR that changes the gameplay. The test is whether it fits a game built on Space Station 13 ([vision](Documents/design/vision.md), the [expected-content catalog](Documents/milestones/expected-content.md) with /tg/station as the default). For a new system, stress-test the idea first, and raise it in Discussions. | `grilling` |
| 2. **Plan** | Decide HOW and IN WHAT ORDER: an architecture effort (`Documents/architecture/YYYY-MM_*.md`) for multi-system work, a plan (`Documents/plans/`) for a smaller piece. [Documents/SKILL.md](Documents/SKILL.md) defines both. | `grilling` |
| 3. **Build** | Start from [architecture/INDEX.md](Documents/architecture/INDEX.md) and the system map for your domain, and read its **Pitfalls** first. Write the test before the fix where you can. | `tdd`, `diagnosing-bugs` |
| 4. **Validate** | Run targeted checks: `Testing/ui/validate.sh --steps compile,editmode` plus the steps for what you touched; add `visual` for visual changes. Which tier a test belongs in: [testing philosophy](Documents/architecture/2026-11_testing-philosophy.md). | |
| 5. **Review** | Check the branch against its plan and the project's conventions. Every PR gets an AI review comment before it merges: feedback for you and the human reviewer from a fresh read of your diff and the docs. It never approves anything. It sets the required **Independent review** check, which fails while it has confirmed a blocker, such as a server-authority hole or a bug players will hit. Fix or answer its other points; a re-run checks them. | `spec-review`, `independent-review` |
| 6. **Sync docs** | Update the system maps (with their `Verified` stamp and any new Pitfalls), the INDEX, the plan or effort, and any milestone slice the work advanced. | `update-system-docs` |
| 7. **PR** | Open a PR into `develop` and fill in the template. | |

Step 6 is what keeps the maps true for the next person and the next agent. A PR that changes a system
without syncing its docs goes back for that before review.

The rules agents follow apply to you as well. The ones that cost the most when broken:

- New systems and UI register through code and recipes, not by editing `Boot.unity`, `Game.unity` or mega-prefabs
  such as `Human.prefab` ([agent-first composition](Documents/architecture/2026-07_agent-first-composition.md)).
- New UI is UI Toolkit (UXML/USS); uGUI is not extended.
- Art and icons go where the [art index](Documents/art-asset-index.md) and [icon index](Documents/icon-index.md) say.
  Most source art lives in [SpaceStation3D/SS3D-Art](https://github.com/SpaceStation3D/SS3D-Art); the
  [art guide](https://ss3d.gitbook.io/art-guide/) covers making it.

## What a mergeable PR looks like

- **One delivery**: one feature, fix or refactor, or several steps of one plan or effort, at any size. Refactors,
  tests and doc syncs the change needs belong with it; unrelated work doesn't. Another feature or behaviour change,
  or a separate doc, tool or research artifact, goes in its own PR, however small. A small fix to a bug in a system
  you're already changing may ride along. No stray files either: notes or reports at the repo root, scratch files,
  Unity reserialization of assets you didn't change, generated churn. The **Independent review** check fails on
  bugs and authority breaks, a PR too large for it to read, stray files, and new tech debt of a kind the
  [register](Documents/architecture/TECH_DEBT.md) names, such as a second writer of state that has an owner.
  Unrelated work below that size and gameplay that strays from SS13 are noted, not failed. A `review-waived`
  label can accept the size, the stray files or the debt, but not a bug: that needs the fix
  ([decisions 35 and 39](Documents/architecture/2026-11_independent-review.md#decisions)).
- **Fits an SS13 game, and its design doc says so.** Gameplay the PR decides or changes is written into the domain's design doc in the same PR, with the /tg/ precedent or the reason for departing from it ([decision 36](Documents/architecture/2026-11_independent-review.md#decisions)).
- **Docs synced** (step 6).
- **Validated**: the tests you added or touched have run, after your last rebase. Anything networked is checked
  from a remote client watching it happen, not only the host; the template's **Remote client** line says what it saw.
- **Versioned**: bump `PersistenceEnvelope.CurrentSchemaVersion` when old saves break, and end a commit with a
  `Protocol-Bump: yes` trailer when old clients break (the build counts these, so nobody edits the number); end the commit with a `Version-Bump: minor` trailer when it completes a player-visible feature
  ([game versioning](Documents/architecture/2026-10_game-versioning.md)).
- **Green checks**: `develop` requires the **EditMode** and **Independent review** checks on the PR's latest
  commit, plus a human approval. A push after the review needs a new review; another maintainer can waive one with the
  `review-waived` label, which records who did it. The **Class size** check fails a PR whose merge leaves a type over
  900 lines bigger than it is on `develop`; split the new code out, or a maintainer lets the growth through with the
  `class-size-waived` label. The **Growth** check fails a PR that adds to debt that may only shrink (`[Server]`/`[Client]`, mutable statics, UI style literals, item recipes, interaction names); fix it as its summary
  says, or a maintainer lets it through with the `growth-waived` label. **New static state declares a scope**
  (`[SessionScoped]`, `[RoundScoped]` or `[ProcessScoped("reason")]`, plus a `[SessionReset]` method that clears it;
  [core-subsystems](Documents/architecture/systems/core-subsystems.md)), so it can't leak into the next session or round. The advisory **PlayMode** check counts only failures that `develop`'s last nightly
  doesn't already have, so a test broken on `develop` doesn't block every PR.
- **Merges itself**: turn on auto-merge when you open the PR (`gh pr merge --auto --merge`). It merges once it's approved
  and the required checks pass, whoever is awake by then.
- **Red `develop` is fixed first**: a PR that only changes tests or CI to fix a failure the open `nightly-failure` issue
  lists may be merged by any maintainer, with an admin merge if no approver is around. Anything that also changes game
  code waits for the normal approval.
- **Honest**: name the agent you used. Every line of the PR body is a fact the diff backs; what you didn't check
  goes under **Not checked**. You can explain any line of the diff.

PRs are squash-merged, so the PR title becomes the commit message on `develop`.

**CI on your PR.** The docs and link checks run on every PR. Unity jobs (EditMode, and the multiplayer smoke set
when a PR is labelled `test:multiplayer`) run on PRs from branches of this repository. PRs from forks never
receive the project's Unity license, so their Unity jobs wait for a maintainer, who reads the change and runs
them by hand (`gh workflow run editmodetestrunner.yml -f pr=<number>`). If you have write access here, or have had a PR
merged here before, and you open the PR from your own fork, EditMode is dispatched for you, and PlayMode when the
change needs it. Either way it shows as the `EditMode` status, which waits on a maintainer for everyone else; docs-only PRs pass it
without a run.
Run `validate.sh` locally before you ask.

## Code style

`.editorconfig` (ReSharper/Rider inspections) sets the style: `_camelCase` private fields, `PascalCase` events,
block-scoped namespaces. Match the surrounding code.

## Playing and releases

To play, download the latest [release](https://github.com/SpaceStation3D/SS3D/releases/latest), unzip it and run
`Game\SS3D.exe` (Linux: `./play_ss3d.sh`); the [testers' guide](Builds/TESTERS.md) covers map building and
bug reports. Maintainers publish numbered releases from `develop` with **Develop Release**
([release pipeline](Documents/architecture/2026-07_ci-develop-release-pipeline.md)).

## License

Code is [MIT](Documents/LICENSE-CODE.md); assets are [CC BY-NC-SA 4.0](Documents/LICENSE-ASSETS.md).
By contributing you agree your work is published under the same licenses. Everyone follows the
[code of conduct](Documents/CODE_OF_CONDUCT.md).
