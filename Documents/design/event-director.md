# Event Director — design document

> Status: active

Decides what goes wrong on the station, when, and for whom. A **director** watches how the round is going and starts events that keep it interesting: a leak, a school of carp, an order from Central Command. A **storyteller** sets its temperament. It serves [vision](vision.md) pillars 4 (a round has a shape) and 1 (everyone has a job).

This replaces the random timer /tg/station uses (`code/controllers/subsystem/events.dm`), on purpose (owner, 2026-12-28): a blind draw can pile a third disaster on a dying crew, or leave a healthy one bored.

## 1. Design philosophy

**It paces the round; it doesn't set the difficulty.** The question is never "how hard can we hit them" but "is it time for something". The model is Left 4 Dead's director, which changes how often trouble comes and not how strong it is.

**Events start problems, the simulation carries them.** Pillar 2 says stories come from the simulation, not from scripts. An event breaks or releases one real thing, then steps back. Whatever follows (the fire, the flooded corridor, the argument on the radio) follows from the station's own rules, and whatever broke can be fixed by the station's own means.

**Doing well is never punished.** A competent crew gets its next event sooner, because the station is calm. It never gets a bigger one for being competent.

**Every job should be needed.** Faults and creatures feed Engineering, Security and Medical, and never give a Bartender or a Chemist anything to do. So there are two kinds of event (§5), and the director looks at who has been waiting (§4). The second kind isn't built yet, so for now those jobs get nothing from it.

**Trouble has a cause, and the crew gets a chance.** Players on Discord disliked that things broke for no apparent reason and couldn't be prevented (owner, 2026-12-30). So every main event:

1. has a cause that makes sense in the world;
2. warns the crew, by an announcement or by something they can see or hear nearby;
3. can be prevented, prepared for or limited;
4. never breaks something a player built well without a cause;
5. announces the cause, not the exact damage. Finding that is part of the work.

Only a small, rare surprise may come without warning (§5).

## 2. Tension

Tension is one value for how much the crew is dealing with right now. Its parts, each scaled to the number of living crew:

- people hurt, downed or recently dead; a death fades over about five minutes, so old losses don't silence the director for good
- hostile creatures near people
- rooms with people in them that have bad air or fire
- departments without power
- an armed nuclear device or a failing main engine, which is **maximum tension** by itself

A crude value is enough. What matters is that it tells a calm station from a busy one and a busy one from a disaster.

**The director doesn't know secrets.** It never reads who an antagonist is or what the round's hidden mode is ([round-config](round-config.md) §4). It sees only what antagonists cause, so nobody can work out the traitor from its choices.

## 3. The shape of a round

A round has no fixed length: the crew can call the shuttle ([round-end](round-end.md) §3), and the round timer is only a fallback. So the director doesn't plan towards an end. It runs in **waves**, each a little more ambitious than the last, until the crew leaves.

**Settling in.** The first five minutes have no events.

**A wave** then has three parts:

| Part | What the director does | It ends when |
|---|---|---|
| **Build-up** | Small events, and requests once they exist | Tension passes the storyteller's peak, or the build-up has lasted long enough for a bigger event |
| **Peak** | One or two medium events, or one large | They have played out and tension is falling |
| **Recovery** | Requests only; nothing while there are none | Tension is low and a minimum rest has passed |

**Escalation.** The first wave has nothing large. From the second wave on, large events are possible, and each wave's rest is a little shorter, down to a floor. Time drives this, never how well the crew is doing. A long round gets harder to hold together, which makes calling the shuttle a real decision.

**When the crew is losing,** the director holds back new trouble. It doesn't send help, and it doesn't undo anything. The hold has a limit, after which small events resume, so a station that stays broken isn't left in silence. At maximum tension it holds for as long as that lasts. A round may still end in catastrophe.

**When the shuttle is called,** no new medium or large events and no new requests start. Small ones may, until it docks. Then the director stops. A recall starts it again with a recovery. The last five minutes of the round timer count as a called shuttle.

**Small crews.** With fewer than 3 living crew there are only small events, at half the rate. Large events need about 6.

## 4. How it picks an event

The current part of the wave says which sizes are allowed. From those, an event can be picked if:

- what it needs is on this station and works (no gravity outage without a running generator)
- enough crew are alive, and it hasn't reached its cap for the round or happened too recently
- its **main job** is played by someone alive, for medium and large events. A small event may happen without one, since anyone can cope with it, only worse
- it doesn't hit a system another event is already hitting

Each event lists the jobs it gives work to. Among those that remain, the director favours the event whose **staffed jobs have waited longest** for something to do. The main job counts in full and the others for half, because a meteor shower may not hurt anyone. For the same reason only the main job counts as served when the event starts. A Doctor's wait ends when there is a patient, and Security's when a hostile creature is near people, whatever caused it. Weight and chance decide the rest, so the same round never plays twice.

