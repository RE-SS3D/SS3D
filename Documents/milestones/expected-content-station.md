> Purpose: the jobs a station round should have and, per job, the player interactions that make it worth playing, from SS14 as the default spec, crossed against what SS3D has and what art exists
> Status: draft — step 1 (job roster and gates) decided by the owner 2026-12-01; per-job interactions (step 2) in progress
> Owner sign-off: —
> Scope: every SS14 station job; full depth only for the jobs gated to MVP2
> Sources: SS14 `space-wizards/space-station-14` local checkout: `Resources/Prototypes/Roles/Jobs/`, map job slots in `Resources/Prototypes/Maps/*.yml`. SS3D roles in `Assets/Content/Data/Roles/`.

# Expected content: station round

The sibling of [expected-content.md](expected-content.md), which covers the Nuke Ops round. That catalog lists interactions; this one first decides **which jobs exist at which gate**, then lists what each job needs to do. Tiers and columns match the Nuke Ops catalog: `must` is the minimum for the job to be worth playing, `expected` is what players notice missing in their first rounds, `later` comes after.

The work runs in four steps:

1. **Job roster** (decided 2026-12-01): every SS14 job assigned to a gate.
2. **What each job does**: one section per job with its core loop and interaction rows. MVP2 jobs get full depth; MVP3 jobs only their `must` rows; MVP4 jobs one line.
3. **MVP2 by job**: the `must` rows of the MVP2 jobs become the acceptance criteria in [mvp2-station-round.md](mvp2-station-round.md).
4. **Art wishlist**: a generated, ranked list of every row whose art is `none`, for artists.

## Job gates

| Gate | What it means |
|---|---|
| **MVP2** | Must exist for a bare-bones station round ([mvp2-station-round.md](mvp2-station-round.md)) |
| **MVP3** | Departments with depth: heads of staff and a second job per department ([INDEX](INDEX.md) Beyond MVP2) |
| **MVP4** | The full ensemble on a large map with 30+ players |
| **Skip** | Not planned; the reason is in the row |

## Job roster

SS14 slot counts come from three of its smallest maps: **Reach** (0–7 players), **Packed** (7–35) and **Relic** (15–35). `∞` means unlimited, `·` means the map has no slot. Reach is the best guide to what SS14 considers the minimum crew.

### MVP2 — seven jobs

| Job | Department | SS3D | SS14 (Reach / Packed / Relic) | Why this gate |
|---|---|---|---|---|
| Captain | Command | done | 1 / 1 / 1 | Holds the disk, approves cargo orders over the threshold (Command access), the only head of staff at this gate |
| Security Officer | Security | done | 1 / 3 / 1 | Stops the traitor: stun, cuff, brig (MVP2 S5) |
| Station Engineer | Engineering | done | 1 / 4 / 2 | Keeps power, air and the hull working (MVP2 S2) |
| Medical Doctor | Medical | done | 1 / 3 / 2 | Treats and revives (MVP2 S3) |
| Cargo Technician | Cargo | missing | 1 / 2 / · | Runs the ordering console and the cargo pad from cargo's first pass (MVP2 S7) |
| Janitor | Service | missing | 1 / 1 / · | The one Service job: a job that isn't about combat or emergencies (Decision 1) |
| Assistant | Civilian | done | ∞ / ∞ / ∞ | The default job and the fallback when preferences don't fit |

### MVP3 — departments with depth

