# Bots — design document

> Status: active

Sets the rules for the station's simple robots: machines that do one chore on their own, and that no player plays unless an admin puts one in it ([observer.md](observer.md) §5). There are two: the **Cleanbot**, which finds mess and mops it (§3), and the **MULEbot**, which carries crates about the station for Cargo (§3a). Both follow /tg/station's (`code/modules/mob/living/basic/bots/`). A bot gets about the station much as a creature does ([npcs.md](npcs.md) §8, **Walking**), but **it is not a creature**: it follows its own rules, which are these (owner, 2026-12-17).

Where this doc is silent, /tg/station's bot is the default.

## 1. Design philosophy

**A helper, not a crew member.** A bot does its one chore slowly, and only near where it is. It doesn't replace the job it helps: a Janitor with a mop is quicker, sees further and goes where the bot can't.

**You can see what it's doing.** Its light says whether it's on, and it visibly works the floor when it cleans. It does nothing hidden.

**A machine.** It needs no air, can't be petted, doesn't heal on its own, and comes apart into what it was built from. You mend it with a welder.

## 2. What every bot does

- **Server-run**, as creatures are.
- **On and locked** from the start, as /tg/'s (`code/modules/mob/living/basic/bots/_bots.dm`).
- **The Cleanbot's controls are on its body.** With an empty hand, right-click it for **Switch on** or **Switch off**, **Lock controls** or **Unlock controls**, and **Patrol**; a plain empty-hand click switches it on or off. While the controls are locked only an ID with **Service or Science** access works them, and anyone else is told so. Unlocked, anyone can. /tg/ asks for janitor or robotics access (`cleanbot.dm` `req_one_access`); SS3D has no robotics access, so Science stands in for it.
- **Examine** says whether it is on, whether its controls are locked, and how damaged it is: in pristine condition; its parts look loose; its parts look very loose, below 30% (/tg/ `_bots.dm` `examine`).
- **It opens airlocks** its own access allows, as /tg/'s bots do (`code/game/machinery/doors/door.dm` `Bumped`). Its access is a Janitor's: public, maintenance and service doors. A bolted, welded, unpowered, electrified or firelocked door stops it, and so does an external airlock. Creatures still can't open doors ([npcs.md](npcs.md)).
- **It keeps working with nobody watching**, while it is on (/tg/ `RUN_WHILE_UNWATCHED`). With nobody in sight range it reacts a little later: it gets as far, but cleans a little slower. A switched-off bot stands where it is and does nothing.
- **Patrol** is on from the start: one Cleanbot, and patrol is a mode of it, switched with the **Patrol** verb. With patrol off, the bot stays put until it sees something to do. With patrol on and nothing to do, it walks the map's **patrol beacons**: to the nearest one first, then to the one that beacon names next, and so on (/tg/ `code/game/machinery/navbeacon.dm`). It cleans what it finds on the way and then carries on. A beacon it can't walk to is skipped for that one's next. On a map with no beacons it goes to a random spot it can reach within about 10 tiles, then another. /tg/ maps place two kinds of bot, one that patrols and one that doesn't; SS3D has the one (owner, 2026-12-18).
- **Its body** is walked over, not solid, and it rolls at about a walking pace. It has 40 health (/tg/'s 25, scaled as creatures' are, [npcs.md](npcs.md) §8). Weapons damage it, but stamina and knockdown do nothing to it (/tg/ `_bots.dm`). It throws sparks when it is damaged and when it is destroyed (/tg/ `_bots.dm`). Vacuum and bad air don't hurt it.
- **A welder repairs it.** After a moment's work a welder on a damaged bot gives back 16 of its 40 health (/tg/'s 10 of 25, `_bots.dm` `welder_act`). Anyone holding a welder can: /tg/ first makes you unlock the bot and unscrew its maintenance panel, and the Cleanbot has no panel here. The MULEbot has one, and asks for it (§3a).
- **Destroyed, it leaves no body**: it drops the parts it was built from. Gibbed, it does the same, with no blood: a
  machine's gibs are its parts and sparks (/tg/ `get_gibs_type` gives robots robot debris). Dusted, it leaves only ash
  and none of its parts, as /tg/ makes dusting worse than a gib.
- **A player in one** drives it at its own speed and through the doors its access opens. Its cleaning and patrol wait until they leave.
- **A station runs 60 at most.** Past that a build is refused before it starts, with nothing used up, and so is an admin's or a map's. /tg/ has no limit; ours keeps the server running, as a few hundred bots brought it to a stop (stress test, 2026-12-27). Broken bots make room, and bots don't take a hostile creature's place in the station's count.

## 3. The Cleanbot

