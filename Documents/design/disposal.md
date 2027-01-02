# Disposal — design document

> Status: active

Disposal is a physical network of pipes that moves waste, parcels and the odd person across the station. It plays as /tg/'s does (owner, 2026-12-16): what a player knows from there holds here. What differs is that the pipes are in the world and transit takes real time along them.

## 1. Design philosophy

Same split the electricity doc found in its own domain applies here almost exactly:

- **A network you can trace, cut, and sabotage is good design** — the same "physical causation over hidden RNG" principle already committed to everywhere else, just applied to waste and mail instead of power. Cutting a pipe to catch someone dumping evidence should feel like cutting a pipe, not toggling a detection flag.
- **Instant, invisible, off-map transit is the artifact.** This doc replaces it with real transit time along a real network.

Two rules fall out:

1. **An item entering the network is a real object on a real path**, not a state flag that resolves after a timer. It can be found mid-transit if the pipe carrying it is cut open.
2. **Routing follows the pipes, not a lookup.** Each piece of pipe passes what reaches it on as that piece is built to. Nothing plans a route from one end of the station to the other.

## 2. The disposal unit (chute)

A physical hopper/funnel machine, placed in departments and public areas. It works as /tg/'s disposal unit does: what goes in stays in the unit until the unit flushes.

**Going in** is a plain interaction: drag an item onto the unit, or use it on the unit. A bag used on the unit goes in whole, with what it holds; a trash bag used on it empties into it in one go instead (an empty one just stays in the hand) (`cleaning.md` §5), and so does any carried bag or box dragged onto it. A click with an empty hand opens the unit's window.

**Coming back out.** Anyone in reach can eject everything the unit still holds, onto the floor beside it. The window doesn't list the contents. Once flushed, it is in the pipes (§5).

**Flushing needs pressure.** A pulled handle flushes three and a half seconds after the unit is pressurized (owner, 2026-12-16), the lamps flashing meanwhile, and lifting it in that time calls the flush off. A unit with its screws out won't take a pull. Until the flush takes its load, things and people still go in: pull the handle, climb in, and it takes you. A loaded unit left alone flushes itself about once a minute. A flush empties the pressure and starts the pump again, even if it had been switched off; building up takes about a minute and a half. Everything in a flush leaves together as one load, with /tg/'s flush sound.

**Air and power.** The pump fills the unit with air from its own tile, as /tg/'s does: building pressure takes a little out of the room, and the flush carries it down the pipe to wherever it comes out. In a vacuum a unit never pressurizes. It draws a little power from the area's APC. Without it the pump stops and the window goes dark, as /tg/'s does, though a load already under pressure still flushes (`electricity.md` §4). The handle and Eject are on that window, so what is inside stays until the power is back; someone inside still climbs out.

**What it shows.** The window has the state (ready, pressurizing, off), a pressure gauge, the handle, Eject and the pump switch. Three lamps on the unit tell a passer-by whether it is pressurizing (blinking) or ready (steady), whether something is inside, and whether the handle is pulled; with no power or the screws out only the handle's shows. Examine says none of it, as /tg/'s doesn't. A flush about to go flashes the lamps. The lids move for a flush and for nothing else: putting something in is silent, and ejecting is silent (owner, 2026-12-16).

**Thrown in.** Something thrown at a unit usually drops in, and sometimes bounces off the rim; either is said, to the thrower too.

**Nowhere to go.** A unit with no pipe under it still takes things, and a flush throws them back into the room. A load that reaches the open end of a pipe is thrown out there, and one that reaches another unit is spat out of it.

**Sized by size class, not by an "item" flag.** The unit's accept check keys off inventory's five-tier size-class field (`inventory-storage.md` §4) rather than a type tag. A body is the largest thing that goes through (§8).