## 5. The events

**Trouble** breaks, releases or lets in something. **Requests** ask the crew for something. Requests add little tension, so they fill the quiet parts. A failed or ignored request costs nothing but the credits it would have paid: a punishment would make it a chore.

A good event gives work to several jobs in a chain, happens somewhere so that people have to cross the station, can be noticed and fixed, and gets worse if ignored.

**Main events, built:**

| Event | Size | What happens | The crew can | Gives work to | Warning |
|---|---|---|---|---|---|
| **Meteor shower** | Medium; large with more and bigger rocks | Rocks fly at one side of the station for about 45 seconds, and each opens the wall or window it hits ([explosives-destruction](explosives-destruction.md) §4), but never where it would break an APC, which nobody can repair yet. /tg/ `meteor_waves.dm` | Leave that side's outer rooms, get suits ready | **Engineer**, Doctor | Announced 90 seconds ahead, with the side |
| **Electrical storm** | Medium | One or two kinds of fault, never all. See below. /tg/ `electrical_storm.dm` only breaks lights | Switch the pump off, pull the cell, reset breakers | **Engineer**, Janitor, Doctor | Announced 60 seconds ahead; the pipe creaks and the cell whines |
| **Grid check** | Medium | The whole station loses power. Each room gets it back by itself after 1–4 minutes, or sooner when someone resets its APC ([electricity](electricity.md) §4). The main engine's rooms and the gravity generator's keep theirs. Once a round. /tg/ `grid_check.dm`. The solar flare will replace it: this one has no counterplay | Reset APCs | **Engineer**, everyone | Announced, and when it is over |
| **Gravity outage** | Medium | The gravity generator's breaker trips and the station floats until it is reset and has spun up again ([gravity](gravity.md) §1). Once a round. /tg/ `gravity_generator_blackout.dm` | Reset it within 100 seconds, before anyone floats | **Engineer**, everyone | Announced, which is warning enough (owner, 2026-12-30) |
| **Carp migration** | Medium; large with more carp | Space carp come in from outside ([npcs](npcs.md)). /tg/ `carp_migration.dm` | Arm up, keep away from windows | **Security**, Doctor, Engineer, Janitor | Announced as unidentified lifesigns: what they are is for the crew to find out (owner, 2026-12-28) |
| **Vent infestation** | Small; medium with hostile rats | Rats climb out of a vent ([npcs](npcs.md) §8). /tg/ `vent_clog.dm` | | **Janitor**; hostile: **Security**, Doctor | None yet: scratching in the vent, and more often on a dirty station |
| **Ion storm** | Small | The station AI gets a silly law, and follows it until someone resets its laws at its core ([ai-cyborgs](ai-cyborgs.md) §4). Twice a round at most. /tg/ `ion_storm.dm` | Put up with it, or reset it | **Captain**, who can open the AI's room | Announced |
| **AI malfunction** | Large | The station AI gets a silly law, and a secret one to kill a crew member ([antagonist-content](antagonist-content.md) §5). Possible in one round in ten, once | Reset its laws, cut its power, smash the core | **Security**, Captain, Doctor | Announced in the ion storm's words, so nobody knows which it was (owner, 2027-01-02) |
| **AI connection lost** | Small | The station AI says and does nothing for 2 to 4 minutes, and the doors it bolted let go. Once a round | Do without it, or use the moment | Nobody in particular | Announced, and when it is back |

The three AI events come only while a station AI lives in a core on the map. Laws that were changed already, by an admin or an earlier storm, are left alone.

**The electrical storm's faults:**

- **Lights** blow in one or two rooms, up to eight in each. Only in a storm: as an event of their own they had no cause (owner, 2026-12-30).
- **Breakers** trip in up to three rooms.
- **A pump goes wild.** It spits sparks and hammers a pipe beside it, which creaks and bursts after a minute unless someone switches the pump off. It doesn't overpressure the line for real ([atmospherics](atmospherics.md) §8): a pump stalls 450 kPa above its inlet, and a line would need far more gas than there is.
- **A room's power cell overcharges.** It whines for 30 seconds, sparks and smokes for 30 more, then bursts in a small blast. Pulled out of its APC it goes on, so it can be carried off or thrown. Only the cell is lost, never the APC.

**Rare surprises,** without warning: small, at most once a round, and each in about one round in 20.

| Event | What happens | Gives work to |
|---|---|---|
| **Tripped breaker** | One room loses power until someone resets its APC (owner, 2026-12-28) | **Engineer** |
| **Old pipe bursts** | A pipe tears open, and the room and its line trade air until it is welded. Only a pipe that came with the station, never one a player laid, and never a line at the room's own pressure, where nobody would notice ([atmospherics](atmospherics.md) §8) | **Engineer** |

**Planned:**