- **What it cleans:** every liquid on the floor that stains it or stays on it: blood (pools, drips and footprints, and what a mop leaves behind), vomit, urine, feces, oil, welding fuel and soda. **Not water or space lube:** /tg/ treats those as a wet floor, not as mess (`cleanbot.dm` `cleanable_decals`). Not items: glass shards and litter stay for a person.
- **A tile with any mess is cleaned whole**, water and all, as the mop does ([cleaning.md](cleaning.md) §3). It leaves alone a tile where water or lube stands above a thin film, so it can't pump out a flood, and it won't touch liquid that is burning. A deep pool of blood or oil is still mess.
- **It looks** every 3 s, 5 tiles around, for mess it can see and get to by a route no longer than 15 tiles (/tg/ `cleanbot.bt.json`). It cleans its own tile or any of the eight around it, though never through a wall, a window or a shut door, so it reaches under a counter or a locker from beside it.
- **It gets onto the tile first.** It drives to the middle of the mess's tile before it starts, or to the middle of a tile beside it when it can't stand on that one. If something is in the way there, it gives up on the middle after a couple of seconds and cleans from where it got (owner, 2026-12-17).
- **Cleaning takes 2 s** a tile (/tg/ `cleanbot.dm`, the `cleaner` component). **It cleans dry:** no wet floor, no water and no charge used (/tg/ `code/datums/components/cleaner.dm`). Splatter on the walls beside the tile goes too, as with a mop. It makes no sound as it works, like /tg/'s.
- **Mess it can't get to** is left alone for 3 minutes (/tg/ `cleanbot_ai.dm`). Two bots don't head for the same tile.
- **Destroyed**, it drops a bucket and a proximity sensor, and half the time the robot arm (/tg/ `_bots.dm` and `cleanbot.dm` `explode()`).

## 3a. The MULEbot

/tg/'s `mulebot.dm`. It takes a crate from Cargo to a **delivery beacon**, puts it down there and comes home. It fills one tile, so it goes through any door a person can drag a crate through.

- **Loading.** Drag a crate up to it and click it, or let it find one: **Auto-pickup** takes the crate beside its beacon when it arrives empty. The crate rides on its bed, shut, where everyone can see it, and nobody can open or drag it until it is down. It takes supply crates and nothing else, unless someone has cut its load check wire: then it takes anything loose that can be dragged, but never what somebody could sit in.
- **Its trips.** It is told a destination and **Go**. There it puts the crate down on the beacon's drop side, or beside itself when that tile is taken, says so on the Supply channel (**Report delivery**) and goes home (**Auto-return**). The beacon it starts the round on or next to is its home, and both can be changed. While its way is blocked it sighs, then buzzes, and keeps trying; its screen then says *Blocked*, or *Unreachable* when there is no way there at all, or none within /tg/'s 200 tiles.
- **Its controls** are on its own screen: click it with an empty hand. It starts locked. A Cargo or Science ID swiped on it locks and unlocks it, with its maintenance hatch shut (Science stands in for /tg/'s robotics); locked, the screen shows only the charge and the load. **From afar** the BotKeeper app gives the same orders, by the device's ID card ([pda.md](pda.md) §3), and changes its number.
- **Its doors** are Cargo's: public, maintenance and Cargo doors.
- **Its cell**, an upgraded one as in /tg/, sits behind its maintenance hatch, and driving drains it. A screwdriver opens the hatch once its controls are unlocked, which switches it off; a crowbar then takes the cell out, and a charged one goes in by hand. An empty one stops where it is.
- **Its wires**, behind the same hatch ([hacking-interface.md](hacking-interface.md)), are /tg/'s nine: two for power, obstacle avoidance, the load check, two motors, and the radio's receiver, transmitter and beacon wires. Either power wire cut switches it off. One motor wire cut makes it faster, and both stop it. The receiver cut, it doesn't hear the app; the transmitter cut, it reports nothing; the beacon cut, it can't be sent anywhere new.
- **It is careful around people** and waits for them. **With the avoidance wire cut it isn't**: it knocks down whoever it meets for 8 s, and drives over anyone lying in its way, which hurts.
- **It goes round furniture**, tables and chairs too: it fills its tile, and its crate stands taller than a table. Only what lies flat on the floor (vents, pads, conveyor belts) does it drive over. /tg/'s is stopped by tables as well, but drives through chairs, which aren't dense there; in 3D it would be seen passing through them (`vision.md` §3).
- **Its body** is solid. It has /tg/'s 50 health, takes half of a blow and seven tenths of a burn, and a welder gives back 10 with the hatch open. Destroyed, it puts down its load and, half the time, leaves a robot arm; its cell is lost with it (/tg/ `_bots.dm` `explode()`, `mulebot.dm` `Destroy()`).

**Delivery beacons** are the mapper's (the map editor's **Scripts → Patrol** list): a name and the side the load is put down on. The crew can't build or move one.

