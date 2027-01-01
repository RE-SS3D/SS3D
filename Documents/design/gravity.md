# Gravity

> Status: active

This doc covers station gravity and the machine that makes it, the gravity generator. It follows /tg/station's `code/modules/power/gravitygenerator.dm` and its panel, `tgui/packages/tgui/interfaces/GravityGenerator.jsx`. Gravity is something the crew keeps running: the generator needs power and a breaker that's switched on, and when it stops the whole station floats. Engineers reset it, and the [electricity](electricity.md) grid keeps it fed.

## Design philosophy

- **Gravity is infrastructure, like air and power.** Nobody notices it until it goes. Losing it is a station-wide event: everyone feels the shake, hears the alarm and starts to drift.
- **Slow on purpose.** The generator takes 100 seconds to spin up and 100 seconds to run down, as in /tg/. Losing power gives the crew time to react before anyone floats, and fixing it takes patience, not a button press.
- **No generator means gravity.** A map without one keeps its gravity. That covers test rooms, sandbox maps and stations built before the generator existed. Only a station that has a generator can lose its gravity.
- **Near the generator is dangerous.** Its field is six times normal gravity right beside it, so you walk slowly and get crushed. Engineers working on it keep their visits short.

## 1. The generator

A 3 × 3 machine. SS3D's model is three pillars in a T round a centre, one each side and one at the back, each facing outward; the front is open, and the glowing core hangs in the middle.

| State | /tg/ var | Meaning |
|---|---|---|
| On | `on` | It gives the station gravity |
| Breaker | `breaker` | The panel's power switch |
| Charge | `charge_count` | 0 to 100 |
| Charge mode | `charging_state` | Idle, charging or discharging |

A mapped station generator starts on, with its breaker on and full charge (`main/station`). A generator mapped off starts with its breaker off and no charge (`main/off`).

**The machine step.** It runs every 2 seconds (/tg/ `process()`):

- **Charging:** at full charge it turns on and goes idle. Otherwise the charge rises by 2.
- **Discharging:** at zero charge it turns off and goes idle. Otherwise the charge falls by 2.
- **Idle:** nothing changes.

So a full spin-up or run-down takes 100 seconds. Gravity comes on only at full charge and goes off only at empty, so a generator recharging mid-run-down never drops the station's gravity.

**Which way the charge moves.** This changes only when the generator's power changes or someone flips the breaker (/tg/ `set_power()`, `power_change()`). Powered with the breaker on, the generator charges. With no power or the breaker off, it discharges. A full, idle generator stays idle while its power holds.

**Power.** It draws 3 kW from its room's environment channel while it's on, which includes a run-down from on (/tg/ `active_power_usage = BASE_MACHINE_ACTIVE_CONSUMPTION * 3`, set by `enable()`). It draws nothing while off, which includes spinning up. It needs its room's APC: a room with no APC, or one whose environment channel is off, runs it down.

## 2. Station gravity

The station has gravity while any of its generators gives gravity, or while it has no generator at all. /tg/ gives gravity to the generator's whole z-level. SS3D's station is one map, so the generator covers the whole station.

With gravity off:

- **Bodies float over the deck as they do in open space**, under the same zero-g movement as open space: you push off walls, drift, throw to move, or fly a jetpack ([armor](armor.md) §3).
- **A floating body bobs.** /tg/ bobs a floating mob's sprite up and down, a second up and a second down, standing as it is with its arms down. SS3D does the same in 3D: the body keeps the stance it had, arms down or a gun still aimed, with its legs hanging a little off the deck and taking no steps (2026-12-24), and bobs and wobbles like a cartoon ghost, its arms swaying a little. That bobbing is only a look: the body itself stays at the deck's height, so doors, walls and furniture work on it as on a walking one, and whatever lifts it (furniture it drifts over, a knockdown) it comes back down from (owner, 2026-12-27). It turns to face where it drifts, as it turns to where it walks on the deck. It isn't meant to look real (owner, 2026-12-20).
- **Nothing slows a drift.** There's no friction without gravity (owner, 2026-12-20). A body keeps drifting until it hits something: head on it stops, at an angle it slides along. Next to a wall you can push off it, and pushing against your drift slows you. A jetpack's stabilizers still bring you to a stop. /tg/ has no friction either, but it halts a drift as soon as a wall, a lattice or another dense object is on a neighbouring tile (`drift_handler` `after_move()`, `Process_Spacemove()`); here you drift on past it.
- **Everything that pushes back moves you.** A fire extinguisher's spray and a throw push you the opposite way. So does every gunshot (/tg/ `fire_casing()`), and a shotgun pushes 1.25 times harder.
- **A seated body stays put.** In /tg/ a body buckled into a chair doesn't drift or bob. Here the seat holds you like magboots do, so you don't float out of it. Spraying an extinguisher from a chair on wheels still rolls the chair, gravity or not, as in /tg/. A vehicle's wheels need the deck, so a janicart drifts off with its rider ([cleaning](cleaning.md) §4a).
- **Magboots hold you to the deck** (/tg/ `negates_gravity`). Switched on while you float over it, they put you back on your feet. They don't help over open space, where there's no deck to hold.
- **An invulnerable player floats too.** Invulnerability (the map editor's Player Invincible, the editor toolbar's Invulnerable, the `invulnerable` command) lets a builder walk over open space, but it doesn't hold them down when the gravity goes (owner, 2026-12-20).
- **Loose items float** and dropped ones drift.
- **Liquid hovers.** /tg/ has nothing here: its puddles land with gravity or without. In SS3D a pool lifts about half a metre off the floor where it lies and hangs there as if in stasis, stretching, wobbling and tearing into holes, with drops and specks loose round it and its shadow on the floor. It is only a look (owner, 2026-12-21: "some faked stasis liquid that just floats a bit instead of being super interactable"): the liquid stays on its tile, doesn't spread, and isn't pushed about by bodies. A new spill flies out in beads that slow down and hang where its pool hovers, over the floor under it. Drains stop, as nothing runs down one. A dried stain and ice stay down. When gravity comes back it all drops into the same puddles. Water looks like glass, and blood and oil are solid colour ([plan](../plans/zero-g-liquid.plan.md)).
- **Air is unaffected.** Losing gravity doesn't mean losing air: a body over the deck breathes the room's air as before.

An admin can turn the station's gravity on or off at once with the `gravity` command. Every generator is set to match: running at full charge, or empty with its breaker down. On a map with no generator, the command alone decides, until the round ends.

When the station's gravity comes on or goes off, everyone on the station feels a short screen shake and hears the alert (/tg/ `shake_everyone()`: `shake_camera(15, 1)` and `alert.ogg`). This doesn't happen when a generator spawns with the map or is removed with it.

## 3. The control panel

Opened by clicking the machine. It opens without power, as /tg/'s does (`INTERACT_MACHINE_OFFLINE`), so a crew can see why gravity is going. It has no ID lock: anyone who can reach it can use it, and it closes on anyone who moves out of reach or can't use their hand, knocked down for one. The UI bible draws it (gameplay, "Gravity generator") in power's colour.

| Part | Shows |
|---|---|
| Status chip | Whether the station has gravity from it ("Gravity on" or "Gravity off") and what comes next: it fails when the charge runs out, it comes on at full charge, or turn the breaker on |
| Gravity charge | The charge as a large number, /tg/'s Charge Mode as a tag beside it ("Fully charged" good, "Not charging" bad, "Charging" or "Discharging" average), and a bar from 0 to 100%: good from 70%, average from 30%, bad below. Under the bar, the time to full or empty: the charge moves 1% a second, so it's the charge itself |
| Power | The breaker, as an on/off switch, with what it does. Under it, the room's power: what the generator draws, or that the room's APC gives none, so a tripped breaker reads apart from a dead APC |

A broken generator shows "No data available" and its switch doesn't work (/tg/ `operational`).

## 4. The heavy field

While on, the generator holds a field of six times normal gravity within 2 tiles of its centre (/tg/ `gravity_field = new(src, 2, TRUE, 6)`). Because the machine fills the middle 3 × 3, that's the ring of tiles round it.

- **Crushing:** past 3 g a body takes 0.5 brute a second per g over 3, at most 1.5 a second (/tg/ `handle_high_gravity()`). At 6 g that's 1.5 brute a second, 3 every 2-second step, on a random body part.
- **Slow:** /tg/ adds `gravity - 1` to a mob's move delay. That leaves a running body about a sixth of its speed and a walking one under half. SS3D uses one factor for both: a body in the field keeps 30% of its speed.
- **Felt:** /tg/ shows nothing on screen in the field. SS3D warps the view of a body standing in it (owner, 2026-12-20). Stepping in slams the view. It then bulges and throbs with a racing heart, squeezes one way then the other, and greys and narrows at the edges, the way 6 g greys a pilot out. A ghost feels nothing.

