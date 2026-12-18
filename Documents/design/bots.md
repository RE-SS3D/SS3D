# Bots — design document

> Status: draft

Sets the rules for the station's simple robots: machines that do one chore on their own and that no player plays. The first is the **Cleanbot**, which finds mess and mops it, as /tg/station's does (`code/modules/mob/living/basic/bots/cleanbot/`). A bot gets about the station much as a creature does ([npcs.md](npcs.md) §8, **Walking**), but **it is not a creature**: it follows its own rules, which are these (owner, 2026-12-17).

Where this doc is silent, /tg/station's bot is the default.

## 1. Design philosophy

**A helper, not a crew member.** A bot does its one chore slowly, and only near where it is. It doesn't replace the job it helps: a Janitor with a mop is quicker, sees further and goes where the bot can't.

**You can see what it's doing.** Its light says whether it's on, and it visibly works the floor when it cleans. It does nothing hidden.

**A machine.** It needs no air, can't be petted, doesn't heal on its own, and comes apart into what it was built from. You mend it with a welder.

## 2. What every bot does

- **Server-run**, as creatures are.
- **On and locked** from the start, as /tg/'s (`code/modules/mob/living/basic/bots/_bots.dm`).
- **Its controls are on its body.** With an empty hand, right-click it for **Switch on** or **Switch off**, **Lock controls** or **Unlock controls**, and **Patrol**; a plain empty-hand click switches it on or off. While the controls are locked only an ID with **Service or Science** access works them, and anyone else is told so. Unlocked, anyone can. /tg/ asks for janitor or robotics access (`cleanbot.dm` `req_one_access`); SS3D has no robotics access, so Science stands in for it.
- **Examine** says whether it is on, whether its controls are locked, and how damaged it is: in pristine condition; its parts look loose; its parts look very loose, below 30% (/tg/ `_bots.dm` `examine`).
- **It opens airlocks** its own access allows, as /tg/'s bots do (`code/game/machinery/doors/door.dm` `Bumped`). Its access is a Janitor's: public, maintenance and service doors. A bolted, welded, unpowered, electrified or firelocked door stops it, and so does an external airlock. Creatures still can't open doors ([npcs.md](npcs.md)).
- **It keeps working with nobody watching**, while it is on (/tg/ `RUN_WHILE_UNWATCHED`). A switched-off bot stands where it is and does nothing.
- **Patrol** is off at first, and the bot stays put until it sees something to do. With patrol on and nothing to do, it walks the map's **patrol beacons**: to the nearest one first, then to the one that beacon names next, and so on (/tg/ `code/game/machinery/navbeacon.dm`). It cleans what it finds on the way and then carries on. A beacon it can't walk to is skipped for that one's next. On a map with no beacons it goes to a random spot it can reach within about 10 tiles, then another.
- **Its body** is walked over, not solid, and it rolls at about a walking pace. It has 40 health (/tg/'s 25, scaled as creatures' are, [npcs.md](npcs.md) §8). Weapons damage it, but stamina and knockdown do nothing to it (/tg/ `_bots.dm`). It throws sparks when it is damaged and when it is destroyed (/tg/ `_bots.dm`). Vacuum and bad air don't hurt it.
- **A welder repairs it.** After a moment's work a welder on a damaged bot gives back 16 of its 40 health (/tg/'s 10 of 25, `_bots.dm` `welder_act`). Anyone holding a welder can: /tg/ first makes you unlock the bot and unscrew its maintenance panel, and SS3D's bots have no panel.
- **Destroyed, it leaves no body**: it drops the parts it was built from.
- **Nothing limits how many** there are but the parts, and they don't take a hostile creature's place in the station's count.

## 3. The Cleanbot

