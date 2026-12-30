# NPCs, hostile fauna, pets and vermin — design document

> Status: active

Sets the rules for creatures the server controls. A creature is not a crew member: it has no job and no inventory, and no player plays it unless an admin puts one in it (`observer.md` §5). Bots, the simple robots such as the Cleanbot, are not creatures and follow their own rules ([bots.md](bots.md)); fire does not burn them. Some creatures hunt the crew; others only live on the station, like a pet or vermin (§8). The hostile ones exist to make the station more dangerous. Other threats in a round come from a player or from the station itself (a breach, a fire, a blast). Hostile fauna is a third kind: something that hunts the crew on its own, so a quiet shift can still turn into a fight and a playtest has a reason to pick up a weapon. §3–§6 describe hostile creatures; §8 says what changes for pets and vermin. The first creature is SS13's **space carp** (/tg/ `code/modules/mob/living/basic/space_fauna/carp/carp.dm`). Later creatures (slimes, xenos) reuse these rules.

## 1. Design philosophy

**A creature plays by the crew's rules.** It sees what a player standing there would see, it can't walk through walls or closed airlocks, it bleeds the same damage into a body that a knife would, and the weapons that hurt a person hurt it. A player should be able to predict a carp from what they already know about the station: close the airlock before it sees you and it stays out, run and you get away, shoot it and it dies.

**Readable before it's dangerous.** A carp turns and comes for you when it spots you, and its bite has a short wind-up. It makes no sound on spotting you, as in /tg/ (owner, 2026-12-12). You should know you're being hunted before the second bite.

**Server-run, no prediction.** Creatures are decided entirely by the server and shown to clients as they are. Nothing about a creature is predicted on a client (`networking.md`).

## 2. What a creature is

- A creature has **health** as one pool, not the crew's body zones and organs (`health.md` does not apply to it). It dies when the pool is empty.
- It has **stamina**. Stamina damage that empties the pool, or a hit that would knock a person down, **stuns** it for a few seconds: it stops, sinks a little and can't act. Right after a stun it can't be stunned again for 3 s. Precedent: SS14 `Resources/Prototypes/Entities/Mobs/NPCs/carp.yml` (`Stamina`, `baseCritThreshold: 100`); /tg/ carp also have stamina (`carp.dm` `max_stamina`).
- It **heals**: 6 s after the last hit that hurt it, it regains health steadily, a full carp's worth in about 12 s (/tg/ `code/datums/components/regenerator.dm`: 2 of a carp's 25 a second, scaled to SS3D's 40). A stamina-only hit doesn't put healing off. No glow yet; examine shows the health band rising.
- Its **corpse** stays where it died until the round ends, except a rat's, which becomes a small item (§8). It falls to the floor under gravity, and stays where it is in space. A corpse blocks nothing: not people, not shots, not sight. It can be dragged away like a crate (owner, 2026-12-11); a living carp can't. /tg/ keeps the dead carp (`icon_dead`).

## 3. Perceiving and choosing a target

- A creature notices a living person it can **see** within **7 tiles** (/tg/ `code/datums/ai/generic_behaviors/acquire_target.dm`, `vision_range = 7`). Seeing follows player sight: walls and closed doors block it, windows don't. Carp see in the dark (SS14 `MobNightVision`).
- **Who counts:** anyone alive and conscious, including someone Downed. A person in Critical or dead is not a target, so a carp that crits you leaves you to bleed out and moves on. Precedent: /tg/ basic targeting only takes conscious targets (`code/datums/ai/basic_mobs/targeting_strategies/basic_targeting_strategy.dm`); SS3D's Downed is conscious (`health.md`).
- A person hidden in a locker is not a target.
- It picks the **nearest** target and **keeps it** until the target stops counting, gets more than 14 tiles away, or is lost (/tg/ `acquire_target.dm`, `BB_CURRENT_TARGET`). Lost from sight, it goes to where it last saw the target, looks for a few seconds, then gives up.
- **Fleeing:** at half its health or below, a carp breaks off and swims about 9 tiles away (or as far as it can get) from whoever it hunted, or from where the last hit came from, and drifts there while it heals. It bites no one and picks no new target meanwhile. Once whole, it goes back for the same person if they still count (/tg/ `code/datums/elements/ai_flee_while_injured.dm`, `DEFAULT_BASIC_FLEE_DISTANCE`). So a carp you hurt but don't finish comes back.
- **Hit from afar:** a creature with no target that is hurt by someone within 14 tiles goes to look where the attack came from. Shoot it from further away and it doesn't react.

## 4. Moving