| Event | Size | What happens | Gives work to |
|---|---|---|---|
| **Vendor recall** | Small or medium | One brand of vending machine was shipped with tainted stock. Whoever had some gets symptoms, and the recall is announced | **Doctor**, Chemist, Security |
| **Toilet overflow** | Small | A blocked line gurgles, then floods the bathroom until someone unblocks it | **Janitor**, Engineer |
| **Solar flare** | Medium | Machines draw two to three times their power for a few minutes, with time to charge up first | **Engineer**, everyone |
| **Radiation storm** | Medium | The outer rooms are irradiated for a few minutes; the middle of the station is safe | **Doctor**, Chemist |
| **Heart attack** | Rare surprise | Only with a living Doctor | **Doctor** |

**Postponed** (owner, 2026-12-30), too complex for what they add right now: scrubber overflow (froth, **Janitor**), the inspection (a graded station, **Captain**), the supply request (a ship buys medicine or drinks, **Chemist** or **Bartender**) and the stray supply pod (supplies, rats or a leaking canister, **Security**).

The job in bold is the main job. The others may get work, and count as served only once they do (§4). A request may only ask for what this station can make.

**Announcing.** A main event is announced, or noticed by the people near it, before it does harm. The end of an event isn't announced, except the grid check's: the whole station is waiting for it (owner, 2026-12-28).

## 6. Storytellers

| Storyteller | Temperament |
|---|---|
| **Central Command** | The default. Clear waves, steady escalation, proper recovery. It follows tension closely |
| **Ian** | A quiet shift. Fewer events, longer rests, nothing large, and more requests |
| **The Honkmother** | No waves and no regard for who has been waiting. Events come at random gaps and in odd combinations. It ignores tension except at its maximum, and still respects settling in and the shuttle |
| **Random** | One of the three, drawn at the start of each round (owner, 2026-12-28). Players are told only "Random" |

The director is on by default (owner, 2026-12-28). An administrator picks the storyteller in the server settings, where each has a short explanation, and the lobby shows it. **How often** events come and **how large** they may be are separate settings, so a server can have frequent small trouble or rare disasters under any storyteller. Events can also be switched off one by one, and the director as a whole. It runs under every gamemode.

## 7. Administrators

- **See** the current tension and its parts, the part of the wave, the event it is leaning towards, and why others were passed over.
- **Cancel** an event in the 30 seconds before the crew hears of it.
- **Pause** the director, **start** any event by hand, or **switch** storyteller during a round ([admin-tools](admin-tools.md) §5).

**Every decision is logged with its reasons.** The director can also run in **shadow mode**: it decides and logs, and starts nothing. That is how it is tuned on real rounds before it is allowed to touch one.

## 8. Integration notes

| Element | Touches |
|---|---|
| Storyteller and settings | `round-config.md` §2 |
| Called shuttle, round timer | `round-end.md` §2, §3 |
| Announcements | `comms.md` §8 |
| Bad air, burst pipes, leaks | `atmospherics.md` §4, §8 |
| Power, breakers | `electricity.md` §4 |
| Gravity | `gravity.md` §1 |
| Breaches | `explosives-destruction.md` §4 |
| Creatures | `npcs.md` |
| Froth, dirt | `cleaning.md` §2, §3 |
| Hand-in and payment | `cargo.md` |
| Hurt, downed and dead crew | `health.md` |

## 9. Worked example

With the postponed requests in it. Without them, the build-up starts with the rats and the recovery is quiet.

Central Command, seven crew: Captain, Engineer, Doctor, Chemist, Bartender, Janitor, Security.

| Time | What happens | Director |
|---|---|---|
| 0–5 min | Jobs start | Settling in |
| 7 min | Central Command orders ten doses of burn medicine | Build-up. The Chemist has had nothing |
| 11 min | Rats climb out of a vent in the bar | Small. The Janitor has had nothing |
| 16 min | Meteors are announced for the north side. Two people stay to fetch their things and are hurt | Medium. Peak |
| 17–24 min | Medical is full, Science has no air | Tension is high, so it holds, then rests |
| 25 min | An inspection is announced | Recovery. The Captain and Janitor have waited longest |
| 36 min | Carp, a large school | Second wave, so large is allowed |
| 41 min | The Captain has seen enough and calls the shuttle | Nothing medium or larger from here |

## 10. Out of scope for this pass

- What §5 lists as planned or postponed.
- Players made antagonists by the director. /tg/'s Dynamic does this; it waits until the traitor exists. The AI malfunction (§5) turns only the station AI.
- Help for a struggling crew.
- Players voting on the storyteller.
- **Engine trouble** (/tg/ `supermatter_surge.dm`).
- Disease, and anything that destroys an APC or a cable, until the crew can treat or repair it.
- Exact weights, gaps, caps and thresholds. The numbers here are starting points, to be tuned in shadow mode.
