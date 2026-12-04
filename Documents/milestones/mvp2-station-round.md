> Goal: A short bare-bones SS13 station shift where every one of seven jobs can do its basics, Traitors hide among the crew, and the round ends by evac
> Status: in-progress
> Depends on: [mvp1-nuke-ops.md](mvp1-nuke-ops.md)
> Current focus: blocked on MVP1; Doctor and Assistant minimums already met through MVP1 work
> Roadmap: Station round: basics — Every job can do its basics, a traitor plays, and the round ends by evac
> Pillars: 1, 3, 4, 5 — [vision.md](../design/vision.md) §2
> Catalog: expected-content-station.md, stage must

# MVP2 — Bare-bones station round

## Playable definition

Done when players can lobby into ranked job prefs, staff a minimal department set, do recognizable work for a short shift, and end the round without relying only on a nuke detonation:

- Seven jobs, each able to do its `must` interactions ([expected-content-station.md](expected-content-station.md)): Captain, Security Officer, Station Engineer, Medical Doctor, Cargo Technician, Janitor, Assistant
- Station loop: doors/access, power shedding, atmos as a real threat when breached
- Medical: field treatment + defib window (no cloning: dropped 2026-12-01, as /tg/ did)
- Comms: radio channels on top of local speech
- **Traitor** as the antagonist (pillar 3, hidden among the crew); objectives + round-end summary. Extended stays the low-population fallback, not the target
- Security can **arrest**: stun, handcuff, take to the brig
- **Thin evac** as the shared end path: call, countdown, the shuttle arrives (appears docked, no flight), people board, it departs and the round ends

The acceptance scenario (**Done when**) is written after MVP1's Playtest 1. The slices follow the catalog (2026-12-01): one per job, the job's minimum. Everything a job is `expected` to do comes next, in [mvp2-full-shift.md](mvp2-full-shift.md).

## Dependency tree

High-level only — edges mean “needs”; each node is a slice below. MVP1 combat/structural/blast **and its round-resolution
spine** (death→spectator, round-end summary/reveal) are assumed available and reused, not rebuilt.

```mermaid
flowchart TB
  mvp2[Play_station_round]
  mvp1[MVP1_combat_struct_nuke_spine]
  CAP[Captain] --> EVC
  SEC[Security_Officer] --> MAP
  ENG[Station_Engineer]
  DOC[Medical_Doctor]
  CGO[Cargo_Technician] --> MAP
  JAN[Janitor] --> cleaning[Shared_mess_cleaning_md]
  AST[Assistant] --> RAD
  RAD[Radio_headset_gating]
  MAP[Station_map_brig_cargo_bay]
  TRT[Traitor] --> uplink[Objectives_and_uplink]
  EVC[Evac] --> shuttles[Thin_evac_shuttle]
  mvp2 --> CAP & SEC & ENG & DOC & CGO & JAN & AST
  mvp2 --> RAD & MAP & TRT & EVC
  mvp2 --> mvp1
  SEC -.-> TRT
```

Hidden blockers this sketch makes explicit (each its own future pass):

- **Jobs need a job-select UI** — provided by the UITK lobby ([lobby.md](../design/lobby.md)). Five jobs exist with loadouts and access; the Cargo Technician and Janitor need role assets (CGO1, JAN1), and access presets come from [id-access.md](../design/id-access.md) §5.
- **"Atmos as a real threat when breached"** — client atmos VFX Phase 1 is already shipped
  ([2026-07_atmos-client-visualization-sync.md](../architecture/2026-07_atmos-client-visualization-sync.md));
  mechanical bite is MVP1 **M8** (env→health + alarms). Area-id merge on breach stays out (see MVP1
  deferred). MVP2 may still want richer station atmos tooling / late-join atmos Phase 2, not a
  re-wire of client VFX.
- **Cloning is dropped** (owner, 2026-12-01, following /tg/; [death-cloning-respawn.md](../design/death-cloning-respawn.md) §5 is superseded). The defib (shipped) is the medical save path; revival surgery comes with MVP3.
- **Traitor needs the PDA/uplink stack MVP1 deferred.** Objectives have legacy scaffolding
  ([gamemodes-roles-traits](../architecture/systems/gamemodes-roles-traits.md)), but the uplink tab +
  telecrystals ([antagonist-content.md](../design/antagonist-content.md) §3–§4) are net-new. Traitor is
  the target (pillar 3); Extended is only the low-population fallback.
- **Evac is thin: the shuttle appears docked and departs, with no flight.** Existing shuttle code is outdated
  and needs updating. [shuttles.md](../design/shuttles.md)
  has no architecture/system map yet; keeping evac thin makes it a docked, boardable structure that
  comes and goes rather than a flight system. The evac
  sequence itself is [round-end.md](../design/round-end.md) §3.

## Slices