**The delivery chute** is a mouth in the wall of the network with no window, handle or pump. It faces one way. Its two doors are shut, and open only for what goes in (owner, 2026-12-28; /tg/'s stand open and shut for the flush). What is pushed, dragged or thrown into its front goes in, a crate or a locker too, wrapped or not, and is flushed at once, people and loose pipe pieces included, as with /tg/'s. Nothing gets in from behind or beside it, by hand either: a 3D adaptation, since /tg/ lets a hand reach it from any side.

**The tagger's hook.** A unit has a mount on its side for one destination tagger, as /tg/'s bin does: hang the one in hand, take it back with an empty hand, and the unit's examine says whether it is there. It drops when the unit is cut free or broken. A chute has none.

**No lock.** A unit takes and gives back for anyone who can reach it, as /tg/'s does.

## 3. The pipe network — physical distribution

**Pipes and machines are real objects, built and taken apart as in /tg/.** The disposal pipe dispenser hands out loose pieces for free: pipe, bent pipe, trunk, junction, Y junction, sort junction, rotator, disposal unit, outlet and delivery chute. It can be unbolted and moved, needs no power, and takes back a loose piece dragged to it. A loose piece is too heavy to pick up: drag it where it goes, turn or flip it, wrench it to bare plating (a crowbar in the other hand lifts the floor tile on the way), which sets a pipe down under the floor where a laid one runs, then weld it. A machine needs a trunk under it, laid first as in /tg/, and once wrenched down a unit, outlet or chute piece is solid. Map authors place finished pipe in the Map Editor (`creative-mode.md` §4).

**The rapid pipe dispenser** is the same job in one hand, as /tg/'s. Its menu, on the dispenser or on the floor, picks the piece and, with Rotate and Flip, which way it lies; examining it up close says both. **Holding the right button aims it like a pistol:** it is raised in one hand at the cursor, the body turning with it, and a ghost of the piece shows on the tile pointed at (a pipe's centred at floor height, not down where it will lie), blue where it would go down and red, with the reason, where it wouldn't. The throw key (R) turns it and Shift+R mirrors it, and a left click lays it. Using it on a floor or bare plating takes half a second and leaves that piece there, already wrenched down (with the same crowbar and obstacle rules, and left loose if they stop it). Wrench mode can be switched off from the same menu, as /tg/'s can: the piece then lies loose on top of the floor, needing no crowbar, and the ghost shows it there. Using it on a loose piece or a broken stub scraps it. Welding is still the welder's. It has no atmospherics or transit tube modes.

**Taking it apart.** A welder cuts a pipe out, or a unit, outlet or chute off, back into a loose piece. A unit opens only with its panel unscrewed, which takes its pump switched off and no full pressure; a chute's panel opens whenever it isn't flushing. A welder or screwdriver used too early says why, instead of going in as /tg/'s would. A unit or chute wrenched down but not yet welded looks like the finished one, so a click on it with something in hand says it isn't welded, where /tg/ says nothing. Pipes and machines can also be broken: a broken pipe leaves a stub on each end, fixed under the floor where it ran, which a welder removes, and a broken machine drops back to a loose piece.

**Under the floor.** As in /tg/, pipes run under floor tiles and show where the plating is bare. A load that spills out lifts the floor tile over it.

**The pieces are /tg/'s:**

| Piece | What it does |
|---|---|
| Straight or bent segment | Passes a load along |
| Trunk | Under a unit, outlet or chute: where a load goes in or comes out. With nothing on it, it throws the load out |
| Junction, either hand | Two pipes merge into the one ahead; an arrow shows which way |
| Y junction | Both sides merge ahead; a load that enters from ahead takes a side at random |
| Sorting junction, either hand | Turns aside what it sorts — wrapped parcels, or those tagged for its destination — and sends the rest ahead |
| Rotator, either hand | Open all four ways; turns whatever comes in right, or left |

Junctions merge and rotators turn; only sorting junctions choose. Pipes join where both are open to each other, so two runs can lie side by side without touching.

**Cutting or breaking a pipe is real sabotage.** Whatever is in that segment spills out physically there, immediately — no hidden loss, no percentage chance of recovery. Anything still behind the cut comes out at the break when it gets there. This directly enables the detection loop in §7.

