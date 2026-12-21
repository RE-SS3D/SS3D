<!-- Fill each line with a fact; delete these notes. The independent review checks every line against the diff:
"not checked, because ..." is fine, a claim the diff doesn't back is a finding. The title becomes the squash commit.
Keep the PR a draft until the tests below have run. -->

# Summary

<!-- What changes for players or contributors, and why. Link what it implements: milestone slice, design doc section, effort or plan. -->

**Delivery:** <!-- One line naming the one feature, fix or refactor (any size, or steps of one plan). A second feature, look tweak, tool or doc artifact goes in its own PR. -->

#### Gameplay decisions
<!-- Each rule or number players will notice: the choice, its /tg/station file or catalog row (or "no SS13 precedent", and why it still fits), and the design doc line that now states it. "None" if nothing player-facing changed. -->
- 

#### Code decisions
<!-- A new pattern, dependency direction or registration, new static state with its declared scope (Session, Round, or Process and why), and any raised guardrail (class-size waiver, folder cycle, analyzer suppression) with the split it defers. Where each is recorded. "None" if there are none. -->
- 

# Testing

- **Ran:** <!-- validate.sh steps (Git Bash on Windows) and their result. -->
- **PlayMode:** <!-- The fixtures CI runs on this PR, e.g. `LockerScenarios, DragScenarios` (~6 min of tests at most), or "none" and why. Fixtures the PR changes always run; the nightly runs everything. -->
- **Remote client:** <!-- Networked change: what a second client saw while it happened (an existing mppm:<scenario>, or a client build against a host or server). Otherwise "not networked". -->
- **Server and rejoin:** <!-- Networked change: does it work on a dedicated server (server mode, no host), and does a client that leaves and rejoins see the same state? Otherwise "not networked". -->
- **Not checked:** <!-- What you didn't verify, and why. "Nothing" only if that's true. -->

# Compatibility and docs

- **Saves:** <!-- unchanged, or CurrentSchemaVersion bumped -->
- **Clients:** <!-- unchanged, or a commit ends with `Protocol-Bump: yes` -->
- **Version:** <!-- patch, or a commit ends with `Version-Bump: minor` because it completes a player-visible feature -->
- **Docs:** <!-- the maps, plan, effort and milestone lines update-system-docs changed, or "none needed" -->

**Agent used:** <!-- Claude Code, Cursor, another, or none. -->

<!-- optional: screenshots or clips help reviewers, and may end up in a devblog -->
# Pictures/Videos

<!-- optional -->
# Related issues/PRs

<!-- "Closes #123" closes the issue on merge. -->
