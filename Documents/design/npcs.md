# NPCs & hostile fauna — design document

> Status: draft

Sets the rules for creatures the server controls. A creature is not a crew member: no player plays it, it has no job, mind or inventory, and it exists to make the station more dangerous. Until now every threat in a round came from a player or from the station itself (a breach, a fire, a blast). Hostile fauna adds a third kind: something that hunts the crew on its own, so a quiet shift can still turn into a fight and a playtest has a reason to pick up a weapon. The first creature is SS13's **space carp** (/tg/ `code/modules/mob/living/basic/space_fauna/carp/carp.dm`). Other creatures (mice, pets, slimes, xenos) reuse these rules later.

## 1. Design philosophy

**A creature plays by the crew's rules.** It sees what a player standing there would see, it can't walk through walls or closed airlocks, it bleeds the same damage into a body that a knife would, and the weapons that hurt a person hurt it. A player should be able to predict a carp from what they already know about the station: close the airlock and it stays out, run and you get away, shoot it and it dies.

**Readable before it's dangerous.** A carp announces itself when it spots you, and its bite has a short wind-up. You should know you're being hunted before the second bite.

**Server-run, no prediction.** Creatures are decided entirely by the server and shown to clients as they are. Nothing about a creature is predicted on a client (`networking.md`).

## 2. What a creature is

- A creature has **health** as one pool, not the crew's body zones and organs (`health.md` does not apply to it). It dies when the pool is empty.
- It has **stamina**. Stamina damage that empties the pool, or a hit that would knock a person down, **stuns** it for a few seconds: it stops, sinks a little and can't act. Right after a stun it can't be stunned again for 3 s. Precedent: SS14 `Resources/Prototypes/Entities/Mobs/NPCs/carp.yml` (`Stamina`, `baseCritThreshold: 100`); /tg/ carp also have stamina (`carp.dm` `max_stamina`).
- Its **corpse** stays where it died until the round ends. It falls to the floor under gravity, and stays where it is in space. A corpse blocks nothing: not people, not shots, not sight. /tg/ keeps the dead carp (`icon_dead`).

## 3. Perceiving and choosing a target

- A creature notices a living person it can **see** within **7 tiles** (/tg/ `code/datums/ai/generic_behaviors/acquire_target.dm`, `vision_range = 7`). Seeing follows player sight: walls and closed doors block it, windows don't. Carp see in the dark (SS14 `MobNightVision`).
- **Who counts:** anyone alive and conscious, including someone Downed. A person in Critical or dead is not a target, so a carp that crits you leaves you to bleed out and moves on. Precedent: /tg/ basic targeting only takes conscious targets (`code/datums/ai/basic_mobs/targeting_strategies/basic_targeting_strategy.dm`); SS3D's Downed is conscious (`health.md`).
- A person hidden in a locker is not a target.
- It picks the **nearest** target and **keeps it** until the target stops counting, gets more than 14 tiles away, or is lost (/tg/ `acquire_target.dm`, `BB_CURRENT_TARGET`). Lost from sight, it goes to where it last saw the target, looks for a few seconds, then gives up.
- **Hit from afar:** a creature with no target that is hurt by someone within 14 tiles goes to look where the attack came from. Shoot it from further away and it doesn't react.

## 4. Moving

- Carp **fly**. They hover at about chest height, pass over tables and other low furniture, and swim through space and vacuum unharmed (/tg/ `simple_flying`, `TRAIT_SPACEWALK`, `habitable_atmos = null`). Wind and gravity don't move them.
- They **can't open doors**. A closed airlock is a wall to a carp; an open one isn't. A carp in a doorway keeps the airlock from closing on it, like a person does. /tg/ carp have no door-opening behaviour.
- **Speed:** a carp cruises at 2.5 m/s and chases at 3.5 m/s (SS14 `carp.yml`, `MovementSpeedModifier`). A person running without a weapon drawn outruns one; a person backing off in combat stance doesn't. You choose between fighting and fleeing.
- Carp are solid: they block people and each other.
- With nothing to hunt, a carp drifts around nearby.

