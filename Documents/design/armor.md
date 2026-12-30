# Armor — design document

> Status: active

Resolves the armor question `combat.md` originally left open, and covers both combat armor and environmental protective gear, since they turn out to hook into different tiers of `health.md`'s damage model rather than being one mechanic wearing two names.

## 1. Design philosophy

Same split the health doc already drew: physical damage is local, systemic damage is regulated. Armor follows the same line.

- **Combat armor** answers "how much of this hit gets through" — it sits between a weapon hit and the existing per-limb brute/burn model, and it's a flat, per-zone, per-damage-type absorption value. Fully legible: this weapon does 15, this armor absorbs 8, 7 gets through. Same "visible property, not a hidden roll" rule the accuracy cone already established for offense, applied here to defense.
- **Environmental protective gear** answers a different question — "does exposure happen at all" — and it isn't a per-hit thing, because ambient hazards (vacuum, toxic atmosphere) aren't discrete hits. It's a seal: intact or not. Binary, not graduated, and just as legible. Breathing is a separate layer: internals supply it from a finite tank (§3), so a suit keeps the vacuum out and a tank keeps you alive inside it.

Heat and cold are the one place exposure isn't binary. Standing in a burning room or a freezing one isn't a series of hits — it's a steady exposure that arrives every second on every part of the body. A flat per-hit absorption value can't model that: any piece that absorbs a little burn would make the wearer immune to a fire while its integrity drained to nothing every tick. So **environmental protection is its own property**, separate from combat absorption: a piece's heat, cold and pressure protection **scales environmental exposure down** for the zones it covers (§3). A fire suit is good at that and poor at stopping a knife; a ballistic vest is the reverse. A flamethrower's burst is still a hit and goes through combat absorption like any other weapon. This follows SS13, where clothing carries heat and cold protection separately from its armor values.

## 2. Combat armor

**Coverage:** per-zone, reusing the existing seven zones (head, chest, l_arm, r_arm, l_leg, r_leg, groin). A piece covers one or more zones — a helmet covers head, a vest might cover chest and groin, a suit might cover everything.

**Absorption:** flat value per damage type (brute, burn) per zone covered. Resolution order on a hit: weapon damage → zone's armor absorption for that damage type → remainder applied to the per-limb model. `damage_applied = max(0, incoming_damage - absorption)`.

**Layering.** When several worn pieces cover the same zone, the hit meets them **outside-in**: the outermost piece absorbs first and wears first, and only what gets past it reaches the next layer. A hardsuit over a vest protects the vest until the hardsuit is spent. Debris from a blast is a hit like any other and goes through the same absorption.

