> Implements: Documents/architecture/2026-07_ci-develop-release-pipeline.md (versioned releases)
> Touches systems: networking-session, rounds-lobby, persistence
> Status: shipped

# Game versioning (Oct 2026)

## Goal

Give SS3D its own version line, worked out from git so no human edits a version field, with
bump rules precise enough that CI and agents apply them. The only manual call is 1.0
(any MAJOR bump), which the team decides.

The older unprefixed tags (`0.0.7.6`, `0.3.95o`, …) stay in the repo but are ignored: release tags are
`vMAJOR.MINOR.PATCH` and every lookup matches `v[0-9]*`. The line starts at `v0.1.0`, above
the old `0.0.7.6`.

## Version strings

| Build | Version | Example |
|---|---|---|
| On a release tag | the tag | `0.1.0` |
| N commits after a tag | next patch, dev pre-release + commit | `0.1.1-dev.12+5da58b9` |
| Uncommitted changes | `.dirty` appended to the metadata | `0.1.1-dev.12+5da58b9.dirty` |
| No `v*` tag yet | pre-release of the first release, counts all commits | `0.1.0-dev.1764+5da58b9` |

Produced by `GameVersion` (C#, editor + EditMode-tested) and mirrored by
`Tools/versioning/next_version.py describe` (CI). Keep the two in sync.

## When a release bumps what

A release is a manual `develop-release.yml` dispatch (nightlies stay on the floating
`develop-nightly` tag and are never numbered). The prepare job runs
`Tools/versioning/next_version.py next`, which checks everything since the last `v*` tag; the
strongest signal wins:

| Bump | Signal | Detected from |
|---|---|---|
| MINOR | Save schema changed | `PersistenceEnvelope.CurrentSchemaVersion` increased |
| MINOR | Network protocol changed | A `Protocol-Bump: yes` commit trailer (or `ProtocolVersion.Base` increased) |
| MINOR | A milestone slice shipped | Slice row status in `Documents/milestones/*.md` became `shipped` |
| MINOR | A milestone gate reached | Milestone header `> Status:` became `shipped` |
| MINOR | Agent/owner judgement | Commit trailer `Version-Bump: minor` |
| MAJOR | Team decision (1.0 and beyond) | Commit trailer `Version-Bump: major`, or dispatch `version_bump=major` |
| PATCH | Anything else | default |

The dispatch input `version_bump` (`auto` default) overrides the computed level. A dispatch with
no commits since the last tag fails rather than re-releasing. `tag_suffix` still gives an
unversioned `develop-<suffix>` test cut. Numbered releases are stable GitHub releases even while
MAJOR is 0 (1.0 means a complete game, far off); nightlies and `develop-*` cuts are prereleases.

### Rules for agents

- **End a commit message with a `Protocol-Bump: yes` trailer** when a build can no longer talk to
  the previous one: added, removed or renamed `NetworkBehaviour`s / SyncVars / SyncTypes on spawned
  objects, changed RPC or broadcast signatures, or a FishNet upgrade. One trailer per PR is enough.
  Never edit the number in `ProtocolVersion.cs`. Mismatched clients are rejected with a message
  naming both versions. See [Protocol number](#protocol-number).
- **Bump `PersistenceEnvelope.CurrentSchemaVersion`** when saved station templates / server meta
  written by the previous build no longer load as-is, or when a save from the new build would lose
  data in an older one (a new saved field, such as schema 3's object setup). An older build loads a
  newer save but warns that some settings may be missing. Restamp shipped maps with
  `Tools/map_import/asset_ids.py` (it writes the current version).
- **Add `Version-Bump: minor`** as a commit trailer (last paragraph of the message) when a change
  completes a player-visible feature end to end without tripping a signal above — e.g. a whole new
  role, gamemode or system becomes playable. Ordinary fixes, polish and refactors get no trailer.
- **Never add `Version-Bump: major`.** That is a team decision.

## Protocol number

The protocol number only has to answer one question: can this build talk to that one? Builds made
from the same commit must agree, and a build after a wire change must differ from one before it.
Which number a change gets doesn't matter. When it was a hand-edited constant, two PRs that both
bumped it to the same value conflicted on every merge of develop, though nothing was wrong (owner,
2026-12-01).

So the number is counted from history: `ProtocolVersion.Current` = `Base` (76, its last hand-edited
value) + the commits since `Anchor` (develop's head at the switch) whose `Protocol-Bump` trailer
says `yes`. `BuildInfoGenerator` counts them into `BuildInfo.json` (`protocolBumps`) on editor load
and before every player build; `ProtocolVersion` reads that file itself, since the Networking
assembly can't see `BuildInfo`. Two PRs with a trailer each add two, in any merge order, because
develop merges PRs with merge commits and keeps their commits. A clone that can't reach `Anchor`
(shallow) or has no git counts 0 and logs a warning: its builds only match builds made the same way,
which is fine for CI smoke runs that build server and client from one checkout. Release and nightly
player builds check out full history. `next_version.py` mirrors the count for the MINOR signal.

## Shipped

- `Assets/Scripts/SS3D/Systems/Rounds/GameVersion.cs` — formats versions from `git describe`.
- `Assets/Scripts/SS3D/Editor/BuildInfoGenerator.cs` — writes `version` into the gitignored
  `BuildInfo.json` (editor load + every player build) and stamps `PlayerSettings.bundleVersion`
  for the build only (restored afterwards, so `ProjectSettings.asset` never churns). CI passes
  `-ss3dVersion X.Y.Z` because the release tag does not exist yet when the player is built.
- `BuildInfo.Version` / `BuildInfo.Label` — lobby Server Info and changelog show the version.
- `Assets/Scripts/SS3D/Networking/ProtocolVersion.cs` + `ProtocolVersionAuthenticator.cs` — FishNet
  authenticator installed at runtime by `NetworkSessionSubSystem.StartNetworkSession`; rejects a
  client whose protocol differs. The protocol is counted from `Protocol-Bump` trailers
  ([Protocol number](#protocol-number)); `BuildInfoGenerator` writes the count. `ServerConnectionView` and `ClientConnectionRecovery` show the reason.
- `.github/workflows/develop-release.yml` — prepare job computes the version (full-history
  checkout), builds receive it, release tags `vX.Y.Z` at the built commit.
- `ProjectSettings.asset` `bundleVersion` is a placeholder (`0.0.0-editor`); `Application.version`
  is only meaningful in player builds. Code that needs the version in the editor uses `BuildInfo.Version`.

## Not done

- Save files record `gameVersion` but nothing reads it; compatibility checks key on
  `schemaVersion` only, by design.
- The multiplayer smoke and EditMode workflows check out shallow history, so their builds report
  `0.1.0-dev.1+<sha>` (or `X.Y.Z-dev.1`). Harmless; deepen the checkout if it ever matters.