## 4. Parcels and destination tags

Only something wrapped carries a destination, as in /tg/: a parcel, or a wrapped crate, locker or gas canister. Loose things go wherever the pipes lead.

- **Wrapping.** A roll of package wrapper seals one loose item, off the floor or in the hand, into a parcel drawn to the size and shape of what's in it, so a rod makes a long thin one. Its weight and what it fits in follow the item's size class, as /tg/'s do. Cardboard boxes are wrapped; other storage and anything too heavy to lift isn't. A parcel wrapped off the floor ends up in a free hand. A big one is carried upright against the chest, on both forearms while the other hand is empty. A roll is good for twenty-five, and using up the last leaves its cardboard tube at your feet.
- **Crates, lockers and canisters.** Three sheets wrap a shut one that isn't bolted down, or a gas canister that isn't fastened to a port, into a large parcel. It stays where it stands and can still be dragged and shoved, with what it held and its lock inside; nothing else can be done with it until the paper comes off. An empty hand tears it off. Only a delivery chute takes one into the pipes, and only the outlet or the pipe's end lets it out, sliding the way it comes.
- **Tagging.** A destination tagger is set to one of /tg/'s destinations from its window, opened by using it in hand; using it on a parcel tags the parcel, with a beep and the destination's name; a parcel already bound there takes no notice. A tagged parcel shows a barcode sticker on its side, the same size on every parcel and only smaller where the side has no room. Examine up close reads the tag (`examine.md` §5, §7), the same "printed on the object" convention Cargo's crates use (`cargo.md` §5).
- **Setting one in the Map Editor.** On the Disposal Pipes tab, a Select click on a sort junction opens its settings: whether it takes wrapped parcels, and its destination.
- **Setting a junction.** Using the tagger on a sort junction adds its destination to what the junction turns aside, or takes it off.
- **A note.** One flat sheet of paper (`paper.md` §5) used on a parcel is stuck on top of it, and the sheet shows there; a parcel takes one. The sheet can be pointed at on its own: clicking it reads it where it lies, and the paper round it is still the parcel. Examining the parcel says there is a note. It can't be taken off: it comes away when the parcel is unwrapped.
- **Unwrapping.** Use the parcel in hand; after a second and a half the paper rips off, leaving wrapping shreds at your feet, which a wet mop takes up (`cleaning.md` §3). A wrapped crate, locker or canister torn open leaves them too.
- **Box cutter.** It opens a parcel, held or lying, or a wrapped crate, locker or canister, in half a second: no shreds, one sheet of wrapper saved, straight onto a roll in your other hand if you hold one, and a parcel's contents drop at your feet, as /tg/'s. Until it has a model of its own it is a copy of the kitchen knife; /tg/'s has to be slid open first, which waits for that model.

**One flush is one load with one destination**, as in /tg/: the last parcel put in decides for everything, and an untagged one leaves the load untagged. A load with a person in it follows no tag. To send parcels to different places, flush them one at a time, or feed a delivery chute one every couple of seconds; what goes in within a second and a half of the first leaves with it.

## 5. Transit

A load rides the pipes piece by piece at /tg/'s pace — not a physics simulation inside the pipe.

**First pass: transit is hidden.** In this pass loads travel out of sight and reappear where they come out; they're still really in the pipe, so cutting a segment spills whatever is in it (§3). **Seeing a package travel past** a glass-paneled section is a later pass.

**Travel time scales with real distance along the pipes** — the far side of the station takes longer than a few rooms away, the same "real transit time, not a teleport" principle the cargo shuttle's round trip established (`cargo.md` §6).

**Loads travel independently and simultaneously.** Nothing queues behind anything else.

**A load that goes round a loop stops.** After a thousand pieces it stays in the pipe it is in, as /tg/'s does. The next load to come along pushes it on with it; if someone is in it, it takes the newcomer in and stays.

## 6. The outlet

