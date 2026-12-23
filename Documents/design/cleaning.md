# Cleaning & Slipping — design document

> Status: draft

Gives the station a mess that stays where it was made, and a Janitor whose work changes the station for everyone. Several docs already make mess without saying what happens to it: wounds bleed (`health.md` §5), a blast or a gunfight breaks windows and bulbs (`explosives-destruction.md` §3), and a spilled container has to land somewhere (`chemistry.md` §3). This doc says what that mess is, who sees it, how it's cleaned up, and the hazards it brings with it: a wet floor you can slip on, ice, and fuel that burns.

## 1. Design philosophy

**Mess is part of the world, not a private effect.** A blood trail is evidence. A security officer follows it, a doctor reads it, a Janitor cleans it, and all three have to be looking at the same trail. So mess is shared world state: everyone sees the same stain on the same tile, a player who joins late sees what's already there, and it stays until someone cleans it. A splatter that only exists on one player's screen can't be followed, argued about or mopped.

**Cleaning trades one hazard for a shorter one.** This is the smallest version of SS13's janitor loop, and the reason the Janitor's tools mean anything. A spill is slippery and stays slippery. Mopping it takes the spill away and leaves the tile wet for a while, so the floor is safe again sooner, but not at once. The wet floor sign and galoshes exist because of that window. Without slipping, mopping would be purely cosmetic. The Cleanbot is the one exception (§3).

**The safe way is always available and always visible.** You never slip by bad luck. A wet tile looks wet, slipping only happens when you run onto one, and walking across is always safe. A player who slips chose to run across a shiny floor, often past a yellow sign.

## 2. Mess

Two kinds of mess, cleaned two ways:

- **Stains** lie on a tile's floor: **blood** and **puddles**. They're mopped (§3).
  - **Blood** lands where a bleeding body is hit, lies or walks (`health.md` §5): splatter on a hit, drips along a trail, a pool where someone lay. Blood from a wound under an intact sealed suit never reaches the floor (`armor.md` §3). More blood on a bloody tile makes it bloodier rather than adding another stain, so a long fight leaves a red room, not a pile of overlapping decals.
  - **Liquids behave as what they are.** They run, mix and dry in plain, cartoon ways rather than accurately:

    | Liquid | On the floor |
    |---|---|
    | Water | Thin and see-through. Spreads wide, then dries up and is gone in a couple of minutes. |
    | Blood | Opaque, with droplets flung past its edge. Dries where it lies in about five minutes: the rim darkens first, then all of it goes near black and dull, and it no longer runs. |
    | Oil | Near black and shiny, with rainbow swirls that drift the way it runs. Spreads slowly and stays wet. |
    | Welding fuel | Pale amber and clear, faintly rainbow at its thin edge. Spreads wide and stays wet. |
    | Space Cola | Dark brown, fizzing with small bubbles while it's wet, flat once dried. Dries to a sticky stain with a darker ring. |
    | Space lube | Pale cyan and shiny, one unbroken sheet with long lighter streaks. Stays wet. |
    | Vomit | Pale yellow and thick, flecked with peach, lime and green bits. Lies in a splat, barely spreads, and dries to a stain. |
    | Urine | Lemon yellow and see-through, frothing at the edge. Runs like water but doesn't slip, and dries to a stain with a yellow ring. |
    | Feces | A lighter, matte brown, with darker bits in it, lying in a thick pile. Doesn't spread, and dries to a stain. |

    **Vomit and feces have bits in them**: chunks that stand up out of the pool and catch the light, so they read as what they are from across a room. Feces' bits are its own brown. Vomit's are every colour near its yellow, peach through lime to green, with fine flecks between, as /tg/'s vomit sprite is (`icons/effects/blood.dmi` `vomit_1` to `vomit_4`; owner, 2026-12-12). Neither breaks up into patches as a thin film of water does: a splash of either lies in one splat.

    Where two meet they mix: water running through blood turns red and carries it along, and when the water has dried up the blood is still there. Any other reagent pools in its own colour and behaves like water until someone gives it a character of its own. One tile mixes at most four liquids: a fifth stays on the tile beside, and can't be poured there until one of the four is gone. SS14's puddles take any number; four is our limit for what a running flood can carry and show.

    **A lot of liquid stands tall.** A floor tile holds a thin film. What it holds over that raises the pool, about four centimetres a litre, up to a little over a standing person's head (owner, 2026-12-12: 5% taller than the player; it was belly deep). A spilled bucket stands as a mound a hand high for a second and sinks as it runs out across the floor. A closed room doesn't let it run out, so it fills up and stays flooded until it dries or is mopped. A room filled with as much as the map editor floats over each tile stands over everyone's heads. Deep liquid looks deep: the deeper it is, the darker it gets and the less shows through it, froth rings whatever stands in it (legs, walls, furniture), solid against it and breaking up into clumps, and froths in clumps on the waves a wading body pushes up, and slow ripples glint in the light (owner, 2026-12-11). **Wading is slow:** knee deep you keep about three quarters of your speed, belly deep less than half, and a film doesn't slow you at all (owner, 2026-12-11). Wading stirs it: a bow wave rises ahead of you and sinks behind you, and rings spread where you've been (owner, 2026-12-11: "deform slightly with the player movement"). **It finds the gap between two walls that meet corner to corner** (owner, 2026-12-12). The walls leave a gap at that corner, so liquid runs through it into the room beyond as if the corner were open. A window or a shut door still stops it, and air doesn't pass there (`atmospherics.md` §2): this is liquid only, because the gap can be seen. **Space takes it, and you see it go:** liquid running onto a breach is pulled off the floor. The pool runs on past the edge out over space as a sheet of itself: the same look as the pool, streaking outward, thinning and fraying into tongues that are gone within a metre. There are no drops or particles (owner, 2026-12-11: "more like the tile one").

    **Cold freezes it.** A liquid lying in still air colder than its own freezing point freezes over some seconds, faster the colder the air: a puddle in a chilly room takes ten seconds or so, and one in deep cold a few. **Wind keeps it running:** in a draught it freezes more slowly, and in a gale not at all, and thin air carries little of the cold to it, a vacuum none. So a breach pulls liquid out into space rather than freezing it where it lies, and a vented room doesn't freeze what's left (owner, 2026-12-12: "I don't want an airlock breach to freeze everything, it should pull the liquid out"). That departs from /tg/, where a wet floor freezes whenever its turf's air is under 0 °C; there liquid doesn't run, so nothing could carry it off first. Frozen, it stops running, can't be scooped up, and slips whoever runs onto it, galoshes or not (§3). That's /tg/'s ice: water on a floor below 0 °C turns to ice, which slides you whatever your shoes (`code/datums/components/wet_floor.dm`, `TURF_WET_ICE`). Ice looks it: pale and nearly solid, frosted where it is thin, crazed with cracks, and still tinted by what froze, so frozen blood is a pink frost that still reads as blood. Warm the air and it thaws and runs on. In /tg/ only water freezes; here every liquid freezes at its own point, so one rule covers blood in a vented room and fuel in deep cold.

    **Its own temperature counts.** A liquid on the floor has a temperature of its own, which comes to the air's within a second or so for a puddle and more slowly for a deep pool: hot coffee spilled in a cold room runs a moment before it freezes, and a hot spill warms the room as it cools while a cold one chills it. Freezing, boiling and drying faster in the warm go by it; catching fire goes by the air and the flame, as /tg/'s fuel pool does (matter model, Decisions 53–55).

    **Heat boils it.** Past its boiling point a liquid boils away as fast as the heat to boil it reaches it, into the air as its vapour: a pool in hot air steams off over a minute or so, a pool in a fire goes far quicker. What dries goes into the air too, where it has a gas form. Short of that, warm air only dries water faster, as /tg/'s wet floors dry faster the hotter it is (`wet_floor.dm`).

    **Fuel burns.** Welding fuel and oil lying on the floor catch fire from a spark, a blast or a flame hot enough to light them (a lit welder is one, once its flame is down at the liquid, `construction.md` §2), from air that is already burning (`atmospherics.md` §5), or when struck directly by a damaging projectile (bullets, lasers or ion shots; not non-damaging stuns such as tasers), following /tg/'s `fuel_pool/bullet_act()` (`code/game/objects/effects/decals/cleanable/fuel.dm`). **Explicit SS3D decision on spilled oil:** spilled oil shares projectile-triggered ignition alongside welding fuel, matching /tg/'s unified `fuel_pool` (which creates fuel pools from welding fuel and oil alike) and driving floor ignition generically from each reagent's finite flash point rather than hardcoding welding fuel alone. Hitting a puddle starts a floor liquid fire rather than a structural explosion, and stays strictly separate from atmospheric gas ignition: ordinary bullets still never ignite airborne plasma directly (`atmospherics.md` §5). A burning pool lights the fuel on the open tiles beside it after half a second, as /tg/'s `ignite_others` does, so a trail of fuel carries a fire down a corridor. It needs air: it eats the room's oxygen, gives off carbon dioxide and heat, and lights any plasma in the air over it. It burns until its fuel is gone (a thin film for a few seconds, a litre for a quarter of a minute, a flooded room for minutes) and leaves a black scorch where it burned. Only its surface burns, so depth makes a fire last longer, not burn faster, and its flames stand tall until the fuel is nearly gone. Where the air runs short it dies down to low flames that live on what air gets in, and flares up again if a door opens; with none at all it goes out after some seconds, and in a vacuum at once. That is a departure: /tg/'s fuel pools burn a set number of times whatever the air. Someone standing in the flames catches fire, as /tg/'s mobs do in a hotspot (`code/modules/mob/living/living_defense.dm` `fire_act`). Fuel mixed into mostly water doesn't light, and water poured into a burning pool puts it out once there is more water than fuel. That is a departure: in /tg/, water on a fuel pool only knocks its flame down, and the flame comes back until the fuel is gone. Here a spill behaves as what it mostly is, the same plain rule as the rest of the liquids, so a bucket of water on a fire does what a player expects. An extinguisher puts burning liquid out on the tiles it sprays, but the fuel stays and can catch again (`atmospherics.md` §5).
  - **Feet carry it.** Step in anything wet and your shoes get dirty with it. Each foot then prints it on the floor for a dozen or so steps, fainter each time: shoe prints, or bare feet with toes. The prints lie where you walked, the same for everyone, so a trail leads away from a pool as well as to it. A dried stain no longer comes off on a foot. Water prints dry up and are gone within a minute; the rest stay until they're cleaned.
  - **Dirty shoes stay dirty.** What you walked through shows on the soles and the sides of the shoes, in its colour, and stays on them when they come off: the boots by the body can still say who stood in it. Walking through water rinses them, and a floor that has just been mopped takes prints like any other. Bare feet get dirty the same way, and a sealed suit's boots are the suit's.
  - **Bodies make a mess of their own.** Feces and urine aren't in /tg/; they're here because the station is a sim, and a sim's mess can be disgusting (owner, 2026-12-11). Everyone sees the liquid leave the body and hears it land.
    - **Throwing up.** A body with enough poison in its blood to feel nauseous (toxin, `health.md` §2) throws up every so often: "*Name* throws up!", a wet splat, and a splash of vomit on the floor in front of it, as in /tg/ (`code/modules/mob/living/carbon/carbon.dm` `vomit()`). Unlike /tg/'s, it doesn't stun or purge any toxin: here it's a sign that someone is poisoned, which everyone nearby can read, and what the poison does stays with health.
    - **Pee and Poop** are aimed: press **M** (Metabolism, rebindable) over the floor within reach, or over an open container such as a bucket, and a menu with the two opens there. Nothing else offers them: no click and no right-click menu, and never on a body (owner, 2026-12-11: "pissing in a bucket sounds fun", and M with a click was confusing). What's in your hand doesn't matter. A pee is a short unbroken stream that arcs to where you pointed and leaves a yellow puddle there, and moving stops it. A poop lands there in one go. Into a container, each fills it with urine or feces, and what doesn't fit runs over onto the floor. Each tells everyone nearby ("*Name* pees in the bucket."). A body fills up slowly and unseen. With nothing to go it says "You don't need to go.", and nothing happens to a body that never goes: there's no meter to watch.
  - **Puddles** come from liquid that lands on the floor: a container poured out onto it, a full glass or beaker broken, a damaged or open-tap liquid tank, or **froth** spilled from backed-up scrubbers (`round-config.md` §8). A puddle holds what was spilled, so examine reads its colour and roughly what it is (`examine.md` §5), the same as a container's contents before analysis (`chemistry.md` §7). It reads footprints and drips too. Blood, vomit, urine, feces, oil and welding fuel are named outright, as anyone knows them by sight. **Pour out** empties the whole container at the point you clicked; a container that is shut, such as a gas tank, can't be poured out. **Scoop up** is the other way: click a puddle with an open container in hand (a bucket, a beaker, a mug) and it takes up as much as it can hold of what's still wet on that tile, mixed as it lies, as a cup scoops up a puddle in /tg/ (`code/game/objects/effects/decals/cleanable.dm` `item_interaction`). A dried stain stays, as in /tg/, where it "isn't thick enough to scoop up". On a puddle that click scoops rather than putting the container down in it; Drop and Pour out are still in its menu.
  - **Liquid storage tanks** (water tanks, welding fuel tanks and future chemical tanks) follow /tg/'s `reagent_dispenser.dm`: turning the tap with a wrench opens or closes continuous liquid flow, and dragging a tank with an open tap or active leaks leaves a real trail across the tiles it crosses. As an intentional 3D extension beyond /tg/ taking advantage of SS3D's floor liquid simulation, piercing hits puncture a tank at the actual impact point, spraying a continuous liquid stream into real spreading puddles whose leak rate worsens with additional punctures and structural damage until empty, repaired or destroyed; complete destruction splashes all remaining contents onto the surrounding floor while conserving exact reagent composition and volume. Welding fuel tanks preserve /tg/'s immediate detonation when hit by damaging projectiles, fire, sparks or blasts, with blast yield scaled by remaining fuel (`explosives-destruction.md` §2); cold melee strikes puncture and leak flammable fuel onto the floor without self-igniting, where it interacts naturally with floor fire mechanics, and empty or water-diluted tanks never explode.