One slice per MVP2 job, plus four shared slices. A job slice is that job's `must` rows in [expected-content-station.md](expected-content-station.md), and its status follows from them: `Tools/generate_roadmap.py --check` fails when the two disagree. The same jobs' `expected` rows are the next gate, [mvp2-full-shift.md](mvp2-full-shift.md). Radio and Station map own the catalog rows that several jobs share; Traitor and Evac have no catalog rows yet, so their status is kept here by hand. Already built through MVP1 and counted in the rows: the five-job roster with preferences, loadouts and access ([#261](https://github.com/henkhooft/SS3D/pull/261)), and a station where power, air and doors matter (MVP1 M8–M10, [#202](https://github.com/henkhooft/SS3D/pull/202), [#285](https://github.com/henkhooft/SS3D/pull/285)).

| Id | Name | Status | Links | Player view |
|----|------|--------|-------|-------------|
| CAP | **Captain**, minimum | partial — CAP6 (call evac) left | [catalog](expected-content-station.md#captain); [round-end.md](../design/round-end.md) §3 | Captain: guard the disk and call the evacuation shuttle |
| SEC | **Security Officer**, minimum | partial — SEC2 baton hand test, SEC3 handcuffs, SEC4 leading a cuffed prisoner | [catalog](expected-content-station.md#security-officer); [main-hud.md](../design/main-hud.md) §7 | Security Officer: stun, cuff, search and lead away a suspect |
| ENG | **Station Engineer**, minimum | partial — ENG1 power as a shift opener, ENG5 laying and cutting cable | [catalog](expected-content-station.md#station-engineer); [electricity.md](../design/electricity.md) §2–§3 | Station Engineer: get the power running, lay cable, seal breaches and rebuild |
| DOC | **Medical Doctor**, minimum | shipped — scan, treat, defibrillate, drag to medbay | [catalog](expected-content-station.md#medical-doctor); [health.md](../design/health.md); [health-gitbook-parity plan](../archive/plans/health-gitbook-parity.plan.md) (shipped; not a dependency) | Medical Doctor: scan, treat and revive the wounded |
| CGO | **Cargo Technician**, minimum | partial — CGO1 (the job itself), CGO4 Cargo approving requests | [catalog](expected-content-station.md#cargo-technician); [cargo.md](../design/cargo.md) | Cargo Technician: order supplies and deliver the crates |
| JAN | **Janitor**, minimum | partial — JAN1 the job, JAN2 blood everyone sees, JAN3 mopping | [catalog](expected-content-station.md#janitor); [cleaning.md](../design/cleaning.md) | Janitor: mop up the blood a fight leaves behind |
| AST | **Assistant**, minimum | shipped — the fallback job, maintenance access | [catalog](expected-content-station.md#assistant) | Assistant: join any time and roam maintenance |
| RAD | **Radio** | partial — SEC7, ENG11, DOC9 channels exist but headsets don't gate them; AST3 common channel missing | [comms.md](../design/comms.md) §6 | Radio: your headset decides which department channels you hear, and everyone shares a common channel |
| MAP | **Station map** | partial — SEC6 brig cell, CGO2 cargo bay | [map-authoring.md](map-authoring.md) | Station map: a brig and a cargo bay |
| TRT | **Traitor** | pending — needs objectives and an uplink | [antagonist-content.md](../design/antagonist-content.md) §2–§4; [objectives.md](../design/objectives.md) | Traitor: hides among the crew, with objectives and an uplink |
| EVC | **Evac** | pending — shuttle code is outdated; thin: the shuttle appears docked, no flight | [round-end.md](../design/round-end.md) §3; [shuttles.md](../design/shuttles.md) | Evac: the shuttle docks, people board, and the round ends when it leaves |
| S8 | **Playable close** | pending | depends on all slices + MVP1 | Finish line: a short shift where every job does its basics, a traitor plays, and the round ends by evacuation |

## Explicitly deferred

- AI / cyborgs, virology, chemistry depth (player-facing analyzer/metabolism/machines), full crafting rewrite. Substances **foundation** (networked containers + reactions) may ship earlier as infrastructure — [2026-07_substances-foundation.md](../archive/architecture/2026-07_substances-foundation.md) — without counting as chemistry depth.
- Shuttles beyond ops polish + evac (evac itself is blocked on the unbuilt shuttle framework — EVC)
- Full observer/ghost experience beyond the thin MVP1 death→spectator spine ([observer.md](../design/observer.md))
- Persistence of station damage across rounds
- Admin tooling beyond end-round; player accounts
- Lobby visual redesign remains a parallel track — but the job roster **does** need *some* job-select UI (shipped with the UITK lobby), so "not a silent gate" holds only if a minimal path exists

## Maintenance

When child work ships, run `update-system-docs`: update the row's SS3D column in the catalog, bump the slice status here to match (the roadmap check enforces it), and refresh [INDEX.md](INDEX.md) only if MVP2 is the active gate (otherwise leave hub focus on MVP1).