## 5. Look and sound

- **Strips:** the pillars' glowing strips are lit while the generator is on or its charge is moving, and dark when it's off and idle (/tg/ `get_status()` `on` and `off` sprites).
- **The core:** /tg/ draws a core overlay over the middle by charge (`startup`, `idle`, `activating`, `activated` from 21%). SS3D shows it as a VFX in the middle of the three pillars, in /tg/'s green, that grows with the charge instead of stepping:
  - Dark up to 20%.
  - Three rings of light, nested and tumbling on their own axes, draw themselves in turn as the charge climbs. The outer ring starts first, and the inner one closes at full charge. Pulses run round each ring, and the whole set turns slowly.
  - A black hole forms at the centre as the charge climbs (owner, 2026-12-20). It has a black horizon with a thin ring of light at its edge, and a green disc swirling round it. The far side of the disc is bent up over the top of the hole, and the room behind it bends into a ring. A ring passing behind the hole goes out of sight.
  - While the charge falls, the rings flicker and the disc dims.
  - A green light grows with the charge.

- **Hum:** while it gives gravity, the generator plays /tg/'s `gravgen` loop. It starts with `grav_gen_start`, loops `grav_gen_mid1`, and plays `grav_gen_end` when gravity goes.
- **Pulse:** while charging or discharging, `empulse.ogg` plays at the generator three times in four, on every 4% of charge.
- **Alert:** `alert.ogg` with the shake, for everyone (§2).

## 6. Breaking and repair

In /tg/ the generator is indestructible, except that a devastating explosion (`ex_act` at `EXPLODE_DEVASTATE`) or a blob breaks it. A broken generator discharges and can't be switched on. It is repaired in four steps, each of which changes its sprite (`fix0` to `fix3`):

1. Screwdriver: "secure the screws".
2. Welder: "mend the damaged framework".
3. 10 plasteel: "add the plating".
4. Wrench: "secure the plating". It's whole again.

## Worked examples

- **The APC goes out.** The engine room's APC runs dry. The generator starts discharging: the panel says "Discharging" and the bar starts falling. The strips stay lit and the pulse sounds as it drops. 100 seconds later the station shakes, the alert sounds and everyone off magboots floats. An engineer in magboots walks in, gets the APC charged, and the generator charges back up. 100 seconds later gravity returns with another shake.
- **Sabotage.** A traitor turns the breaker off. Nothing seems to happen for 100 seconds, then gravity fails. Anyone who opens the panel sees the breaker off, "Discharging" and the time left, or "Gravity off" and "Turn the breaker on".
- **Standing too close.** An assistant leans on the running generator. They move at a crawl and take 1.5 brute a second until they step away.

## Integration notes

- Magboots and the jetpack: [armor](armor.md) §3 (EVA gear).
- Power, APC channels and room power: [electricity](electricity.md) §4.
- Damage: [health](health.md).
- The panel is drawn in the UI bible first (gameplay, "Gravity generator"), then built in the game as the other machine panels are ([main HUD](main-hud.md)).

## Out of scope for this pass

- **Breaking and repair (§6).** The four repair steps each need their own look of the machine (/tg/'s `fix0`–`fix3` sprites), and that art doesn't exist yet. Until it does, the generator is unbreakable. Breaking it without a way to repair it would leave a round without gravity for good.
- **The gravity generator blackout event** (/tg/ `/datum/round_event_control/gravity_generator_blackout`: empty, breaker off, gravity off at once; announced one time in three as "Gravnospheric anomalies"). It is specified as the gravity outage in `event-director.md` §5.
- **The admin "kickstart"** (full charge, breaker on, gravity on at once).
- **A generator mapped off** (§1, /tg/ `main/off`): every placed generator starts on and full.
- **The radiation pulse** /tg/ gives off as the generator charges, which waits on a station radiation model outside the supermatter.
- **Per-area gravity** (/tg/ `NO_GRAVITY` areas and `default_gravity`): the whole station shares one gravity.
- **Portable gravity generators** (/tg/ `portagrav`).