- **Debris** is small loose items lying on a tile: **glass shards** from a broken window, bulb or glass, plus anything else dropped and left behind. Debris is ordinary items (`inventory-storage.md` §9): picked up by hand or swept into a trash bag (§5).

**Mess is shared and stays.** Every stain and every piece of debris is the same for every player, including one who joins after it was made, and it lasts until someone cleans it or the round ends. It never fades out on its own, except that water dries up (§3), and heat boils a liquid away or burns fuel up (§2).

**Mess isn't hidden information.** A bloody floor tells everyone that something happened here. It doesn't say who bled; working that out from a trail is the players' job.

## 3. Mopping and wet floors

**The mop.** Dip a mop in a **bucket** of water to wet it, then use it on a tile. After a moment's work (1.5 s, as in /tg/, `code/game/objects/items/mop.dm` `/obj/item/mop`), the tile's stains are gone: the pool, the drips and footprints, and the blood and chunks of meat a gib threw on the floor, on what stands fixed on it and on the walls beside it, as /tg/'s mop takes its gibs (`decals/cleanable/blood.dm`). The walls and doorways touching the tile come clean with it, since there is no floor there to click (owner, 2026-12-22); /tg/ mops those by clicking them. A dip wets the mop for five tiles, and it holds three dips' worth, fifteen; a full bucket is good for about seventy tiles, all /tg/'s numbers (`mop.dm` `max_reagent_volume`, `cups/_cup.dm` the bucket's `item_interaction`). A sink wets it by the same dip, and rinses out anything but water first. A soaked mop says so rather than being put down on the bucket. The bucket's water runs out with use; refill it at a sink. Mopping takes stains, and the wrapping shreds a torn-open parcel leaves (`disposal.md` §4), which are no item, as /tg/'s cleanable decals aren't; debris stays for the bag.