**Bomb armor.** Against a blast a piece has one more property: the share of the force it keeps off the zones it covers, for as long as it is intact. Pieces worn over each other each take their share of what is left. What gets past does the damage, after the flat absorption above (counted at each zone's share of the force, since a blast is one hit spread over the whole body), and decides whether the body bursts (`explosives-destruction.md` §5; owner, 2026-12-29: bomb armor should save someone from being gibbed). It is a share and not a flat value because a blast's force runs from a shove to several times what kills. The Syndicate hardsuit keeps off **35%**, vests and the Security helmet **25%**, and the department hardsuits **10%**, after /tg/'s `bomb` armor; a jumpsuit keeps off none. A vest covers only the chest and groin, so it saves its wearer beside a C4 but not on top of one; the Syndicate hardsuit does both. These numbers are provisional.

**Why different pieces resist different types differently.** This isn't an arbitrary stat spread — it's the same material logic real armor has. A ballistic vest is built to stop blunt/kinetic force and does little against fire; a fire suit is the reverse. Grounding the numbers in a real physical property keeps this consistent with everything else in the project instead of being balance-table flavor.

**Durability.** Each absorbing piece has an integrity value. A hit depletes it by the amount actually absorbed (`min(incoming_damage, absorption)`), not the full incoming damage. At zero integrity, the piece stops absorbing — broken, not gradually worse, since a wear curve is a tuning question, not a design one. Rendering that wear on the model (scorches, dents, tears) is a later pass (§8); for now integrity is read on examine (§6).

**Improvised/partial protection.** Nothing here requires purpose-built armor specifically — a thick jacket or a welding mask could plausibly have small, non-zero absorption values, the same way an improvised melee weapon has small non-zero damage in the combat doc. Not designing exact values here, just noting the door should stay open.

## 3. Environmental protective gear

**What it protects against:** ambient exposure that would otherwise hit the body directly:

- **Vacuum and thin atmosphere** — feeds oxy debt (the lungs have nothing to take in) and damages the lungs themselves from low pressure.
- **Toxic atmosphere** — feeds toxin.
- **Heat and cold** — burn on every exposed zone, scaled down by the environmental protection of whatever covers that zone (§1).

This is the health doc's systemic tier and lung function (`health.md` §3) being fed by environment instead of, or in addition to, wounds.

**Worn clothes soot in a fire,** legs first, from burning or hot air round the wearer and from napalm on a zone. The soot stays on the garment when it comes off. It is cosmetic for now and doesn't lower protection (`atmospherics.md` §9).

**The seal.** A working seal blocks the pressure and cold effects listed above, and scales heat and fire down without removing them (§1; the Atmospherics hardsuit is the exception, below). It does not supply air. It is sealed only if every zone with required coverage is intact and equipped — a full seal needs both a sealed suit body *and* a sealed helmet; missing or breaching either one breaks the whole seal, not just that zone's local protection. This matches the real logic of a suit: a hole anywhere depressurizes the whole thing.

**Integrated hardsuit helmets.** A hardsuit's helmet is built into the suit rather than carried as a separate item, following classic /tg/station pre-MODsuit hardsuits (`/obj/item/clothing/suit/space/hardsuit`). It cannot be removed or stripped on its own and cannot be spawned separately; the wearer toggles it on and off through a suit switch. Deploying the helmet requires a free head slot — a hat may be worn while the helmet is retracted, and blocks deploying the helmet until removed. Retracting the helmet breaks the seal (and turns off internals unless a mask is worn); taking off or stripping the suit retracts the helmet automatically while keeping its armor integrity and seal breach state on the suit. The suit keeps the helmet's soot and blood stains too, so putting it away and back on doesn't clean it; washing the suit does. Everyone sees the helmet sweep on rather than appear: a jagged blue-white edge starts at the nape, runs up the back of the head, over the crown and down the face to the chin in about half a second, and the helmet is there behind it; retracting runs it backwards. What the helmet hides goes with the same edge: the hair, beard and eyebrows, and any mask, glasses or headset worn under it. Each is hidden only where the helmet has arrived and comes back behind it as it retracts, so none of them pokes through the shell meanwhile. It makes no sound, since nothing is put on by hand (owner, 2026-12-20). It is only a look: the helmet is on, sealed and armoring from the first frame. A helmet already on when someone first sees the wearer (spawning, joining) just shows.

**Department hardsuits.** The Atmospherics, Engineering and Medical hardsuits follow /tg/station's from before its MODsuits (`code/modules/clothing/spacesuits/hardsuit.dm`, the last version before `MODsuits (#59109)`). Each stops less than the Syndicate's: /tg/ gives all three 30 melee, 5 bullet, 10 laser and 20 energy against the Syndicate's 40, 50, 30 and 40. SS3D has one brute and one burn figure per piece, so each takes the mean of its pair, scaled from the Syndicate's 8 and 5: **3 brute and 2 burn**. None has a jetpack. All three have the helmet lamp and seal and puncture as the Syndicate's does.

All three are heavy, so the wearer walks and runs slower, for as long as the suit is on: Engineering and Atmospherics at **0.8** of the pace and Medical at **0.9**. These are /tg/'s `slowdown` 1 and 0.5 on the scale that turns its magboots' 2 into SS3D's 0.6, and the two stack. The Syndicate hardsuit does not slow: /tg/'s does only in EVA mode, not in combat mode, and SS3D has the one suit for both.

**The Janitor's bio suit** stops nothing, and slows its wearer to the same **0.9** as the Medical hardsuit: /tg/'s `bio_suit` has `slowdown` 0.5 (`code/modules/clothing/suits/bio.dm`).

What else they do sets them apart:

- **Engineering** keeps out radiation, suit and helmet together, and clicks near it.
- **Atmospherics** lets no heat or fire through while sealed, as /tg/'s is fire immune (`FIRE_IMMUNITY_MAX_TEMP_PROTECT`). Its radiation plates were taken out for it, and it clicks near radiation like Engineering's.
- **Medical** keeps out nothing more. /tg/'s reads reagents through its helmet, and SS3D's doesn't yet.

**Suit geiger.** While a body wears or holds the Engineering or Atmospherics hardsuit, radiation that reaches it clicks as on a geiger counter (§8), busier the more dangerous it is, and stops five seconds after the last pulse. Everyone nearby hears it. It has no switch and shows no reading, as /tg/'s `geiger_sound`.

**Worn garment occlusion.** Full-coverage hardsuits visually conceal worn under-layers (jumpsuits, gloves) and hands while equipped, and enclosed hardsuit helmets and the radiation hood visually conceal head hair, facial hair, eyebrows, masks, eyewear and earwear without unequipping them. This follows /tg/station's `flags_inv` (`HIDEGLOVES`, `HIDEMASK`, `HIDEFACE`, `HIDEHAIR`) so worn layers keep their mechanical effects without clipping through 3D shells. Any other garment worn on the head hides the head hair; the welding helmet hides masks and eyewear but leaves the hair visible, as /tg/'s does (`flags_inv` has no `HIDEHAIR`). Unlike /tg/'s (`HIDEEARS`), it leaves earwear showing: the owner chose masks and eyewear only on 2026-12-18.

**Internals.** A tank and something to breathe through: a mask, or a sealed helmet, which counts as one. Internals are switched on deliberately, not automatically when the gear is worn, and forgetting them is a mistake the player can make. While on, you breathe what is in the tank instead of the room, which supplies oxygen and keeps toxic gas out, so a plasma tank poisons you. While off, you breathe the room, even in a sealed suit; indoors that carries no penalty, and in vacuum or toxic air you need them on.

A tank works from suit storage, a pocket if it is small enough, or a hand, but not from inside a bag (`inventory-storage.md` §3). It holds a finite supply: a full tank lasts 83 minutes, about half as long as /tg/'s 70 L tank (`atmospherics.md` §6), so it should rarely run out on an operative, and a small emergency tank puts crew on a real clock of about twelve minutes, what /tg/station gives its 3 L emergency tank. Crew are issued that tank and a mask packed in a survival box in the backpack, with an epinephrine medipen, as in /tg/station (`/obj/item/storage/box/survival`): unpacking it is part of getting ready. /tg/ packs a breath mask; SS3D has only the gas mask. Jobs share one box, without /tg/'s per-job variants. Running out stops the breath supply and nothing else; the seal holds and you suffocate. Depletion, like a breach, is deterministic and player-visible, not a hidden failure roll. A mask alone connects to a tank and filters nothing.

**What each combination protects:**

| Worn | Pressure | Cold | Breath and toxic gas | Heat and fire |
|---|---|---|---|---|
| Nothing | Exposed | Exposed | Room air | Exposed |
| Mask and tank, internals on | Exposed | Exposed | Protected | Exposed |
| Sealed suit and helmet, internals off | Protected | Protected | Room air | Reduced |
| Sealed suit and helmet, internals on | Protected | Protected | Protected | Reduced |
| Breached suit and helmet, internals on | Exposed | Mostly protected | Protected | Exposed |

A mask and tank without a suit buy time rather than safety: lungs and skin still take damage in vacuum.

**Radiation suit.** A radiation suit and its hood keep out radiation (`health.md` §2) only when worn together, so that every part of the body is covered, as /tg/'s rule is (`code/controllers/subsystem/radiation.dm`, `wearing_rad_protected_clothing`). Either one alone gives nothing. The Engineering hardsuit and its helmet keep radiation out the same way, together; the other hardsuits and EVA suits don't. Engineering keeps them with a geiger counter that clicks faster the more radiation reaches it.

**Breach — the connective mechanism between the two systems.** A seal has its own toughness, apart from the piece's absorption and integrity. A hit on a zone it covers wears the seal only by what the seal feels of it above the piece's **breach threshold**, counted as the hit arrives, before that piece absorbs any of it. When the wear adds up to the piece's **breach strength**, the **outermost sealed piece** covering that zone punctures. Both are fixed properties of the piece and nothing is rolled, so the same hits always puncture the same suit. This is the one place combat armor and environmental gear genuinely interact rather than running in parallel.

Holing a suit is not the same as hurting the person in it, so a seal feels each kind of hit differently:

| Hit | What the seal feels |
|---|---|
| Bullet | All of it |
| Blunt weapon, blade or explosion | Part of it |
| Laser, fire and other burns | Part of it |

Bullets are what open a suit: a handful of rifle rounds, more from a weaker gun. A laser takes many hits. Tools, an ion bolt, a flamethrower or a burning floor never puncture. An explosion hits with all the force left in it, far more than any weapon: a breaching charge beside the wearer punctures at once and a large bomb does so from far off. A grenade takes two, and weaker or farther blasts wear the seal and add up.

A breach removes the seal: pressure reaches the body, and heat and fire are no longer scaled down. The torn suit still insulates, so most of the cold stays out, and internals keep working, even through a holed helmet. A breached wearer has time to retreat.

Seal wear is not shown. Examining a sealed piece reads only Intact or Breached, and the wear itself is counted on the server alone, so a suit that has taken most of what it can looks like a new one. This is deliberate: the breach is the first and only sign, which is what keeps a firefight dangerous for the suit as well as the wearer.

/tg/station doesn't puncture suits with hits. The threshold and the added-up wear follow Baystation12's breaching of rigs and voidsuits, a departure kept so that a firefight and the vacuum meet. Puncturing on any damage past armor would let one stray hit kill an operative before they reach the station. Baystation12 treats every kind of damage alike, and its numbers still leave a pistol holing a hardsuit far sooner than a laser carbine, with tools and fire not holing it at all. SS3D's laser hits harder than its guns, so the seal weighs each kind of hit to reach the same result. Explosions get no weight of their own, though that holes suits from farther off than Baystation12 does: a charge going off beside a wearer should open the suit. Baystation12 leaves a breached suit's cold protection whole; losing part of it here keeps a breach on a clock.

**Blood stays inside an intact suit.** A wound the suit covers leaves no drip, stain or trail, though the spray of a hit still shows. Once the suit punctures, the blood comes out. The head is outside the suit and the helmet doesn't hold blood, so a head wound shows as usual, and so does a severed limb. It changes only what others see: the wearer loses blood just the same and is told so. SS13 shows blood whatever the victim wears. SS3D departs because a punctured suit looks no different from a whole one, and blood gives onlookers a sign without examining it.

**Magboots.** Boots that anchor the wearer against moving air (`atmospherics.md` §2). They are switched on and off. While on and upright, wind cannot knock you down or pull you. The cost is mobility: you move slower and cannot sprint. Anything else that puts you on the floor ends the protection, and the wind can then take you, so a shot or a stun stays dangerous beside a breach. With the station's gravity off, magboots also hold you to the deck, and put you back on it if you were floating ([gravity](gravity.md) §2). Magboots do nothing over open space.

**Jetpack.** The Syndicate hardsuit has one built into the back, as the old /tg/station Syndicate hardsuit does (`/obj/item/clothing/suit/space/hardsuit/syndi`, a suit jetpack). It is a suit switch (§6): off until switched on, and gone with the suit. Over open space, a wearer with it on flies on thrust instead of drifting. The movement keys push the body the way they point, up to the wearer's own walking pace, or running pace with the run toggle on: never faster than on the deck (owner, 2026-12-20). The speed builds up over about half a second, and momentum carries: turning swings round in an arc, and letting go glides on for a second or so while the stabilizers bleed the speed off, until it holds still with nothing to grab. It must not start and stop like a walk (owner, 2026-12-20: that "doesn't feel like an actual jetpack"). The wearer is in control, not tumbling (owner, 2026-12-20): upright, a little off the deck, facing where they thrust or aim, arms holding, aiming and using items as on the deck. Only the legs drift as a floating body's do, at a quarter of the pace, just steadying themselves (owner, 2026-12-20: no feet planted on a floor that isn't there, no flailing), and there is no walking cycle. The two thrusters on its shoulder blades burn with a blue flame, white-hot at its heart. A short pilot flame shows whenever it is switched on, on a deck too, so the wearer can see it is on (owner, 2026-12-20), as /tg/'s jetpack shows its "-on" sprite. Flying, the flame grows long with the push and lights the wearer's back and legs. It is silent: /tg/'s jetpacks play no sound, switching or thrusting, and SS3D matches that (owner, 2026-12-20: parity). There is no smoke or gas cloud: in a vacuum it would make no sense (owner, 2026-12-20). It can still do whatever a floating body could (aim, hold, use items, interact, fight), and a throw does not push it back (/tg/'s `Process_Spacemove` counts a working jetpack as something to push against). Wind and a blast's shove still move it, though the thrust holds it against a draught. Over a deck it does nothing: it gives no hover, and the wearer walks as always. A drifting body that switches it on is glided to a stop, and one that switches it off keeps the speed it had and drifts on as any floating body does: the keys do nothing again out of reach. It burns the gas of the tank in suit storage, as the old /tg/ suit jetpack did (owner, 2026-12-20: match /tg/): it will not switch on without a tank there ("You need a tank in your suit storage!"), switching it on burns 0.01 mol, and each tile it flies the body under thrust burns 0.01 mol more, let out into the air there. Gliding, standing on a deck and holding still cost nothing. A tank taken out of suit storage, or one too empty to pay for the next tile, switches it off. Pockets and hands do not feed it. Since the tank is usually the one the wearer breathes from, flying eats into their air, slowly: an oxygen tank holds over a thousand tiles of flight. Operatives start with an oxygen tank in suit storage.

**Helmet lamp.** The Syndicate hardsuit's helmet has a lamp built into its brow, as /tg/'s hardsuit helmets have one on an action button. It is a switch of the helmet on the head (§6), so it is there only while the helmet is deployed, and retracting the helmet puts it out. While on, the lamp shines from the wearer's head, so everyone sees it: a head-mounted flashlight, a little weaker than the carried one (about four fifths of its reach and three fifths of its brightness), enough to light a corridor ahead, pointing where the head does. The head already turns toward the spot its wearer looks at (`main-hud.md` §7), so the lamp follows. It needs no power and casts no shadow (`rendering-lighting.md` §3: a personal light, the Hero tier).

## 4. Weight and stamina

Every piece has a weight value. Weight is one of the stamina inputs `stamina.md` §2 defines (alongside organ function and blood volume): what you carry lowers both your stamina cap and your regen, not a separate mechanic. Heavier gear generally correlates with more coverage and higher absorption/seal reliability, which is the actual tradeoff this is meant to create: full protection costs mobility, exactly the way it would physically. This needs no new system, just one more input into a function that already exists.

## 5. What this doesn't design

- **Equip slots / the inventory screen.** How a player equips a helmet or suit is `inventory-storage.md`'s job — not re-litigated here.
- **Genetic protection.** Not designed; `health.md` §9 leaves genetic damage out of scope. Radiation protection is all-or-nothing coverage (§3), not a share of absorption.
- **Repair/refill mechanics.** Patching a breach or refilling a tank is a plausible follow-up, not detailed here.

## 6. HUD touchpoints

No new permanent chrome — same discipline as everything else in this project.

- **Armor is visible on the character model** — a worn helmet or vest renders on the mesh. Rendered wear is a later pass.
- **On-demand detail** — examining a piece shows its integrity, and for sealed gear its seal status and remaining resource (`examine.md` §5: externally readable state).
- **Two new alert-stack entries**, following the existing hidden-until-relevant pattern: a low-resource warning (tank running low) and a breach warning (seal just failed) — both acute and actionable, same job the "Bleeding" chip already does.
- **Gear switches are abilities.** Internals, magboots, the integrated suit helmet, the suit's jetpack and the helmet's lamp are each a slot on the ability bar (`main-hud.md` §8a), there only while the gear that gives the switch is worn: a tank with a mask or sealed helmet, a pair of magboots, a suit with a built-in helmet, a suit with a jetpack, a helmet with a lamp. A slot is green while its switch is on and faded while the body can't work it, and using it toggles the switch. Internals and magboots also have rebindable keys of their own, and the vitals column's internals icon toggles internals too. Deploying a helmet onto a covered head is refused with a notice. /tg/station gives gear switches action buttons on its one button row (`code/datums/actions/item_action.dm`).
- **Sound carries the rest.** Switching internals on or off clicks, and your calm breathing goes quiet while the tank feeds you (`audio.md` §4). Magboots clunk when toggled and change your footsteps while active. The jetpack makes no sound, as /tg/'s, and the helmet lamp clicks like a flashlight.

## 7. Worked example

| Step | What happens | State |
|---|---|---|
| 1 | Operative in a sealed suit takes a rifle round to the chest | The suit absorbs its flat brute value; the remainder applies to the chest's brute pool. The round is above the breach threshold, so the seal wears, and holds |
| 2 | More rounds hit the suit | The wear reaches the breach strength and the suit punctures — no roll |
| 3 | Player is now in a depressurizing area | Lung damage starts from the pressure, and a slow burn from the cold the torn suit lets through, on top of whatever the hits caused; internals keep supplying breath, so no oxy debt from the vacuum |
| 4 | Player retreats to a sealed room and changes into an intact suit | Environmental exposure stops the moment a seal is restored (repair mechanics not detailed here) |
| 5 | Same player, fully armored, sprints to help a friend | Stamina cap is lower and regen slower than an unarmored character's would be, per §4 |

## 8. Out of scope

- Exact numeric absorption, weight, tank-capacity and breach values (balancing, not design)
- Repair and resource-refill mechanics
- Genetic damage protection
- Other things /tg/'s hardsuits have: separate bullet and melee protection, reagent scanning in the medical helmet, the Syndicate's combat mode, a thermal regulator on a power cell
- Filtering masks that clean the air without a tank
- Tanks that rupture or explode when damaged
- Moving across the outer hull on magboots (a jetpack steers a wearer over open space, §3; nothing makes it hover over a deck)
- Armor crafting or modification
- Equip-slot UI (see `inventory-storage.md`)
- Wear rendered on the model (scorches, dents, tears)