An outlet buzzes when a load arrives, opens its doors, then a moment later hisses and throws it out in front, the doors shutting only after. Things leave one behind another, a fraction of a second apart, low along the floor: a 3D adaptation, since /tg/ throws the lot at once and its items pass through each other. A multitool turns the throw up or back down, and a light on the outlet shows the setting to anyone who looks.

What arrives stays where it lands until someone takes it. Nothing is deleted, and nothing is sold by itself: waste that reaches Cargo is exported only if someone carries it aboard the cargo shuttle (`cargo.md` §7). An earlier draft let Cargo sweep unclaimed waste straight from the outlet into its exports; that is dropped, as /tg/'s outlet only throws. An outlet that faces out into space throws into space.

### The trash room

Where the main run ends, as on /tg/'s stations: the outlet drops waste on a conveyor, and the crew decides what becomes of it. All of it plays as /tg/'s does unless a difference is named.

**Conveyors** carry whatever is on them, items, furniture, creatures and people, the way they face. Lay them round a corner, or in front of a machine that puts things out onto them, and they bend by themselves. They run at half a run, slower than /tg/'s: a run gets you off one against its direction and a walk doesn't, as there, and loose things take a bend without flying off. A lever starts and stops every belt with its **link number**, or runs them backwards. A multitool on the lever sets how long its belts take over a tile, from half a second, their full speed (/tg/'s is 0.2), to 20. A screwdriver reverses one belt; a multitool switches one belt between the room's power and the cable under it, as /tg/'s wire mode does. Without power they stop. **Nothing on a belt is ever lost**: what comes down on a belt is taken in the air, so nothing bounces off a heap, things on it pass through each other, never jam, are drawn out of the gap between a belt and a wall and off the top of a machine, never fall off a bend, and wait at a shut door. A crate at the open end of a line holds up the ones behind it. An outlet facing a belt lays its load on it, running or not and however far it is set to throw (a sequencer included, where /tg/ would fling it across the room), people and crates one after another. A crate waits inside for the one before it to move on, ten seconds at most; people wait for nothing.

**Link numbers** are how a control knows what it works, instead of wires: a mapper gives a lever and its belts the same number. The same goes for the buttons, consoles and doors below. In a round it goes as in /tg/. A **lever** takes every belt in its builder's sight that no lever works yet, and can't be put down with none there. Belts whose lever was pried up still belong together, and a new one there works them all again. As in /tg/, a belt laid onto a running line stands still, and a lever put down over one is off, until the next time a lever is thrown. A **stacking console** is saved in a multitool, which then gives the machine its link. Drivers, their controllers and blast doors keep what the mapper gave them. A map also saves a lever's speed, a belt's direction and wire mode, and a controller's power and timer. **Anyone may work any of it:** no lever, button or controller here asks for access.

**Built by hand:** two steel sheets lay a belt, running toward the builder and never under their feet, and two more used on a belt lay the next one where it sends things, with the same number; a steel sheet and two lengths of cable to hand make a lever; a steel sheet makes a door button on the wall straight ahead. All three are under Build, Machines in the menu, and a crowbar pries each up again for what it cost, a belt in four seconds. In /tg/ the belts and the lever are first made as loose parts in a lathe; ours come straight from the sheets. **A button built in a round works nothing yet**, and says so when examined: /tg/ pairs one with a blast door through a controller put into it, on the door's open panel, which waits for blast doors to be built in a round.

**The recycler** grinds up what a belt brings it and gives back half of its steel, glass, plasma and wood as sheets. Things with none of those are simply gone, contents and all. A brain or a living creature stops it as a person does, a brain in a bag too. A belt runs through under its wheel, so what it doesn't grind rides on: crates, a dusted person's skeleton, and people, who stop it for ten seconds. The skeleton doesn't stop it: it is bones, with nobody in it to save. It takes things in from behind only, as in /tg/: with the line run backwards they pass under it whole, its own sheets too. **It can be switched off by hand**, and then everything goes on whole to be launched; the stacking machine too, which then leaves the sheets on the belt. /tg/ has no such switch. Breaking its safety with a cryptographic sequencer, so that it crushes them instead, waits for that item.

**The stacking machine** takes sheets off a belt, keeps count and lets out a full stack of fifty as soon as it has one, in front or to the side its mapper picked. Its piston comes down whenever it takes something in or lets a stack out, and the stripe on its front is lit blue only while it is on and has power. Its console shows what it holds and lets out the rest. Destroyed, it leaves the sheets it held.

**The mass driver** throws everything on its plate the way it faces, people included, however much there is: /tg/ stops at twenty things. What the belts bring waits on the plate in a heap, and nothing it throws catches on the door. It throws what lies in the open doorway in front of it too, where the air rushing out may have dragged someone. A crate thrown into space drifts far off, out of the way of the next. A button beside it runs a launch: the blast door opens, the driver fires, the door shuts. The launch controller does the same and also sets the power, counts down, and works the door and the driver one at a time. While it counts it takes nothing but Stop, as in /tg/. A launch, once begun, runs to its end whatever happens to its button or controller, and no other control with its number does anything until it has.

**Blast doors** open only for a button or a controller with their number. They are the toughest doors on the station, hold air while shut, and crush whoever is under them when they close. A crowbar opens one that has no power. A mapper can have one start open, and can have one **shut for launches** of a link number: it shuts before the launch door opens and opens again once that has shut, so a launch costs the room no more than the air round the driver. /tg/ leaves shutting the inner door to the crew. Opening the launch door by itself from the controller does not shut it.

**Air shields** would let a bay open to space without emptying the room. They are not in the game: /tg/'s stand on the door's own tile, one along each side, where our walls leave them no room.

## 7. Security & sabotage

Classic antag uses carry over directly: dumping a body or stolen goods down a chute, hoping it reaches an out-of-the-way outlet unnoticed.

**Detection is physical, never a hidden roll.** Security can eject a loaded unit before it flushes, get to the outlet first, or — the payoff of §3 — cut open a suspicious pipe mid-transit to force its contents out at a chosen point, the same cable-cut detection pattern electricity established for power sabotage (`electricity.md` §6). Whether something is found always depends on someone physically being in the right place at the right time.

## 8. Riding the pipes

People fit in a unit and travel the pipes, as in /tg/ (owner, 2026-12-16). Nothing about the network treats a person differently from any other thing passing through it.

**Getting in.** "Climb in" sits among a unit's verbs, whatever is in your hands: it takes a couple of seconds, moving calls it off, and anyone watching sees it begin. Putting someone else in works the same way: drag them to the unit, then use the unit. Someone knocked down, unconscious or dead goes in like anyone else, and a shove that would knock a person down against a unit puts them in it, still down, so they can't climb straight out.

**Inside.** It works like a seat you can't be seen in: you get out the way you get up from a chair, or just by moving, any time but during a flush. You can't use your hands, and you breathe the air around the unit and see only a little round you. The flush takes you with it, the periodic one included, so hiding in one buys about a minute.

**In the pipes.** You move at the pipes' pace (/tg/'s), unseen, with your view following. The air and fire of the tiles you pass don't reach you; a blast on your tile does. Trying to move makes the pipe clang, loud enough for anyone near to find you. Cut the pipe where the rider is, or ahead of them, and that is where they come out. A rider goes through junctions as any load does, but no parcel's tag steers a load with a person in it.