- **A mop leaves what it was dipped in.** It puts a thin film of it over the whole tile. Clean water leaves the tile wet, and it dries. A mop dipped in blood paints the floor with blood, and one dipped in lube is a trap: in /tg/ too, whatever the mop holds lands on the turf. So what is in the bucket matters, and a bucket shows how full it is and the colour of what's in it. Mopping blood doesn't dirty the mop or the water: the Janitor's loop is refilling, not rinsing after every tile.
- **A bucket spills.** Knock one over and what's in it runs out where it lies. Throw one and it empties as it tumbles and where it lands, as an open container splashes its contents on whatever it hits in /tg/ (`code/modules/reagents/reagent_containers.dm` `/obj/item/reagent_containers/throw_impact`). Walk into one and it is shoved and slops some out; run into one and it goes over. Fall down with one in your hands, slipped, knocked down or collapsing, and all of it goes, flying on the way you were going (owner, 2026-12-11). Everyone sees the liquid fly out of it. Stored in a bag, it spills nothing.
- **A bucket's contents can be thrown.** Holding one, pick **Throw out** on a spot up to about three reaches away, and everything in it flies there in an arc and splashes down along the way it went, some short of the spot and some past it, never past a wall. Aimed at a sink, it is **Throw in**, and it all goes down the drain. You keep the bucket (owner, 2026-12-11).
- **A sink** rinses a mop and wets it with clean water in one go, whatever it was dipped in. It fills any open container with water, and empties one down the drain. Its water never runs out.
- **A floor drain** is a grate set in a floor tile. Liquid on its tile runs down it, a couple of litres a second, and liquid on the floor up to a couple of tiles away runs to it, film and all, as long as nothing shut stands between. So a room with a drain clears a spill or a flood by itself; a mapper puts them where water is expected, such as showers and kitchens. /tg/ has no floor drains, because its liquids don't spread. Ours do, and a flood needs a way out besides space and a mop (owner, 2026-12-12).
- **A dry mop does nothing**, and says so. It isn't dropped either: a click on the floor with a mop in hand always means mopping.
- **Mopping is seen.** Everyone sees the body lean over and push the mop across the tile, with both hands if the other is free. /tg/ shows a progress bar over a sprite; in 3D the work itself can be shown.
- **The Cleanbot cleans dry.** It uses no water and leaves no wet floor, as /tg/'s does (`code/datums/components/cleaner.dm`). It works a tile at a time, sees less far than a Janitor and takes only what stains or stays: [bots.md](bots.md) §3.

