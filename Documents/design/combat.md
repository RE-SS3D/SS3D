# Combat — design document

> Status: active

Builds directly on two things already spec'd in `main-hud.md`: zone targeting (§6 — raycast aiming, seven zones, reticle confirm) and the intent/combat verb chording scheme (§7 — help/harm toggle, the shove on F, the drag that tightens into a hold and a choke, handcuffs). Neither of those docs decided what happens once a hit actually lands. This one does.

## 1. Design philosophy

Same thread this whole project has been pulling on since the hacking interface doc: failure should trace to something physical and visible, not an invisible percentage roll. That doc's rule was "you fail a hack because you guessed the wrong protocol, not because a roll went against you." Zone targeting already pushed combat in that direction — you're aiming a raycast at a real body part, not clicking an abstract doll. This doc has to decide whether that holds all the way through to the hit itself.

It splits by weapon class, deliberately:

- **Melee is fully deterministic.** There's no "miss cone" for a swing at arm's length; adding one would be RNG for its own sake. A swing misses only for a physical reason you can see: the target stepped out of reach during your windup.
- **Ranged uses a weapon-intrinsic accuracy cone, not a hidden stat check.** This is still "physical, not RNG" — the cone is a visible property of the weapon (recoil kick, reticle bloom) the player can see and manage, not an opaque roll against an invisible evasion stat. It also does real work: movement here is free and continuous, not tile-stepped, so without something governing ranged precision, combat collapses into pure snap-aim — an arena shooter, not the slower, higher-stakes combat SS13 is actually known for.

## 2. Melee combat

**Resolution:** deterministic, per §1. A Harm click always starts a swing, except while Downed (`health.md` §4). The hit resolves when the windup ends, against whatever zone is under the reticle at that moment and within the hand's reach: 1.5 m from the swinging arm's shoulder, the reach of every hand verb (`inventory-storage.md` §9; owner, 2026-12-05), as SS13's melee uses the same one-tile adjacency as any click (`code/_onclick/click.dm`). If the target moved out of reach during the windup, the swing misses — and a miss still pays the full recovery. Committing to a swing is a decision, not a free probe. Zone selection reuses the main HUD doc's zone targeting (`main-hud.md` §6).

**Windup and recovery.** Each melee weapon has a short windup (the wind-back before the swing lands) and a recovery window (brief vulnerability after). The recovery is the pacing lever that keeps melee from being pure instant-spam-click — and it's a physical, visible mechanism (you see the swing and the arm coming back from it) rather than an invisible cooldown gate. A hit lands almost at once, 0.15 s after the click for a held weapon and 0.1 s for a fist, and the rest of the weapon's time is recovery (owner, 2026-12-25). Fists take 0.6 s a punch (a 0.1 s windup and 0.5 s recovery) and the stun baton 0.9 s (0.15 s and 0.75 s), both quicker than /tg/'s 0.8 s melee click cooldown (`CLICK_CD_MELEE`). The owner asked for both on 2026-12-08 ("speed the punching up", "speed up the stun baton hit too"). A windup this short leaves little to read, so what a defender punishes is the recovery; the windups are the first numbers to revisit if fights turn into click races.

**The swing is the warning, not the stance** (owner, 2026-12-08). Turning on Harm raises no guard and no weapon: the body keeps its everyday stance, walks at its everyday speed and faces where it goes. Only a click turns it: a swing faces what was clicked for a moment, walking or not (owner, 2026-12-25; before that Harm always faced the cursor and slowed the walk). SS13's combat mode doesn't change the sprite, the facing or the speed either, and a click there turns you to what you clicked (`face_atom`, `code/_onclick/click.dm`). Only the arm that swings makes the blow, with the shoulders and hips behind it (owner, 2026-12-29; before that the body stood still), and a punch puts the fist on what it strikes, the floor included, so onlookers can see what was hit. The attacker's view doesn't move with the blow (owner, 2026-12-25).

**The moment of contact** (owner, 2026-12-25). A blow that lands holds still for a blink, the arm and the body it hit, and blood sprays from exactly where it landed. Then it kicks back through the body that struck (owner, 2026-12-29): the hand, shoulder and torso are thrown back and rock to rest, most off a wall, less off a person or a loose item, and more with a heavy weapon. A bare fist is the exception: it weighs nothing, but the whole body is behind it, so a punch kicks nearly as hard as a crowbar. A swing that meets nothing carries the body on past instead. All of it is only a look: it changes no timing, reach or damage.