## 5. Attacking

- A carp **bites** a target within reach, with a short wind-up and a 1.5 s cooldown (/tg/ `carp.dm`, `melee_attack_cooldown`).
- The bite is a **slashing wound** the same size as a kitchen knife's: it bleeds, armour reduces it, and it causes shock like any other hit (`combat.md`, `health.md`). It hits the chest, arms or legs, never the head. It does not knock down or drain stamina. Precedent: SS14 bite `Blunt 5 + Slash 7`, mapped the way SS3D maps SS14 weapon damage.
- It can't bite through a window or a wall.
- The bitten person hears and feels it as any hit. No line of text: the lunge says it. A teeth chip pulses in the alert stack for a moment and fades (`main-hud.md` §9); hovering it in time reads "You were bitten by a space carp".

## 6. Killing a creature

- Every melee weapon, fists included, and every gun hurts it. A shot or swing hits whatever it reaches first, so a carp between you and a crewmate takes the bullet.
- A blast hurts it.
- A taser or stun baton stuns it (§2) but doesn't kill it.
- Fire, temperature and pressure don't hurt a carp (/tg/ `carp.dm`, survivable temperature 0–1500).

## 7. Admin control

Admins can spawn creatures in front of themselves, alive or as a ghost, and remove every creature at once (`admin-tools.md` §5, "spawn an item or creature"). Spawns are logged. A server caps how many living creatures exist at once.

**On the map.** A map maker can place a creature in the map editor (`creative-mode.md` §2), as /tg/ maps do. It is there when the round starts, and doesn't come back that round once it is dead. Deleting the marker removes the creature. While an admin has the round paused in the editor, creatures hold still, so they can't attack whoever is building. Sandbox players can't place them (`sandbox-server.md` §5).

## Worked examples

**Carp in the corridor.** An engineer walks into a corridor where an admin spawned two carp. One spots her at six tiles and gnashes. She draws a wrench and backs off, but in combat stance she's slower than the carp, which bites her arm. She turns and runs, outpaces both, and slams the airlock behind her. The carp hover at the door until they lose interest.

**Security with a taser.** An officer tases a charging carp. It stops dead and sinks; he gets two baton hits in before it recovers. It can't be tased again straight away, so he finishes it with his pistol. The corpse drops to the floor, and the next person walks over it.

**Through the window.** A carp outside a window sees the crew inside, but there's no way in, so it gives up after a while and drifts off.

## Integration notes

- `combat.md`: creatures are a second kind of target for the same weapons; a hit resolves to whatever the swing or shot reaches first.
- `health.md`: a bite is an ordinary brute hit on a person. A creature's own health is a pool and is not part of the health model.
- `observer.md` §9: ghost roles may later let a player control a creature. The rules above describe a server-controlled one.
- `round-config.md` §8: a random event that brings in carp ("carp migration", /tg/ `code/modules/events/carp_migration.dm`) is later; for now creatures come only from admins and the map.
- `armor.md`: armour reduces a bite like any brute hit.

## Out of scope for this pass

- **Smashing obstacles.** /tg/ carp break windows, airlocks, grilles, tables and lockers to reach a target (`attack_obstructions`, `allowed_obstacle_targets`). Breaking a window breaches the room, so it waits for an owner decision.
- **Fleeing and regenerating:** /tg/ carp flee when badly hurt and heal after a few seconds without damage (`ai_flee_while_injured`, `components/regenerator.dm`). This is the first follow-up.
- Carp rifts and teleporting, taming and riding, eating, megacarp, magicarp, and the carp migration event.
- Butchering a corpse, or picking it up, dragging it or putting it in a container.
- Thrown objects, fire and napalm hurting a creature.
- Onlookers' lines about a bite, idle sounds and speech.
- Creatures that walk, open doors or use items.