**A wet tile slips.** A tile becomes wet when it's mopped, when water is spilled on it, or when it's sprayed with an extinguisher (`atmospherics.md` §5). It looks wet, with a visible sheen, and examine says so. The sheen is lit like any other surface, so in a dark room it's as hard to see as the floor under it; a player who can't see the floor walks. It dries on its own after a short while, tens of seconds, longer the more water landed on it. A puddle of water is the same: slippery for as long as it lies there, and mopping one leaves the tile only briefly wet. Only water slips, as in /tg/, where only water wets a floor (`code/datums/components/wet_floor.dm`) and its oil and fuel pools don't slip (owner, 2026-12-14). Oil, welding fuel, urine, soda, blood, vomit and feces, however much there is, don't slip, and a mix slips only while it is mostly water, and neither does a dried stain or a trail of footprints. A mopped tile dries in patches, so it can be seen to be nearly safe.

**The slip rule.** Moving onto a wet tile **faster than a walk** slips you:

- **You fall.** A slip is a short knockdown (`combat.md` §5): you drop to the floor the same way a Downed body does (`health.md` §4), lie there a couple of seconds, and get up. It isn't Downed: no shock, no crawling, nothing a medic needs to fix.
- **Walking is always safe.** Cross a wet floor at a walk and nothing happens. **Space lube and ice are the exceptions**, as in /tg/: they slip a walker too, and lube always sends them flying. Only shuffling onto them is safe.
- **You don't slip twice on one tile** until you've left it, so a body that gets up in a spill can walk out of it.
- **Everyone sees and hears it**: the slip sound, and "*Name* slips on the wet floor!" (`action-messages.md`).
- **Galoshes slip only on space lube and ice**, as in /tg/ (`TRAIT_NO_SLIP_WATER`, which only slips marked `GALOSHES_DONT_HELP` beat: `code/modules/mob/living/carbon/human/human_movement.dm`). Worn in the shoes slot (`inventory-storage.md` §3), they hold at any speed on water, cleaner foam and a banana peel. They're the Janitor's shoes.
- **Everyone else falls the same way.** Armor, magboots and job don't help; only walking and galoshes do.

**Banana peels.** A banana peel lying on the floor slips whoever steps onto it: the Clown's classic, as in /tg/ (`code/modules/hydroponics/grown/banana.dm` `/obj/item/grown/bananapeel`, `code/datums/components/slippery.dm`). It differs from a wet tile in two ways, both from /tg/. **Walking doesn't save you**: only water slips spare a walker (`NO_SLIP_WHEN_WALKING`), so the safe way past a peel is around it, and only shuffling onto it at a crawl or being nudged onto it is safe. **Galoshes do**: the peel squashes under them and stays put. It's still never bad luck: the peel is in plain view, and a player who slips walked onto it.