**Stuck.** A rider whose load has stopped is told so, and trying to move starts them forcing a way out: twenty seconds, anyone near hears the pipe being pried at, and getting knocked down gives it up. Getting through bruises everyone in the load and breaks the pipe, which leaves its stubs and spills what it held. A load still moving gives nothing to push from.

**Coming out.** The outlet buzzes, hisses and throws the rider out with everything else (§6).

## 9. HUD touchpoints

No new permanent chrome.

- Dropping an item in is a plain drag or use-on (§2).
- The unit's window is an ordinary machine screen (`main-hud.md` §4), opened with an empty hand (§2). The destination tagger's is the same kind of screen, opened by using it in hand (§4).
- Wrapping, tagging and unwrapping are ordinary interactions.
- Climbing in and putting someone in are ordinary timed interactions (§8).
- A parcel's destination reads via examine (§4), same as a crate's manifest.

## 10. Worked examples

**A — Routine trash:**

| Step | What happens | Disposal state |
|---|---|---|
| 1 | An engineer clears scrap from a repair job, drops it into the nearest chute and pulls the handle | The unit flushes; the load enters the pipes |
| 2 | It passes through junctions, merging with the main run | In transit, travel time scaling with distance |
| 3 | No sorting junction takes it aside, so it reaches the outlet at the end of the run | Buzz, hiss, thrown out |
| 4 | A cargo tech carries it aboard the cargo shuttle, or leaves it | Feeds Cargo's appraisal and ledger only if carried there |

