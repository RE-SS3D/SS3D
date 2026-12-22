> Goal: Every station job does what an SS13 player expects of it in a normal shift, not only its basics
> Status: planned
> Depends on: [mvp2-station-round.md](mvp2-station-round.md)
> Current focus: blocked on MVP2
> Roadmap: Station round: full shift — Every job does what an SS13 player expects, not only its basics
> Pillars: 1, 2, 3 — [vision.md](../design/vision.md) §2
> Catalog: expected-content-station.md, stage expected

# MVP2b — Station round: full shift

## Playable definition

The second stage of the station round. [MVP2](mvp2-station-round.md) makes every job work at its minimum (`must` rows); this gate gives each job what a player notices missing in their first rounds (`expected` rows in [expected-content-station.md](expected-content-station.md)). It comes before the new departments of MVP3.

Done when every slice below is shipped: each job's `expected` rows are done, except rows the catalog holds back to MVP3. The acceptance scenario is written when MVP2 ships.

## Dependency tree

Each job slice needs its own MVP2 minimum first; the shared slices carry on from MVP2.

```mermaid
flowchart TB
  full[Station_round_full_shift]
  mvp2[MVP2_station_round_minimum]
  full --> CAP[Captain] & SEC[Security_Officer] & ENG[Station_Engineer] & DOC[Medical_Doctor]
  full --> CGO[Cargo_Technician] & JAN[Janitor] & AST[Assistant]
  full --> RAD[Radio] & MAP[Station_map] & TRT[Traitor]
  full --> mvp2
  JAN --> slip[Wet_floors_and_slipping]
  ENG --> fuel[Generator_fuel_and_events]
```

## Slices

A slice is that job's `expected` rows in the catalog; its status follows from them, and `Tools/generate_roadmap.py --check` fails when the two disagree.

| Id | Name | Status | Links | Player view |
|----|------|--------|-------|-------------|
| CAP | **Captain**, full | partial — CAP5 announcements, CAP8 ID console, CAP9 self-defence, CAP13 acting captain | [catalog](expected-content-station.md#captain) | Captain: make announcements, hand out access at the ID console, and someone takes over when there's no Captain |
| SEC | **Security Officer**, full | partial — SEC8 flash, SEC9 disabler, SEC10 security belt, SEC11 armory | [catalog](expected-content-station.md#security-officer) | Security Officer: the /tg/ kit — flash, disabler and belt — and an armory for emergencies |
| ENG | **Station Engineer**, full | partial — ENG2 fuel, ENG6 APC repair, ENG10 pipes, ENG12 EVA gear, ENG14 events, ENG15 T-ray, ENG16 shocks, ENG19 mesons | [catalog](expected-content-station.md#station-engineer); [meson-vision.plan.md](../plans/meson-vision.plan.md); [round-config.md](../design/round-config.md) §8; [power-cells.plan.md](../plans/power-cells.plan.md); [power-tg-parity.plan.md](../plans/power-tg-parity.plan.md) | Station Engineer: fuel the generators, repair APCs and pipes, and answer station events |
| DOC | **Medical Doctor**, full | partial — DOC6 medical beds, DOC8 medical HUD | [catalog](expected-content-station.md#medical-doctor) | Medical Doctor: spot the hurt with a medical HUD and treat them on a bed |
| CGO | **Cargo Technician**, full | partial — CGO5 ordering for someone, CGO10 exports, CGO11 appraisal | [catalog](expected-content-station.md#cargo-technician); [cargo.md](../design/cargo.md) §7 | Cargo Technician: sell goods back for credits and order on someone's behalf |
| JAN | **Janitor**, full | partial — JAN4 scooping into the trash bag, JAN6 cart, JAN7 broken glasses spilling, JAN8 extinguishers wetting floors, JAN9 signs, JAN11 shards, JAN17 light replacer | [catalog](expected-content-station.md#janitor); [cleaning.md](../design/cleaning.md); [disposal unit plan](../plans/disposal-unit.plan.md) | Janitor: a cart, wet floors people slip on, and broken glass to sweep up |
| AST | **Assistant**, full | partial — AST5 maintenance loot, AST7 requesting supplies, AST8 extra access | [catalog](expected-content-station.md#assistant) | Assistant: scavenge maintenance for tools and ask for more access |
| RAD | **Radio**, full | partial — CAP7 talking on every department channel and CGO9 taking requests both wait for talking on Supply | [comms.md](../design/comms.md) §6 | Radio: the Captain hears every department, and Cargo takes requests on its own channel |
| MAP | **Station map**, full | partial — ENG3 solar array, DOC10 medical vendor | [map-authoring.md](map-authoring.md) | Station map: solar panels and a medical vendor |
| TRT | **Traitor**, full | pending — CAP10 the Captain's things as steal targets | [objectives.md](../design/objectives.md) §4 | Traitor: goes after the Captain's ID, gun and the disk |
| F1 | **Full shift close** | pending | depends on all slices | Finish line: a full shift where every job does what an SS13 player expects of it |

## Explicitly deferred

- Rows the catalog holds back to MVP3 even though they're `expected`: the crew monitor (DOC7), medipens and painkillers (DOC11), surgery (DOC14), the power monitoring console (ENG13).
- New departments and their jobs: MVP3.

## Maintenance

When a catalog row ships, update its SS3D column, then this slice's status to match; run `python3 Tools/generate_roadmap.py`.