- Carp **fly**. They hover at about chest height, pass over tables and other low furniture, and swim through space and vacuum unharmed (/tg/ `simple_flying`, `TRAIT_SPACEWALK`, `habitable_atmos = null`). Wind and gravity don't move them.
- They **can't open doors**. A carp in a doorway keeps the airlock from closing on it, like a person does. /tg/ carp have no door-opening behaviour.
- **They bite through what's in the way** (owner, 2026-12-12). A carp after someone, in sight or where it last saw them, bites through a closed door or a window when there's no open way to them. It takes a way round of up to about 20 tiles rather than break anything. A wandering carp leaves doors alone, and nothing breaks walls or girders. A glass pane on a tile's side (`construction.md` §7) is bitten through like a window (owner, 2026-12-25; not built yet: for now a pane stops a carp). Bites to break, from /tg/'s `obj_damage` 50 against each target's integrity and melee armour (`carp.dm` `allowed_obstacle_targets`, `attack_obstacles.dm`): an airlock 9, a firelock 7, a window 2, a reinforced window 8. One bite every 2 s. Once a window's glass is gone, its empty frame doesn't stop a carp: it swims through, as the air does (owner, 2026-12-12). A person still can't climb through one. A broken window or door lets the air out like any breach. Furniture is never in a carp's way: it flies over it.
- **Speed:** a carp cruises at 2.5 m/s and chases at 3.5 m/s (SS14 `carp.yml`, `MovementSpeedModifier`). A person running without a weapon drawn outruns one; a person backing off in combat stance doesn't. You choose between fighting and fleeing.
- Carp are solid: they block people and each other. At most one fits a tile's space, as in /tg/, so a swarm rings its victim or queues in a corridor.
- With nothing to hunt, a carp drifts around nearby.

## 5. Attacking

- A carp **bites** a target within reach, with a short wind-up and a 1.5 s cooldown (/tg/ `carp.dm`, `melee_attack_cooldown`).
- The bite is a **slashing wound** the same size as a kitchen knife's: it bleeds, armour reduces it, and it causes shock like any other hit (`combat.md`, `health.md`). It hits the chest, arms or legs, never the head. It does not knock down or drain stamina. Precedent: SS14 bite `Blunt 5 + Slash 7`, mapped the way SS3D maps SS14 weapon damage.
- It can't bite a person through a window or a wall: it breaks the window first (§4).
- The bitten person hears and feels it as any hit. No line of text: the lunge says it. A teeth chip pulses in the alert stack for a moment and fades (`main-hud.md` §9); hovering it in time reads "You were bitten by a space carp".

## 6. Killing a creature

- Every melee weapon, fists included, and every gun hurts it. A shot or swing hits whatever it reaches first, so a carp between you and a crewmate takes the bullet.
- A blast hurts it, and a strong one bursts it, alive or dead: force 100 on its tile, about a C4 one tile away (`explosives-destruction.md` §5).
- A taser or stun baton stuns it (§2) but doesn't kill it.
- Fire burns it: a tile whose gas is alight, burning liquid on the floor, and napalm, which sticks to it as it does to a
  person (owner, 2026-12-23). Heat without flame, cold, vacuum and pressure don't hurt a carp.
- **Gibbed**, a creature bursts as a person does (`health.md` §4), scaled to its size: its blood stands in its shape and
  falls, chunks and drops fly and blood pools on the floor, but a rat's burst is a few drops and a carp's about half a
  person's. It has no organs or limbs to throw, and leaves no corpse (/tg/ `living/proc/gib`, generic gibs). **Dusted**,
  it leaves a pile of ash. A strong blast or an admin gibs one;
  only an admin dusts one (`admin-tools.md` §5).

## 7. Admin control

Admins can spawn creatures in front of themselves, alive or as a ghost, kill, gib or dust one, and remove every creature at once (`admin-tools.md` §5, "spawn an item or creature"). Spawns are logged. A server caps how many living creatures exist at once.

**On the map.** A map maker can place a creature in the map editor (`creative-mode.md` §2), as /tg/ maps do. It is there when the round starts, and doesn't come back that round once it is dead. Deleting the marker removes the creature. While an admin has the round paused in the editor, creatures hold still, so they can't attack whoever is building. Sandbox players can't place them (`sandbox-server.md` §5).

## 8. Pets and vermin

Walking creatures that aren't there to hunt anyone. **Ian** is the station's corgi and **rats** are its vermin; an admin can also bring in a **hostile rat**, which hunts like a small, slow carp (/tg/ `code/modules/mob/living/basic/pets/dog/corgi.dm` `/mob/living/basic/pet/dog/corgi/ian`; `code/modules/mob/living/basic/vermin/mouse.dm` `/mob/living/basic/mouse` and `/mouse/rat`). Rats play the part /tg/ gives mice.

**Where they come from.** A map maker places them, and an admin spawns them, as for the carp (§7). There's no Head of Personnel yet, so Ian lives wherever the map puts him. A generic **corgi** is the same dog without the name. Rats, Ian and corgis don't count toward the hostile creatures' cap (§7); how many a server can afford is measured, not guessed (owner, 2026-12-12).

**Walking.** They walk on floors and never step into space or through an empty window frame. They can't open doors, but they can slip through one someone holds open. They go round lockers, crates, canisters, counters and machines, including one dragged into the way, and under tables, chairs and beds: a table in 3D is open underneath, where /tg/'s tile isn't (`vision.md` §3). A diner booth is solid to the floor, so they go round it (owner, 2026-12-30). Walkers don't bite through doors or windows. Ian never settles in a doorway, so he doesn't keep an airlock open by idling in it.