**Not here, against /tg/:** a player or a ghost can't become one by a posibrain or a haunting, no person rides on it, it leaves no blood trail, and the plastic flaps only it could pass don't exist yet. It unloads also with **Report delivery** off, where /tg/'s forgets to.

## 4. Building and placing one

Built by hand ([crafting.md](crafting.md) §2a) from three parts at once. /tg/ builds it in two steps through a half-built assembly (`code/modules/mob/living/simple_animal/bot/construction.dm`); SS3D has no such item (owner, 2026-12-18):

| On | Use | Time | Gives | /tg/ precedent |
|---|---|---|---|---|
| Empty bucket (right-click it, **Build Cleanbot**) | A proximity sensor and a robot arm in a hand, carried or lying within about 2 m | 4 s | Cleanbot | `code/modules/reagents/reagent_containers/cups/_cup.dm`; `construction.dm` |

The 4 s is SS14's two 2 s steps added up (`Resources/Prototypes/Recipes/Crafting/Graphs/bots/cleanbot.yml`). The verb shows only when the bucket is empty and both parts are to hand; the parts count whether you hold them, carry them (a pocket, a worn backpack, a bag inside it) or they lie within reach, but not in a locker or crate, or in someone else's hands. A bucket with anything in it is refused: empty it first. /tg/ keeps the filled bucket inside the bot; SS3D won't destroy what's in it. The bucket, sensor and arm are used up, and the new Cleanbot stands where the bucket lay, or at your feet if you held it, **on and locked**, even if you can't unlock it, and **patrolling**.

**Why a builder can be locked out.** /tg/ does the same. The finished bot is made with `new()` (`code/modules/mob/living/simple_animal/bot/construction.dm`, cleanbot assembly), which keeps the default `bot_access_flags = BOT_COVER_LOCKED` (`_bots.dm`). While it is locked, `allowed()` checks the bot's `req_one_access` (janitor or robotics), and `ui_act` refuses every control, power and patrol included, to anyone else. An assistant who builds one in /tg/ can't switch it off either; they need a Janitor, a roboticist or a silicon. In /tg/ a roboticist usually builds bots, so this rarely comes up there. Here an assistant or a Cargo tech with the crate's parts is more likely to build one. We keep /tg/'s rule anyway: an unlocked bot would be open to anyone who walks past.

**Parts.** Cargo sells **Cleanbot parts**: four proximity sensors and two robot arms for 600 credits, in a crate locked to Science (its orderer can open it too). /tg/'s robotics pack sells sensors and cleanbot assemblies (`code/modules/cargo/packs/science.dm`); ours ships arms because SS3D has nothing that prints them. Buckets are already on the station.

**The MULEbot isn't built, it is ordered:** Cargo's **MULEbot crate**, 800 credits (/tg/ `code/modules/cargo/packs/service.dm`). It is delivered beside its crate, awake and locked.

**Mappers** place both bots in the map editor ([creative-mode.md](creative-mode.md) §2), one entry each, with the **patrol beacons** the Cleanbot walks between and the **delivery beacons** the MULEbot serves. They are there when the round starts. **Admins** can spawn one and clear it away as they do creatures ([npcs.md](npcs.md) §7).

## 5. Worked examples

- **A fight in the hallway.** The Cleanbot walking its beacons past the bar rolls round the corner, sees the blood, and mops it a tile at a time without leaving the floor wet. Security, who wanted to follow that trail, unlocks it with a Science card or breaks it.
- **Building one.** A crew member orders Cleanbot parts, gets the crate out, picks up an empty bucket with the sensor and the arm beside it, right-clicks the bucket and chooses **Build Cleanbot**. It starts at once, locked and on patrol: without the access to unlock it, they can't switch it off, as in /tg/ (§4). A Janitor or a scientist swipes it open for them.
- **A flooded toilet.** Someone bleeds into it. The Cleanbot sees blood under a span of standing water and leaves the tile alone. That's a job for a drain or a Janitor.

## 6. Integration notes

- [cleaning.md](cleaning.md): the mop and its wet floor are unchanged. The Cleanbot is the one cleaner that leaves the floor dry.
- [npcs.md](npcs.md): creatures and their rules, which bots don't follow.
- [crafting.md](crafting.md) §2a: how hand assembly works.
- [creative-mode.md](creative-mode.md) §2: placing things on a map; §4: the Patrol view.

## 7. Out of scope for this pass

Emag and EMP (SS3D has neither), a pAI in a bot, a player choosing to become one ([observer.md](observer.md) §9), the Cleanbot's own control panel screen, summoning a bot from the BotKeeper app, the knife, cleaning up pests, trash and graffiti, speech and radio, saluting and naming officers, renaming, a switch to ignore blood, building or moving beacons in a round (only the map editor places them), dragging a bot, and every other bot (medibot, floorbot, securitron).