**B — A parcel to another department:**

| Step | What happens | Disposal state |
|---|---|---|
| 1 | A chemist wraps a beaker, sets a destination tagger to Medbay and tags the parcel | The tag reads via examine |
| 2 | They flush it | The load carries the parcel's destination |
| 3 | A sorting junction that sorts wrapped parcels takes it to the sorting run; a later one that sorts Medbay turns it off toward Medbay | In transit along a different path than example A |
| 4 | Medbay's outlet throws it out | Sits until someone unwraps it |

**C — Security intercepts a cover-up:**

| Step | What happens | Disposal state |
|---|---|---|
| 1 | An antagonist stuffs stolen goods into a chute and pulls the handle | The unit flushes; the goods enter the pipes |
| 2 | A suspicious security officer knows they won't beat it to the outlet | In transit |
| 3 | They cut open a pipe along the likely route | If the load hasn't passed that point yet, it spills out right there — a real, physically-located find, not a lucky roll |

## 11. Integration notes

| Disposal element | Touches existing / needed system |
|---|---|
| Building and breaking pipes | Wrench and welder work, structural damage; Map Editor placement (`creative-mode.md` §4) |
| Chute drop-in interaction | Plain drag or use-on (§2) |
| Unit window and lamps | Machine screens; dark without power (`electricity.md` §4) |
| Junctions and sorting | Physical connectivity, like the cable network (`electricity.md` §3) |
| Parcel and destination tag | Examine system (`examine.md` §5, §7); manifest-as-physical-property precedent (`cargo.md` §5) |
| Parcel size | The item size classes (`inventory-storage.md` §4) |
| Outlet in the cargo bay | Hand-carried to Cargo's exporting loop (`cargo.md` §7) |
| Mid-transit interception / sabotage | Same cable-cut detection pattern (`electricity.md` §6) |
| Recycler and stacker | Material sheets and their stacks; a department that wants steel can feed them |
| Mass driver | Existing throws and vacuum (`atmospherics.md`) |
| Riding the pipes | Getting in and out like a seat (`main-hud.md` §7); shoving (§8) |
| Ejection into space | Existing vacuum-exposure hazard, reused not redesigned |
| Pipe segment placement/authoring | Creative mode's utility-routing tool (`creative-mode.md` §4) |

## 12. Out of scope for this pass

- Exact pipe throughput values (a balancing pass, not a design decision). Travel speed is /tg/'s, about twenty tiles a second.
- Congestion at a junction under heavy simultaneous traffic — loads pass each other
- A parcel model for each kind of crate and locker: the largest parcel's, stretched over it, stands in
- Gift wrap: /tg/'s festive paper round a parcel
- The box cutter's own model and sliding blade
- The cryptographic sequencer: an outlet already answers one as /tg/'s does, throwing ten tiles for good, and the recycler by crushing people
- Pipes between floors and two pipes on one tile
- In the trash room: building, moving and upgrading the recycler, stacking machine, mass driver, blast doors and consoles in a round, which need circuit boards, and loose conveyor pieces to lay by hand
- Full server-side logging of disposal contents beyond what security can physically discover by searching or cutting — server logging, cross-cutting infra