**Hitting an item** (owner, 2026-12-25). A swing at an item knocks it away along the blow, lighter items further, and it squashes for a moment. One that is fixed down only squashes.

**You can hit yourself** (owner, 2026-12-25). As in SS13, a Harm click on your own body lands on the part you clicked, with whatever you hold: a stun baton stuns you. An arm can't hit itself, so that lands on the chest. If someone else is under the cursor too, they are hit, so a fight up close never turns on you. Something solid in front of you on screen, a locker or a window, takes the click as well.

**Using what you hold is never an attack** (owner, 2026-12-25). E and a click on the hand's own slot use the held item in Harm as in Help. Only a click in the world swings.

**Blocking.** Out of scope. A timed block that the server must judge against a swing the attacker's client already saw is fragile under real latency, and spacing already does the job: a windup is too short to react to, so a defender stays out of reach, lets the swing miss and strikes during the recovery. Equipment blocking (a riot shield) may return later (§11).

**Improvised weapons.** Worth explicitly preserving, not just tolerating — hitting someone with a fire extinguisher or a toolbox is exactly the kind of thing that passes this project's recurring "keep what's good regardless of engine" test, not a legacy artifact. Any held item can function as an improvised weapon at low base damage; dedicated tools (crowbar, wrench) sit a step above; purpose-built weapons above that. A lit welder deals 15 burn where an unlit one clubs for brute, with the same swing (/tg/'s `force` 15, `damtype` `BURN`, `weldingtool.dm`), so armor takes it as burn, and a hit on an arm never knocks anything out of the hand (`health.md` §5).

**Damage.** Melee weapon defines a damage type and amount, applied to the zone the swing resolves against. Weapons deal **brute or burn**, per limb (`health.md` §2). Brute carries a subtype — **blunt, slash or piercing** — as a tag on the hit, not a separate damage pool: a toolbox is blunt, a knife slashes, a bullet pierces. The subtype changes how a wound bleeds and how soon a limb breaks (`health.md` §5), and only slash can sever. Armor and shock treat all three alike. Toxin and oxygen damage are systemic in health's model, never a per-limb weapon output — a poisoned blade applies its poison systemically on top of the per-limb brute. Armor sits between the hit and the limb (`armor.md` §2).

## 3. Ranged combat