| Job | Department | SS14 (Reach / Packed / Relic) | Why this gate |
|---|---|---|---|
| Head of Security | Security, Command | 1 / 1 / 1 | Leads security; needs more than one officer to lead |
| Warden | Security | · / 1 / 1 | Runs the brig and armory; needs brig timers and prisoner processing |
| Chief Engineer | Engineering, Command | · / 1 / 1 | Head of engineering; needs a department big enough to lead |
| Atmospheric Technician | Engineering | 1 / 2 / 2 | SS3D's atmos machinery is already deep enough to make this a real job |
| Chief Medical Officer | Medical, Command | · / 1 / 1 | Head of medical |
| Chemist | Medical | 1 / 2 / 1 | Needs chemistry depth (MVP3 per the hub) |
| Paramedic | Medical | · / 1 / 1 | Retrieves bodies; cheap once dragging and medical work |
| Quartermaster | Cargo, Command | · / 1 / · | Needs the cargo economy (exports, shuttle) to be worth a head |
| Head of Personnel | Command | · / 1 / 1 | Changes IDs at the ID console (`id-access.md`); needs late join and job changes |
| Research Director | Science, Command | · / 1 / 1 | Science has no design yet beyond robotics (`ai-cyborgs.md`) |
| Scientist | Science | 1 / 4 / 1 | Same: the whole department waits for a science design |
| Bartender | Service | 1 / 1 / · | Needs drinks with effects (substances metabolism) |
| Chef | Service | 1 / 1 / · | Needs food and cooking |
| Botanist | Service | 1 / 1 / · | Needs plant growing; feeds the Chef and Bartender |

### MVP4 — the full ensemble

| Job | Department | SS14 (Reach / Packed / Relic) | Why this gate |
|---|---|---|---|
| Station AI | Science | · / 1 / 1 | `ai-cyborgs.md`; the hub puts AI and cyborgs at MVP4 |
| Cyborg | Science | · / 2 / · | Same |
| Detective | Security | · / 1 / 1 | Needs forensics, which is on the held-back list |
| Salvage Specialist | Cargo | 1 / 2 / · | Needs off-station travel (shuttles) |
| Clown | Service | 1 / 1 / · | Iconic and on SS14's smallest map; needs slipping (Decision 3) |
| Mime | Service | 1 / 1 / · | Mostly a roleplay rule (no speech) |
| Chaplain | Service | · / 1 / 1 | Flavor job |
| Lawyer | Service | · / 1 / 1 | Needs a legal process to work inside |
| Librarian | Service | · / 1 / · | Needs books and writing |
| Musician | Service | 1 / 1 / · | Needs instruments |
| Reporter | Service | · / · / · | Not on any small map |
| Psychologist | Medical | · / · / · | Not on any small map |
| Service Worker | Service | · / 2 / · | A generic helper for Bar and Kitchen; only useful once those exist |

### Skip

| Job | Reason |
|---|---|
| Security Cadet, Medical Intern, Technical Assistant, Research Assistant | SS14's trainee versions of a job, gated by playtime. Without player accounts (`player-accounts.md`) there is no playtime to gate on. Revisit with accounts (Decision 4) |
| Visitor | Not a crew job; joins with no access |
| Central Command, ERT, CBURN, Death Squad | Spawned by admins, not picked in the lobby; belong to admin tools |
| Fun roles (cluwne, wizard gear, and so on) | Admin events |

## Decisions for the owner

Each was decided by the owner on 2026-12-01. These rulings are provisional until the owner moves them into a design doc; a design doc wins where they differ. New conflicts go here as open items; agents don't settle them.

1. ~~**The MVP2 Service job.**~~ **Decided: Janitor.** Most of its art is in SS3D-Art: `mop`, `bucket`, `janitorialcart`, `soap`, `wetfloorsign`, `trashbag`, and combat and blasts already leave debris and glass to clean up. How much of the loop needs slipping is a step 2 question. Bartender waits for MVP3, when drinks have effects.
2. ~~**Head of Security at MVP2.**~~ **Decided: no.** The Captain is the only head at MVP2; with one or two officers there's nobody to lead.
3. ~~**Clown.**~~ **Decided: MVP4.** Without slipping, a Clown is just a costume.
4. ~~**Trainee jobs.**~~ **Decided: skip until player accounts exist.** Without playtime there's nothing that separates a Cadet from an Officer.