**Ian** potters about: mostly he stands, now and then he takes a step or chases his tail, and once in a while he barks (/tg/ `code/datums/ai/dog/dog_bt.dm` `idle_dog`). He is solid, like a person, and holds an airlock open while he stands in it. Clicking him in help with an empty hand **pets** him: everyone nearby sees it, a heart pops up, and he often woofs (/tg/ `pet_bonus`). Hurting him makes him yelp and run off from whoever hurt him, about 9 tiles, a little slower than a person runs so he can be caught, and then potter about again; he never bites back (owner, 2026-12-12; /tg/'s dog doesn't retaliate, and `DEFAULT_BASIC_FLEE_DISTANCE` is 9). Hitting him unarmed reads as a kick.

**Rats** scurry about at random and run from anyone who comes within 3 tiles, much faster than a person can run: you corner one or shoot it (/tg/ `BB_BASIC_MOB_FLEE_DISTANCE` 3; SS14 `MobMouse` speed). They aren't solid: you walk over them and they squeak, and several fit a tile (/tg/ `density = FALSE`, `on_entered`). Any hit kills one. A dead rat becomes a **dead rat**, a tiny item you can pick up, pocket or bin (/tg/ `/obj/item/food/deadmouse`); it isn't food.

**Hostile rats** hunt like a carp (§3, §5) at 3.5 m/s, so a running person gets away. They bite a standing person's legs, or anywhere on someone lying Downed, for a small slashing wound (SS14 `MobRatServant` Slash 5 + Piercing 3). They don't flee when hurt. A hostile rat is drawn bigger than a rat, so players can tell which one will bite before it charges and which corpse stays (/tg/ draws `/mouse/rat` with its own rat sprite, not the mouse's; vision §3).

**Health.** Sizes are /tg/'s, scaled as the carp's (§2): Ian 32, a rat 8, a hostile rat 24. None of them heal on their own. A taser or a baton stuns them like a carp; two baton hits kill a rat. Unlike the carp, they need air: in vacuum, in fire or in air bad enough to set off an air alarm they lose /tg/'s 1 health a second (scaled), so a rat in a breach dies in about 5 s and Ian in about 20 s (/tg/ `basic.dm` `habitable_atmos`, `unsuitable_atmos_damage`). A corgi's corpse stays and can be dragged, like a carp's.

## Worked examples

**Carp in the corridor.** An engineer walks into a corridor where an admin spawned two carp. One spots her at six tiles and turns toward her. She draws a wrench and backs off, but in combat stance she's slower than the carp, which bites her arm. She turns and runs, outpaces both, and gets an airlock shut behind her. The carp start biting at it: nine bites, about 18 seconds, before it gives. She uses them to reach security.

**Security with a taser.** An officer tases a charging carp. It stops dead and sinks; he gets two baton hits in before it recovers. It can't be tased again straight away, so he finishes it with his pistol. The corpse drops to the floor, and the next person walks over it.

**Through the window.** A carp in space sees the crew through a window. It bites the glass, which breaks on the second bite and starts venting the room, and it swims in through the empty frame on the wind.

**Wounded.** A chef stabs a carp twice with a kitchen knife. It turns tail and swims off down the corridor. She doesn't follow it; twenty seconds later it's back, whole.

## Integration notes

- `combat.md`: creatures are a second kind of target for the same weapons; a hit resolves to whatever the swing or shot reaches first.
- `health.md`: a bite is an ordinary brute hit on a person. A creature's own health is a pool and is not part of the health model.
- `observer.md` §5: an admin can put a player in a creature. They move at its speeds and bite with its bite, wind-up and damage, and it hunts, flees and wanders no more until they leave. A door that asks for no access opens for them, as /tg/ `bumpopen`; other creatures still wait for someone to open one. Ghost roles (§9 there) may later let a player choose one.
- `event-director.md` §5: a migrating school heads for a window near people, awake with nobody by, and hunts whoever it sees on the way; the carp migration (/tg/ `code/modules/events/carp_migration.dm`) and the vent infestation bring creatures in mid-round.
- `armor.md`: armour reduces a bite like any brute hit.

## Out of scope for this pass

- Smashing tables, lockers, vending machines and the other furniture on /tg/'s list: a flying carp goes over them, so they are never in its way.
- The glow /tg/ shows while a carp heals.
- Carp rifts and teleporting, taming and riding, eating, megacarp, and magicarp.
- Butchering a corpse, picking it up or putting it in a container.
- Thrown objects hurting a creature.
- Onlookers' lines about a bite, and speech. Ian's barks and a rat's squeak are in (§8); other idle sounds are not.
- Creatures that open doors or use items.
- Airlocks crushing a creature: a door closing on one pushes it out of the doorway instead.
- Rats chewing cables. It comes with cutting and laying cable in the round (`electricity.md` §2), so an engineer can mend what a rat breaks (/tg/ `mouse.dm` `try_bite_cable`, `minor_mapping.dm` roundstart mice on exposed wires).
- Picking up or holding a living creature (/tg/ `can_be_held`), pet commands, taming, fetch and tricks, breeding, Ian's hats and collar, the regal rat.
- Wind pushing a walking creature.
