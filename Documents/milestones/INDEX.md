# Playable milestones

Hub for **what to focus on next** and the **dependency trees** that unlock a playable gate.
Conventions: [Documents/SKILL.md](../SKILL.md) (Milestones section). Domain coverage (designed
vs built) stays in [architecture/INDEX.md](../architecture/INDEX.md); structural risk in
[TECH_DEBT.md](../architecture/TECH_DEBT.md).

## North star

A 3D Space Station 13. Every gate names the [vision](../design/vision.md) pillars it advances; enabler gates name the gameplay gate they serve.

## Current focus

**Target: Playtest 1** — 8 players play about 3 Nuke Ops rounds on the 24/7 server, in a session announced on Discord ([mvp1-nuke-ops.md](mvp1-nuke-ops.md) M6). Two tracks serve it:

**Gameplay** — [mvp1-nuke-ops.md](mvp1-nuke-ops.md). Most of the round is built and owner-tested; what's left is short (full list with slice codes: [Left for Playtest 1](mvp1-nuke-ops.md#left-for-playtest-1)):

1. **Test station** (M0): an engineering closet with sheets, glass and floor tiles
2. **Weapons** (M1c): the stun baton hand test, physical magazines, an M4 armory
3. **Playtest readiness** (M12): OOC chat during a round is built and in review ([#1585](https://github.com/RE-SS3D/SS3D/pull/1585), [ooc-column plan](../plans/ooc-column.plan.md)); crowbar prying is in
4. **Fog of war** (M13): play the tile view in a round, and bring its cost on the Metastation under 0.5 ms
5. **Playtest 1** itself (M6)

Already shipped and owner-tested: movement (M1m), getting shot down (M1s), the nuke (M3), win/lose and the end screen (M4, M5), space and hull breaches (M8), power and lights (M9), repair and rebuild (M10), the lobby (M11), dragging and zero-g (M15, mechanics; drag animations are follow-up).

**Enabler** — [test-server.md](test-server.md), serves Playtest 1:

- **Session stability** (T3): the scheduled multiplayer smoke test is red and needs to go green; 8 clients through a breach gets its real check at Playtest 1. Doors for remote clients, force-end and disk teleport work
- ~~**24/7 server** (T8)~~ — shipped: the Nuke Ops server is live. Announcing it publicly closes the gate (T5)

**Maintenance** — [map-authoring.md](map-authoring.md): testers are building Nuke Ops maps (A6); triage their reports. A9 object setup shipped in [#277](https://github.com/henkhooft/SS3D/pull/277). A6 is off the critical path.

After Playtest 1, a **feel pass** ordered by what testers report: [mvp1-nuke-ops.md](mvp1-nuke-ops.md) **Explicitly deferred**.

Not focus: Area-id merge on breach, shuttles, PDA and Traitor, handcuffs, ranged stuns, cloning/respawn, full radio, server browser and accounts.

## Gates

| Gate | Status | Pillars | Depends on | Doc |
|------|--------|---------|------------|-----|
| Test server — hop-on/off playtest | in-progress | enabler for MVP1 | — (parallel; reuses MVP1 M5 loop) | [test-server.md](test-server.md) |
| Map authoring — tester-built maps | in-progress | enabler for MVP1 (maintenance) | test-server T1 | [map-authoring.md](map-authoring.md) |
| MVP1 — Nuclear Operatives round | in-progress | 2, 4, 6 (1 thin) | — | [mvp1-nuke-ops.md](mvp1-nuke-ops.md) |
| MVP2 — Bare-bones station round | in-progress | 1, 3, 4, 5 | MVP1 | [mvp2-station-round.md](mvp2-station-round.md) |
| MVP2b — Station round: full shift | planned | 1, 2, 3 | MVP2 | [mvp2-full-shift.md](mvp2-full-shift.md) |

### Beyond MVP2

A sketch, so every gate above sits on a path to a recognizable SS13 shift. No docs or slices until MVP2 is in progress.

- **MVP3 — Departments with depth**: chemistry, a cargo economy, robotics, construction
- **MVP4 — The full ensemble**: AI and cyborgs, the antagonist roster and evacuation drama on a MetaStation-scale map with 30+ players

## How to use

1. Open this hub for current focus.
2. Open the active gate doc for the dependency tree and slice status.
3. Follow leaf links into design §§, architecture efforts, or plans for HOW — do not restate them here.
4. Art: what the game still needs modelled, in order, is the generated [art wishlist](../art-wishlist.md).
5. Picking work without an owner brief: take a row from [expected-content.md](expected-content.md) **Ready next**. That catalog lists the player interactions a Nuke Ops round should have, with /tg/station as the default gameplay spec, and holds the conflicts the owner still has to decide.
6. On ship, run `update-system-docs` so slice status and this hub’s current focus stay accurate.