- **The slip is played for laughs.** A peel slip is the same short knockdown as above, but the body goes down feet first instead of dropping the way a Downed body does: the feet shoot out forward and up, the body flips onto its back with a moment of air under it, and it gets up a couple of seconds later. This is a 3D departure from the shared fall: the 2D original reads a slip from a sprite turning over and a sound, and in 3D the cartoon launch is what makes it read as a slip, not a shove. **No two slips look the same**: how hard the feet fly, which way they veer, whether the body flips straight over or lands on a side, how the arms flail, and now and then a huge one that sends the body flying. Every slip is still a short knockdown of 2–3 seconds. The randomness changes how a slip looks and how long you're down within that range, never whether you slip.
- **Everyone sees and hears it.** /tg/'s slip sound plays, and people nearby read "*Name* slips on the Banana Peel!" (`action-messages.md`).
- **The peel squishes and stays.** It squashes flat under the foot and springs back, skids away fast from under the slipper (a few metres, spinning flat, stopping short), and stays on the floor to catch the next one. Stepping onto it slowly squishes it without a slip. A body must step off a peel before it can slip on it again.
- **The skid is a 3D addition.** In /tg/ the peel stays on its tile. In 3D the peel shooting out from under the foot is part of what makes the fall read as a slip, the same as the feet-first launch. The cost is that the trap moves: a peel set in a doorway ends up a few metres past it, and the Clown has to set it again.
- **A skidding peel slips nobody.** It squishes under whoever it passes, but only a body that walks onto a peel slips on it.
- **Held or bagged, it's harmless.** A peel in a hand or a container slips nobody.
- **Where peels come from.** Eating a banana leaves its peel in /tg/; eating isn't built yet, so for now bananas and peels are placed from the map editor or spawned.

**The wet floor sign** is an item you set down on the floor. It does nothing mechanical. It's a warning that reads from across a corridor, and examine names it. Putting one out is the Janitor's courtesy, and walking past one at a run is the runner's choice. /tg/'s can also be worn over the suit (`code/modules/clothing/suits/wetfloor.dm`); ours can't be yet.

**The push broom** sweeps what lies about, /tg/'s (`code/game/objects/items/tools/janitorial/broom.dm`). A click on the floor sweeps that tile's loose things, up to twenty, on to the next, in one hand or both. Use in hand takes it in both hands, which needs the other hand free. Held so, it pushes what lies in front along ahead of the body, a tile wide, at a walk or a run, and leaves it lying ahead when the body stops. /tg/ moves things a tile on before the body steps there, so nothing is ever left behind; in 3D they slide along about a metre in front instead (owner, 2026-12-23). Walking backwards pushes nothing. Things swept into a disposal unit go in it (`disposal.md` §2). A click's sweep tosses things with a small hop, and they land about a tile on.

**The mop and the broom work on the floor even where something lies on it** (owner, 2026-12-23): a click on a loose item on the floor mops or sweeps there, rather than opening or using the item, whose own actions stay in the right-click menu. A mop clicked on its bucket is still wetted. An item on a table or a chair is not on the floor.

**The cleaner grenade** cleans a room at once, /tg/'s (`code/game/objects/items/grenades/chem_grenade.dm` `/obj/item/grenade/chem_grenade/cleaner`). Use it in hand, or throw it, and it bursts five seconds later wherever it is, in a hand or a bag too. A screwdriver on a grenade lying about sets the fuse to three seconds, or back. Its foam runs out over about eighty tiles of floor, stopped by walls and shut doors, a tile further every fifth of a second, and lies for eight seconds on each, so it goes from the middle outward, as in /tg/: heaps of smooth, pale green puffs from the ankle to the knee (owner, 2026-12-23), the colour /tg/'s foam takes from the space cleaner in it, that slump into green puddles and are gone at the end. Each tile it reaches is cleaned as a mop cleans it, but left dry. **Foam slips**, as in /tg/ (`code/game/objects/effects/effect_system/effects_foam.dm`): moving through it faster than a shuffle puts you down, unless you wear galoshes. It doesn't clean people or items, only floors, which is less than /tg/'s.