**Resolution:** weapon-intrinsic accuracy cone, per §1. Every ranged weapon has a base spread. It widens with sustained fire (recoil climb), player movement (strafing/moving), and range (falloff past the weapon's effective distance). It narrows when standing still. (Bracing against cover or crouching is out of scope, §11.) None of this is hidden from the player — it's readable through weapon handling feedback (recoil kick, reticle bloom), the same "reason about it, don't guess" principle the hacking interface's real schematics already established.

**Hitscan vs. projectile.** Small arms are hitscan — instant resolution within the accuracy cone, simple to reason about. Actual travel time is reserved for slower or thrown things (thrown weapons, heavy ordnance) where the travel time is part of the read.

**Thrown items hurt a little.** An ordinary item that hits someone in flight does a small amount of blunt brute damage to the zone it strikes, more the heavier it is (owner, 2026-12-23). It's a nuisance and a distraction, not a way to win a fight: a thrown toolbox is felt, a thrown pen is not. As in /tg/station, the item itself decides what it does, so one made to be thrown can do more, and a grenade still does its own thing. Armor counts as for any other hit (`armor.md` §2). For now the hit is only felt, not hurt (owner, 2026-12-29): the person flinches and gives way a little, away from the throw and more the heavier the item, their view kicks, those near read "X is hit by the wrench!", and the item drops at their feet. It never knocks anyone down or stops what they are doing. Glass breaks on them.

**Cover and line-of-sight.** A wall blocks a shot exactly the way it blocks speech in `comms.md` §3: what you can't see, you can't hit, and what blocks your voice blocks your bullet.

**Standing on a table wins no wall.** From up there a shot or a throw goes over nothing it wouldn't from the floor: a shot starts no higher than a standing eye on the floor, a throw leaves no higher than an overhand one off the floor, and a wall or window in the way stops a shot at someone on a table, though their head is above it. SS13 has no height, so this is a 3D rule: the station is one deck, and two metres of wall must stop the same things for everyone.

**Damage.** Same as melee — weapon defines damage type and amount, applied to the resolved zone as per-limb brute or burn.

**Ammunition.** Guns feed from **magazines**. Swapping a magazine is a visible action that takes time, and an empty gun clicks rather than silently refusing. Examining a gun shows its loaded count (`examine.md` §5: externally readable state). A magazine is the unit you carry, find and trade; loose rounds and reloading a magazine round by round are out of scope (§11).

**Tracers.** Every round from a ballistic gun draws a thin, fast line from the muzzle to where it went (owner, 2026-12-06), so everyone nearby can tell who is shooting at what. It shows a shot that has already landed: there is no projectile to dodge or block. A gun's tracer may bend, carry a shell of disturbed air or leave a wake, so guns can be told apart; those are looks only, and the round still goes straight. This departs from /tg/station, where an ordinary bullet is a visible projectile that takes time to arrive.

**Recoil, muzzle light, dents and hot holes.** A ballistic shot jolts the shooter's own view back from where they fired, and its muzzle flash lights the surroundings for an instant, so a gunfight shows in a dark room; the light stays at the muzzle and the bullet carries none (owner, 2026-12-06). Both follow /tg/station, whose guns can push the view back and flash a light when fired. A gun can also be set to leave holes that glow orange and cool to black over a few seconds, which shows for that long where fire has just landed (owner, 2026-12-06). A hit also leaves a torn rim standing out of the surface round the hole, leaning back toward where the shot came from, so it reads as damage to what was hit rather than a black sticker on it, and shows which way fire came (owner, 2026-12-07). All of these are set per gun and are looks only: the view jolts, not the gun's accuracy, a dent changes no surface, and a hot hole does nothing a cold one does not. The six physical guns (C-20r, M4, M16A1, Stechkin, security pistol, double-barrel) have it switched off, so only a gun set to leave hot holes does (owner, 2026-12-19).

**What a gun leaves behind.** A ballistic gun throws a casing out with every shot and drops the old magazine on the floor when it reloads. Both fall, lie where they land and are gone two minutes later (owner, 2026-12-06): the floor shows where shooting happened, and nothing more, so neither can be picked up or examined. This departs from /tg/station, where a spent casing and an ejected magazine are items that stay until someone removes them. Only the emptied magazine is litter: a loaded spare is an item (Ammunition, above).

**One hand or both.** Every gun, a pistol and a rifle alike, is held in one hand and can take both, and none is locked to both. Held in one hand, a rifle is aimed from the hip and a pistol held out on the aim line, the other hand free for another item; putting the other hand on it is the player's choice (click the gun with the other hand empty and selected, or press X, Swap Hands, twice), and gives the gun's two-handed stance (the rifle's, or the pistol's with the other hand cupping the grip) in the hand the player has selected, so the gun never jumps to a hand they did not pick (owner, 2026-12-14), with the other hand resting on the gun and holding nothing else. Letting go is the same gesture, and a gun that leaves the hand takes the choice with it. With a gun in each hand the same gesture, "use the other hand too", aims both at once (dual wield): one trigger press fires the selected hand's gun and, a beat later, the other, each from its own magazine, both at the aim point; a flamethrower is never one of the pair. **Fewer hands on a gun cost accuracy** (owner, 2026-12-23): a gun fired one-handed, alone or as one of a pair, has a wider spread than the same gun held in both hands, and a rifle pays more for it than a pistol. Damage, recoil and ammo stay the same. This departs from /tg/station, where a heavy gun (`WEAPON_HEAVY`) will not fire at all while the other hand is full ("use both hands!"), and where lighter guns pay for akimbo use with `weapon_weight` inaccuracy: the owner asked for a rifle that can be carried and used in one hand (2026-12-06), so here it fires and pays in spread instead. A downed shooter still cannot fire a heavy gun, even held in one hand, but can fire a pistol ([health.md](health.md) §4). The rule is physical and visible — you can see what's in your hands.

**Riding, a gun has an arc** (owner, 2026-12-25). A rider's feet stay where the vehicle points, so a gun only reaches as far round as the arms and back can turn it: past the side for a gun in one hand, less across the body, and least with both hands on it. Aimed further, it stops at the edge, and the shot goes where the gun points, not at the cursor. Turn the vehicle to aim behind. Standing, or on a chair that swivels, the body turns and nothing is limited. /tg/station fires any way at once.

**Fire selector.** The M4 and the C-20r have a fire selector, switched from the gun's menu ("Switch to auto", "Switch to semi") under any intent, so a player can switch while aiming. On semi-automatic, the default, one click fires one round. On automatic, holding the trigger fires at the gun's fire rate until it is released, the magazine runs dry or a reload starts. Automatic adds no spread of its own: recoil climbs with every shot as it does on semi, so a long burst spreads by itself and short bursts stay accurate. The selector clicks audibly, examine shows the setting (`examine.md` §5), and the setting stays with the gun when it changes hands. Pistols and energy weapons have none. This departs from /tg/station, whose C-20r switches between semi-automatic and a three-round burst (`burst_select`, with a balloon alert and a click) and whose full-auto guns have no selector: the owner asked for an automatic mode on these two guns (2026-12-08).

**An aimed gun fires, an unaimed one swings** (owner, 2026-12-08). In Harm, a gun shoots only while the right mouse button holds the aim (`main-hud.md` §7). Unaimed, it stays in its carry hold, the body moves as it does in Help, and a click swings it like any held item (§2: an improvised weapon). Raising the gun is the warning, as the swing is in melee: onlookers see a gun come up before it can fire. The server holds both halves, firing only an aimed gun and refusing a swing with one. SS13 has no aim hold, so a click with a gun there fires it whatever the stance.

**The debug double-barrel** (owner, 2026-12-15). A debug gun for trying out wounds, spawned by name or placed from the map editor (which sandbox players can open too, so it is not strictly admin-only), and never put on a shipped map, packed in a kit or sold. It is not a stand-in for /tg/station's shotguns, but it borrows their sounds. It has two barrels and fires one per trigger pull; with both spent, or broken open, it clicks. Its Use key breaks it open, which throws out the spent shells and keeps any live one. Use again loads one shell from the other hand into an empty barrel, and once both are loaded or there is no shell, Use shuts it. As in SS13, clicking the gun's hand with a shell in the active hand does the same steps through the shell: a shut gun breaks open, an open one takes the shell, a full one shuts. Unlike the magazine guns above, it is loaded round by round, and its spent shells are items that stay where they fall. Those are /tg/'s rules for shells, kept here because loading by hand is the point of the gun. A hit on a head, arm or leg takes that part off whatever the gun's damage type, against the rule that only a blade severs, and any hit on a person has a one in ten chance to gib them. The shooter gets a strong kick, a short view shake and a small push back.

**Energy guns.** A laser rifle and an ion rifle fire a beam that arrives at once and burns instead of a bullet that wounds. They have no magazine: each holds a charge that is spent shot by shot and refills by itself over time, so running dry means waiting rather than reloading, and they leave no casings. The laser burns harder and holds more shots.

**The flamethrower.** Holding the trigger sprays burning fuel a few metres, for about ten seconds from a full tank; refilling takes a few seconds. It denies ground more than it duels. The fuel sticks: a sprayed floor, wall or person keeps burning for several seconds, burning floor sets fire to whoever walks through it, and scorch marks stay behind. More fuel on someone already burning renews the fire instead of stacking it. Spraying a surface right in front of you splashes you too. An extinguisher puts the fire out, on the floor and on people. Armor absorbs its burn like any other weapon's (`armor.md` §1).

**Stop, drop and roll** (/tg/ `stop_drop_roll.dm`). Someone on fire can put themselves out with the resist key (`main-hud.md` §7), or "Stop, drop and roll" on their own body's menu. They drop and roll from side to side, and the fire burns out two and a half times as fast: three rolls, about two and a half seconds, for fire that would last six. Everyone near sees it, and they get up by themselves afterwards. It costs them their feet in the middle of a fight, and rolling in a pool of burning fuel doesn't help: after five rolls they stop, so they can crawl out of it, and may ask again. It takes a floor and someone awake: nobody can roll while floating, in someone's hold, unconscious, in Critical, or shut inside something. Someone Downed still can.

## 4. Positioning and pacing — why free movement doesn't collapse into a twitch shooter

Free continuous movement (confirmed, not tile-stepped) makes combat inherently more twitch-capable than SS13's grid-stepped fights. The levers that keep it from fully tipping that direction:

- **Windup/recovery on melee, reload/cooldown on ranged** — both already covered above, both physical rather than hidden.
- **Lethality tuned for a handful of solid hits, not a DPS race.** If fights resolve quickly on real hits, positioning and decision-making matter more than sustained aim.
- **The shove does real tactical work here, not just flavor.** Against a ranged threat, shoving them into a wall and then knocking the gun out of their hand while they're down is enormously valuable precisely because ranged accuracy is otherwise fairly forgiving up close. It is spec'd as its own key in harm in the main HUD doc (§7) — this is just where it starts paying for itself.
- **Height is no way out.** A body can stand on a table (`main-hud.md` §7), and step from there only onto something as low: nobody steps up onto anything higher than 0.9 m, so tables are never stairs to a disposal bin, a locker or the top of a wall.
- **Stamina/exertion** governs sprinting, swinging, and sustained fire, and bridges into real oxy debt when pushed past empty — see `stamina.md`.

## 5. Stagger and knockdown

Hits interrupt, not just subtract. Three levels:

- **Flinch** — every hit that lands makes the victim flinch: their own view kicks, and everyone else sees the body jolt. It scales with the damage before armor (a pistol round is a twitch, a point-blank rifle hit a jolt), so a hardsuit still flinches and the shooter can see they hit even when armor soaked it. A flinch never cancels what the victim is doing; that is stagger's job.
- **Knockback** — a hit that leaves the victim standing also pushes them a little away from the attacker: a melee hit a third of a metre, a gunshot a tenth, adding up per bullet, so a ten-round burst rocks the target back about a metre. /tg/ melee and bullets don't move the target; this is the owner's call (2026-12-15) so hits read heavier in 3D, kept small so it never carries a fight off its spot. A corpse takes the push too: it slides along the floor and the part that was hit is flung further (owner, 2026-12-25). A living body on the floor isn't pushed.
- **Stagger** — a heavy hit (a big melee weapon, a point-blank shot) briefly interrupts the victim: their current windup or action is cancelled and they stumble. A fraction of a second, no loss of control beyond that. Someone sitting down is knocked out of the seat and stands beside it.
- **Knockdown** — a shove into a wall or another person (`main-hud.md` §7), a stun baton or taser hit (below), a hit on an already wounded leg while sprinting (`health.md` §5), collapsing from exhaustion (`stamina.md` §3), running onto a wet floor (`cleaning.md` §3) or a nearby blast (`explosives-destruction.md` §1) puts the victim on the ground for roughly **2–3 seconds**, and a stun baton for **5** (below). A shoved body falls fast where it stood, throwing its arms out toward the fall; a shove that doesn't floor its target only moves it 0.375 m, not /tg/'s full tile (owner, 2026-12-15). They drop to prone visibly, get a HUD alert (`main-hud.md` §9), and stand back up when it ends, or sooner if someone shakes them (`health.md` §4). With nicotine in the blood it ends half again as fast (`smoking.md` §2a; owner, 2026-12-26), so a smoker is up in 1.3 to 2 seconds, or 3.3 after a baton. Knockdown is the window where a second shove takes what they hold, a pair of handcuffs or a finishing blow lands.

Knockdown is always legible: the victim sees themselves fall and sees when they can stand, and everyone around sees a body on the floor. A knockdown on a Downed body, or on one still falling to the floor, keeps it there for the knockdown's time, and then it lies Downed again. Going down from injury is a different, longer state, not a knockdown: **Downed**, conscious and on the floor for as long as the shock lasts, and then **Critical** (`health.md` §4). This is how gunfights end. Half a rifle magazine puts an unarmored body down well before it bleeds out.

**Thrown and slammed people** (owner, 2026-12-29; `main-hud.md` §7). Both need a hold or a choke, and harm. Someone thrown flies about three metres, a metre more out of a choke, and is knocked down for 2 seconds; if they hit another person, both go down, and a wall stops them with a few points of brute. Someone slammed on a table is knocked down for 3 seconds, loses a good part of their stamina and takes 10 brute to the chest, or 30 to the head out of a choke (the click is on the table, so no zone is aimed at; the head is /tg/'s default). The numbers are /tg/'s `tablepush` and `tablelimbsmash`. A glass table breaks under them. Otherwise they lie on it and get up standing on top. A machine on the table is in the way. In help neither happens.

**Shoved off a climb.** A shove on someone halfway up a table (`main-hud.md` §7) always knocks them down for 2 seconds, whatever is behind them. On /tg/ any click on the table does it, for 4 seconds (`climbable.dm` `attack_hand`); here it is the shove's key and its usual length. Once they are up, a shove is an ordinary one.

**A glass table breaks under whoever stands on it**, climbed up or walked over from the next table, as on /tg/ (`tables_racks.dm` `table_shatter`). They fall through it, knocked down for 5 seconds with a few points of brute in cuts to the legs. A corpse left on it breaks it too; a weightless body doesn't.

**Falling on purpose.** A key (K) lets your own body drop, and it lies limp until you press it again (owner, 2026-12-23): to play dead, duck out of sight or just fall over. It works only while you stand on a floor, keeps you down at least a second, and getting up takes as long as after any knockdown, so it is no dodge. A stun or a wound while you lie there counts as usual: hurt badly enough to be Downed, you can crawl at once.

**Stun baton.** Security's signature weapon, and its non-lethal one. It is an ordinary melee weapon under §2 (windup, recovery, deterministic hit), except that a charged hit knocks the target down as above instead of mainly dealing damage. As in /tg/, it runs on a power cell and starts switched off. Use in hand switches it on, but only if the cell holds a stun's charge; it crackles with sparks, its head glows and a small orange light shines round it, so everyone can see a live baton. Each stun spends 10 kJ (one standard cell, /tg/'s `cell_hit_cost`), so the high-capacity cell it comes with gives ten, and after a stun it needs 2.5 seconds (/tg/'s cooldown) before the next. A Harm swing that stuns also lands the blow, the club's few points of brute. Switched off, flat or still recharging, a hit is a plain club hit: the same blow, no drain, no knockdown. So is a swing whose baton was dropped or put away before it landed. It switches itself off when its cell can't pay for another stun or is taken out. A screwdriver takes the cell out, a held cell goes in, and the cell charger refills it (`electricity.md` §4); a megacell, or a cell that can't pay for one stun, doesn't fit. Onlookers see who stunned whom. A stunned body locks up and convulses while it's down, yellow arcs crawling over it, and keeps shivering for a while once it's up. Every electric shock looks like this, the taser's and a live cable's or door's too, so onlookers can tell a shock from any other fall. With Help intent a click with a live baton stuns without hurting, as /tg/'s left click out of combat mode does (force 0), with a light tap, and it works on the dead too: the hit lands and the arcs show, but a corpse doesn't convulse (owner, 2026-12-25); while it's recharging it only says so. Unlike the Harm swing it has no windup the target could see coming; the playtest decides whether it needs one. The knockdown is /tg/'s 5 seconds (owner, 2026-12-28), long enough to put handcuffs on, which takes 4; /tg/'s victim stays up for 2 seconds before falling, ours falls at once. Against /tg/, a stun drains half the stamina bar rather than 60%, and two of them empty it but don't put anyone in /tg/'s stamina crit, which SS3D doesn't have, and the jitter is shorter than /tg/'s. These numbers are first guesses for the playtest, not ports. The taser's knockdown stays at 2.5 seconds, as it lands from a distance. The baton has none of /tg/'s stutter, EMP scrambling, stun on a throw or clumsy self-stun. Armor doesn't make anyone immune: an operative in a hardsuit goes down like anyone else. A stun is a window for whoever follows up, not an arrest: the arrest is handcuffing the suspect while they're down (`main-hud.md` §7).

**Taser.** The baton's ranged counterpart, and the other half of security's non-lethal kit. A hit on an unarmored body knocks it down as above and drains most of its stamina; it does no brute or burn damage and never harms structures. Unlike the baton, it is stopped by rigid armor: the prongs can't reach skin through a hardsuit, so a hit on a zone covered by an intact hardsuit piece only drains part of the stamina. A spent piece (`armor.md` §2: integrity at zero) no longer stops it, and a hardsuit without its helmet leaves the head open. So against an operative the taser is a follow-up once the suit has been damaged, not an opener. Stunning at range is strong, so the taser is limited by charges rather than fire rate: a few shots, enough for one engagement with a miss or a second target, then a long recharge. Repeated hits keep a body down for the knockdown time but do not stack it. Its exact numbers are a playtest question; the interim values live in the weapon's profile.

**Flashbang.** /tg/'s (`code/game/objects/items/grenades/flashbang.dm`): it takes the sight and hearing of everyone who can see it, and floors those close by, without wounding anyone. Use it in hand or throw it, and it goes off five seconds later wherever it is, in a hand or a bag too; a screwdriver sets the fuse to three seconds, or back. Primed, it glows red as far as it will knock people down, and it goes off once. A wall or a shut door between you and it saves you completely; a window doesn't, and neither does turning your back.

| How near | Flash (`health.md` §5a) | Deafness | Body |
|---|---|---|---|
| Up to 3 m | Full, 5 s | Full, 12 s | Falls for 5 s next to it, down to 2 s at 3 m |
| 3 to 7 m | Half the strength and half the time at the edge | 60 % at the edge, for 4 s | A stagger |
| In a hand or a bag, or lying on it | As up close | As up close | Falls for 5 s |

Everyone it reaches drops what they hold. **What you wear decides it:** sunglasses or a welding mask stop the flash, and a security headset stops the bang from a metre out. Nearer than a metre it takes half off, and in your own hand a quarter. The fall is as long as the worse of the two that got through, so sunglasses alone don't keep you up, and both together leave you standing with your weapon in hand: security throws it and walks in. In a vacuum only the flash carries, unless you hold it. The dead, and anyone shut away inside something, are left alone. The falls are shorter than /tg/'s 6 to 20 seconds, to sit with the baton's 5. It sparks as it goes off, as /tg/'s does, so it is no toy in a plasma leak.

## 6. Friendly fire and telling sides apart

Friendly fire is **always on**, as in SS13. A bullet doesn't know whose side you're on, and a crowded corridor is genuinely dangerous to shoot into — that's part of the ranged-combat read in §3.

Telling sides apart is the player's job, using what's physically visible:

- **Outfit** — a team's gear looks like that team's gear (an operative's hardsuit, security's armor).
- **Name on examine** — the identity on a worn ID (`id-access.md` §3, `examine.md` §5).

There are **no coloured friend-or-foe overlays or nameplates**. A disguise works because nothing on the HUD gives it away.

## 7. What this doesn't redesign

Zone targeting (seven zones, raycast, reticle confirm) and the intent and combat verbs (help/harm toggle, the shove, the drag, hold and choke, handcuffs) are unchanged — see `main-hud.md` §6 and §7. This doc only defines what a weapon does once those systems have already decided *where* and *whether* an action is happening.

## 8. Open questions — explicitly deferred, not designed here

- **Skill/training modifiers to accuracy.** Not assumed to exist. If a skill system exists elsewhere, it would modulate a weapon's base cone — this doc doesn't invent one.

Armor mitigation per zone is designed in `armor.md`.

## 9. Worked example — melee vs. ranged skirmish

| Step | What happens | Combat state |
|---|---|---|
| 1 | Two crew members fight in a corridor — one has a wrench, one has a pistol | Melee attacker within contact range, ranged attacker holding distance |
| 2 | Melee attacker swings | A short windup, then the blow; if the target is still in reach when it ends, deterministic hit on the aimed zone |
| 3 | Ranged attacker fires while backing away | Movement widens their accuracy cone — shot has real chance to miss even though aim looked right |
| 4 | Melee attacker closes the distance and lands a solid hit | Recovery window after the swing briefly opens them up |
| 5 | Ranged attacker, now at a disadvantage in close range, gets shoved | Shoved into the wall behind, they go down for a couple of seconds (§5); a second shove while they're down knocks the pistol to the floor |
| 6 | Fight ends in an arrest | While the ranged attacker is down, the other cuffs them (`main-hud.md` §7) rather than continuing to trade damage |

## 10. Integration notes

- `armor.md` — sits between a resolved hit and the limb.
- `health.md` §2 — per-limb brute and burn; toxin and oxy are systemic.
- `stamina.md` — exertion for swinging, sprinting and sustained fire; exhaustion widens the reticle (§4) and can knock you down (§5 here).
- `examine.md` §5 — magazine count and visible weapon state.
- `id-access.md` §3 — the name others read when deciding whose side you're on.

## 11. Out of scope

- Timed and equipment blocking (riot shields)
- Bracing and crouching for accuracy
- Loose rounds and reloading magazines round by round
- A stun shotgun
- Weapon sway as an exhaustion read (needs aim IK — see `stamina.md` §4)
- What happens after death (`death-cloning-respawn.md`, `observer.md`)
- Weapon crafting or attachments
- Skill/training progression affecting accuracy