- **What it cleans:** every liquid on the floor that stains it or stays on it: blood (pools, drips and footprints, and what a mop leaves behind), vomit, urine, feces, oil, welding fuel and soda. **Not water or space lube:** /tg/ treats those as a wet floor, not as mess (`cleanbot.dm` `cleanable_decals`). Not items: glass shards and litter stay for a person.
- **A tile with any mess is cleaned whole**, water and all, as the mop does ([cleaning.md](cleaning.md) §3). It leaves alone a tile where water or lube stands above a thin film, so it can't pump out a flood, and it won't touch liquid that is burning. A deep pool of blood or oil is still mess.
- **It looks** every 3 s, 5 tiles around, for mess it can see and get to by a route no longer than 15 tiles (/tg/ `cleanbot.bt.json`). It cleans its own tile or any of the eight around it, though never through a wall, a window or a shut door, so it reaches under a counter or a locker from beside it.
- **It gets onto the tile first.** It drives to the middle of the mess's tile before it starts, or to the middle of a tile beside it when it can't stand on that one. If something is in the way there, it gives up on the middle after a couple of seconds and cleans from where it got (owner, 2026-12-17).
- **Cleaning takes 2 s** a tile (/tg/ `cleanbot.dm`, the `cleaner` component). **It cleans dry:** no wet floor, no water and no charge used (/tg/ `code/datums/components/cleaner.dm`). Splatter on the walls beside the tile goes too, as with a mop. It makes no sound as it works, like /tg/'s.
- **Mess it can't get to** is left alone for 3 minutes (/tg/ `cleanbot_ai.dm`). Two bots don't head for the same tile.
- **Destroyed**, it drops a bucket and a proximity sensor, and half the time the robot arm (/tg/ `_bots.dm` and `cleanbot.dm` `explode()`).

## 4. Building and placing one

Built by hand assembly ([crafting.md](crafting.md) §2a), as /tg/'s is:

| On | Use | Time | Gives | /tg/ precedent |
|---|---|---|---|---|
| Empty bucket | Proximity sensor | 2 s | Incomplete cleanbot assembly | `code/modules/reagents/reagent_containers/cups/_cup.dm` |
| Incomplete cleanbot assembly | Robot arm | 2 s | Cleanbot | `code/modules/mob/living/simple_animal/bot/construction.dm` |

The times are SS14's (`Resources/Prototypes/Recipes/Crafting/Graphs/bots/cleanbot.yml`). A bucket with anything in it is refused: empty it first. /tg/ keeps the filled bucket inside the bot; SS3D won't destroy what's in it. The new Cleanbot stands where the assembly lay, or at your feet if you held it, **on and locked**, even if you can't unlock it. An assembly can't be taken apart.

**Parts.** Cargo sells **Cleanbot parts**: four proximity sensors and two robot arms for 600 credits, in a crate locked to Science (its orderer can open it too). /tg/'s robotics pack sells sensors and cleanbot assemblies (`code/modules/cargo/packs/science.dm`); ours ships arms because SS3D has nothing that prints them. Buckets are already on the station.

**Mappers** place Cleanbots in the map editor, patrolling or not ([creative-mode.md](creative-mode.md) §2), as /tg/ maps have both, and the **patrol beacons** they walk between. One is there when the round starts. Firststation and classic-ministation ship with a patrol loop round their hallways (owner, 2026-12-17), kept honest by `ShippedMapPatrolScenarios`; the legacy ministation, kept for tests, has none. **Admins** can spawn them and clear them away as they do creatures.

## 5. Worked examples

- **A fight in the hallway.** The Cleanbot walking its beacons past the bar rolls round the corner, sees the blood, and mops it a tile at a time without leaving the floor wet. Security, who wanted to follow that trail, unlocks it with a Science card or breaks it.
- **Building one.** A crew member orders Cleanbot parts, gets the crate out, puts a sensor in an empty bucket and adds an arm. It starts at once and locked: without the access to unlock it, they can't switch it off.
- **A flooded toilet.** Someone bleeds into it. The Cleanbot sees blood under a span of standing water and leaves the tile alone. That's a job for a drain or a Janitor.

## 6. Integration notes

- [cleaning.md](cleaning.md): the mop and its wet floor are unchanged. The Cleanbot is the one cleaner that leaves the floor dry.
- [npcs.md](npcs.md): creatures and their rules, which bots don't follow.
- [crafting.md](crafting.md) §2a: how hand assembly works.
- [creative-mode.md](creative-mode.md) §2: placing things on a map; §4: the Patrol view.

## 7. Out of scope for this pass

Emag and EMP (SS3D has neither), a player or pAI taking over a bot, a control panel screen and remote control from a PDA, the knife, cleaning up pests, trash and graffiti, speech and radio, saluting and naming officers, renaming, a switch to ignore blood, building or moving patrol beacons in a round (only the map editor places them), dragging a bot, and every other bot (medibot, floorbot, securitron).