**Space cleaner** is a pale blue liquid, /tg/'s (`code/modules/reagents/chemistry/reagents/other_reagents.dm` `/datum/reagent/space_cleaner`). Spilled, it lies like water but doesn't slip, and drinking it is mildly poisonous. It comes in a **spray bottle** (`code/modules/reagents/reagent_containers/spray.dm` `/obj/item/reagent_containers/spray/cleaner`) that holds 100 mL and starts full, for fifty sprays. A click sprays toward what you clicked and cleans every floor tile on the way, up to five, dry and at once; a wall or a shut door stops it. A spray takes 2 mL, or 5 mL if you set it so. Use in hand turns the nozzle to a stream, which reaches one tile, and back. It is filled and emptied like any other vessel, except that a click at a water or fuel tank puts in 50 mL, as in /tg/, not one spray's worth. It takes any liquid: what isn't at least half space cleaner cleans nothing and lands on the last tile, where a squirt is too little to lie as a puddle and dries at once. So a bottle of lube makes no slick, which is less than /tg/'s. There is no ammonia yet to mix more from, so new cleaner comes with cargo's janitorial supplies. It cleans floors and the litter on them, not people, clothes or walls, which is less than /tg/'s.

**The light replacer** puts new lights in from the hand, /tg/'s (`code/game/objects/items/devices/lightreplacer.dm`). It starts with ten of its twenty. Used on a fixture with no whole light, or on the floor under some, it fits one in each; a broken one it takes out counts as a fragment. Use in hand refits the lights over your own tile, or says what's left. Feed it a whole light for one more, four broken lights or glass shards for one, or a sheet of glass for five; a box of them goes in at once. /tg/ only has you use those on the replacer. Here what's in your other hand can't be clicked, so the replacer can also be used on a loose light or box.

**Light boxes** are cardboard boxes of spares, /tg/'s (`code/game/objects/items/storage/boxes/engineering_boxes.dm`): twenty-one bulbs, twenty-one tubes, or fourteen tubes and seven bulbs. They hold only lights.

**The Janitor's clothes and storage.** A grey and purple jumpsuit and yellow galoshes; a bio suit and hood in the same colours, which slow the wearer a little, as /tg/'s do (`armor.md`); and the **janibelt**, six slots for the Janitor's tools and gloves only (`code/game/objects/items/storage/belt.dm` `/obj/item/storage/belt/janitor`). The **custodial closet** holds the jumpsuit, galoshes, janibelt, light replacer, trash bag, a flashlight and three wet floor signs (/tg/ `jcloset`, without the gloves and tools SS3D has no item for). The **JaniDrobe** (`code/modules/vending/wardrobes.dm`) sells spares of the same to anyone, cheaply to Service (`economy.md` §5): jumpsuits, shoes, galoshes, janibelts, flashlights, push brooms, wet floor signs, light replacers, trash bags and headsets. Hi-tops stand in for /tg/'s black sneakers, and the plain headset for Service's. The **custodial biohazard locker** holds the bio suit, hood, a gas mask and an emergency oxygen tank. Cargo sells both a crate of janitorial supplies, with a bottle of space cleaner in it, and one of replacement lights.

## 4. The janitorial cart

A wheeled cart that holds the Janitor's kit in fixed places: the mop bucket, a mop, a trash bag and a few wet floor signs. It's moved by dragging it like any other heavy object (`main-hud.md` §7), and taking a tool from it or putting one back is an ordinary interaction. It's the Janitor's base of operations, parked at the edge of whatever they're cleaning, not a storage panel with a new rule.

## 5. Trash bags and the disposal unit

**A trash bag** is a container (`inventory-storage.md` §2) for loose items, /tg/'s. Clicking an item with the bag in hand, or the floor by it, puts it inside, along with everything else on that tile after a moment. When nothing goes in, a warning line says why, as in /tg/: it's too big, there's no room, the bag can't hold that, or there's nothing there. So a click on bare floor never puts the bag down; the drop key does, or a click on a table. Nor does a click on a backpack or locker put the bag in it (`inventory-storage.md` §9). (/tg/ gathers only from a click on an item; the floor counts here because small things are easy to miss in 3D.) That's what makes clearing a field of shards and empty magazines quick. Its menu narrows that to one kind of thing, or one thing at a time. It doesn't take stains, storage, or anything too big for it, and it swells as it fills. Cut-off limbs and organs go in, as in /tg/; a head is too big.

**Emptying it** is done at a **disposal unit** (`disposal.md` §2): use the bag on it and the contents empty in in one action, to go wherever its pipes lead at the next flush. The bag stays in your hand for the next round of sweeping.

## 6. Worked examples

**A — After a gunfight:**

| Step | What happens | Mess state |
|---|---|---|
| 1 | A firefight in a corridor leaves a wounded officer bleeding and two windows shot out | Blood splatter and a trail on several tiles; glass shards on the floor; every player sees the same |
| 2 | A crew member joins mid-round and walks through | They see the same blood and shards |
| 3 | The Janitor arrives with the cart, sets a wet floor sign at each end | Signs visible from down the corridor |
| 4 | Sweeps the shards into a trash bag, mops the blood | Debris gone; stains gone; the mopped tiles are wet |
| 5 | An assistant sprints through past the sign | Slips on a wet tile: on the floor for a couple of seconds, then up |
| 6 | The tiles dry; the Janitor empties the bag into the nearest disposal unit | The corridor is clean and safe again |

**B — A spill nobody cleaned:**

| Step | What happens | Mess state |
|---|---|---|
| 1 | A beaker of water is dropped and breaks in the medbay doorway | A water puddle and glass shards on the tile; the puddle is slippery |
| 2 | Doctors walk around it; a medic runs in dragging a patient | The medic slips and goes down for a moment |
| 3 | The Janitor mops it | The puddle is gone; the tile is wet for a little while, then dry |

**C — Fuel in a corridor:**

| Step | What happens | Mess state |
|---|---|---|
| 1 | An engineer's welding fuel tank is knocked over in a corridor | An amber pool spreads across a few tiles; it doesn't slip anyone, but a spark lights it (§2) |
| 2 | A shot-out light above it sparks | The pool catches; within a second or two the fire has run across every tile of fuel |
| 3 | Someone runs through it | They catch fire; the room's oxygen drops and its air heats up |
| 4 | The Janitor throws a bucket of water onto it | The tiles the water lands on go out; the rest burns down in half a minute |
| 5 | The fire is out | Black scorches where it burned; the water dries up, and a mop takes the rest |

## 7. Integration notes

| Cleaning element | Touches existing / needed system |
|---|---|
| Blood source | Bleeding (`health.md` §5) |
| Vomit source | Toxin in the blood (`health.md` §2) |
| Puddle source | Container transfer (`chemistry.md` §3), unknown liquids read by colour (`chemistry.md` §7) |
| Mop, bucket and spray bottle as containers, filled at a sink | Container transfer (`chemistry.md` §3) |
| Shards from broken windows and bulbs | Structural damage (`explosives-destruction.md` §3) |
| Slip as a fall | Knockdown (`combat.md` §5); the fall looks like Downed (`health.md` §4) |
| Banana peel slip | Knockdown (`combat.md` §5), thrown feet first; slip line (`action-messages.md`) |
| Wet floor from an extinguisher | `atmospherics.md` §5 |
| Galoshes in the shoes slot; trash bag as a container | `inventory-storage.md` §2, §3 |
| Shards and loose items as ordinary items | `inventory-storage.md` §9 |
| Dragging the cart | `main-hud.md` §7 |
| Emptying a bag into a chute | `disposal.md` §2 |
| Reading a stain or a wet tile | `examine.md` §5 |
| Froth from a scrubber overflow | `round-config.md` §8 |
| Freezing, boiling and drying faster in the heat | The liquid's own temperature, which follows the air's on each tile (`atmospherics.md` §2) |
| Fuel catching and burning | Ignition sources, oxygen and heat (`atmospherics.md` §5); a burning person (`health.md` §2) |
| Putting burning liquid out | Fire extinguishers (`atmospherics.md` §5) |

## 8. Out of scope for this pass

- **Soap** — the rest of the Clown's slipping kit. Banana peels and lube are in §3.
- **The janitorial cart (§4), the janicart and the Janitor job itself** — the tools are built, the role isn't yet.
- **Drag smears** — a body dragged through blood leaves no streak behind it yet.
- **Eating a banana** to leave its peel — eating isn't built.
- **Mixing space cleaner**, and the Janitor's backpack tank of it — chemistry has no ammonia yet.
- **Holographic wet floor signs** — a projector that puts up signs from range.
- **Shards that cut** someone who steps on them barefoot.
- **Food waste and litter** — nothing produces them yet.
- **Other causes of throwing up** (drink, disgust, a punch to the gut), and anything that comes of never going to the toilet. Toilets are not built.
- **Bullet holes and scorch marks on walls** — wall damage (`explosives-destruction.md` §3), not mess, so a mop doesn't take them.
- **A mop or bucket that gets dirty from the work**, and cleaning shoes at a sink.
- **Mess that outlives the round** — every round starts from a clean station.
- **Exact numbers** — drying times, slip duration, mop and bucket charges, bag capacity (a balancing pass).
