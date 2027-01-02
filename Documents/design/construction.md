# Construction — design document

> Status: active
> Supersedes: the deferred draft of this file (pre-2026-10 review), which built every structure on a combine grammar that no longer exists and re-zoned areas when walls closed

Covers what an engineer does with a toolbelt and a stack of sheets: re-lay a floor, patch a hull hole, weld a cracked wall back to whole, rebuild a wall or window a charge took out, put up a barricade, and take one down again. It is the constructive half of the structure explosives already breaks (`explosives-destruction.md` §3). It also covers building a machine from a frame (§9a). Fabricators, doors and new deck into space are not part of this pass (§14).

Operatives blow walls, floors and the hull open; this doc is how the crew answers.

## 1. Design philosophy

The native-vs-leftover test, aimed at construction: SS13's build order (wrench the girder, secure the plating, weld it, wire it) is a memorized tool sequence whose order mostly exists to slow you down. Two things in it are real and worth keeping: a wall visibly passes through states you can tell apart, and a few real physical dependencies (you can't plate a girder that isn't there, can't lay a floor tile where there is no plating). The rest is order as a puzzle, and it goes.

Four decisions fall out of that:

- **Building is staged, not one "place wall" action.** A wall goes up in steps you can see, the same reason explosives makes damage a visible ladder rather than a hidden counter (`explosives-destruction.md` §1).
- **The object is the readout.** What a structure needs next is visible on the structure and in its examine text, never in a build menu or a progress panel (`crafting.md` §2's rule, kept).
- **Few tools, each with a clear job.** Two tools and three materials cover the station's structure (§2); machine frames add a screwdriver, wirecutters, cable and parts (§9a).
- **Construction and destruction meet at one state.** A finished wall is explosives' Intact. The building ladder and the damage ladder never cross anywhere else (§9).

## 2. Tools and materials

| Item | What it does here |
|---|---|
| **Welder** | Repairs damaged walls, windows and plating; seals a plated wall; cuts a finished wall's seams and a bare girder apart |
| **Crowbar** | Pries floor tiles up; pulls a cut plate off a girder; lifts a window pane out |
| **Steel sheets** | Hull plating, girders, wall plates, frames, chairs, lockers |
| **Steel rods** | Reinforced floors, steel table frames (crafted from steel sheets or welded back into sheets) |
| **Glass sheets** | Window panes, glass tabletops |
| **Floor tiles** | The walkable surface over plating (including red carpet tiles, pried up from a red carpet, for poker tables) |
| **Wrench** | Takes a reinforced floor up; secures furniture to the floor and frees it; takes pipes out of their line and fits them back (`atmospherics.md` §8) |

Sheets and tiles are real, countable stacks (`inventory-storage.md` §5). Walls and windows have no screwdriver, rod or wrench step, and the only floor that has one is the reinforced floor (§4); machine frames use a screwdriver and wirecutters (§9a).

**The welder works only while lit** (/tg/'s `tool_use_check`, `weldingtool.dm`). Using it in hand switches it on or off, with the igniter's click. Lit, it burns a small blue-white flame at the nozzle, like a jetpack thruster's, and throws a little light, so everyone nearby can see it is on. Off, it still offers its work, and choosing it says the welder has to be on. That covers every welding job: building and repair, pipes, disposal parts, a door's weld and mending a bot. Switching it off partway cancels the job. A welder put away stays lit with its flame hidden. A lit welder is also a worse thing to be hit with (`combat.md` §2).

**A lit welder is an open flame** (/tg/'s `open_flame`, `weldingtool.dm`), at 700 K. Held in a hand or lying loose, it lights plasma gathering on its tile, so one left on a table in a room with a plasma leak sets the room off. In a pocket, bag or belt it lights nothing. Spilled fuel and oil are on the floor, not in the air, so they catch only where the flame is down at them: a welder dropped in a puddle lights it, one held upright over a puddle doesn't, and it does once a flood stands nearly as high as the hand. A swing takes the flame to what it is aimed at, as far as the arm reaches: aim at the floor and fuel a step away catches; aim at a person or a wall and it passes over the puddle. Its strike is a burn (SS14's lit welder, Heat 8 against structures): it holes metal casings, tanks and canisters included, and does nothing to walls, airlocks or windows. A welding fuel tank struck with it goes up at once, as with /tg/'s `welder_act` (`reagent_dispenser.dm`). A gas tank struck warms and springs a leak, and a plasma tank then feeds the flame that holed it. Only a strike, or refuelling at it, reaches a tank: a welder held or left beside one does nothing to it, so it never cooks the tank its holder carries.

**The welder burns fuel** (`weldingtool.dm`; owner, 2026-12-22). It holds 20 mL, /tg/'s 20 units, and spawns full. Lit, it burns 1 mL every 5 seconds (`TOOL_FUEL_BURN_INTERVAL`), so a full one lasts a hundred seconds, and each hit with it burns 1 mL more. A job costs only the time the flame is lit, as nearly every `use_tool` in /tg/ does, so putting it out between jobs saves fuel. It goes out with the last of its fuel, which cancels the job under way, and an empty one won't light. Examining it up close says how much is left.

**Refuelling.** Click a welding fuel tank with the welder off, and it fills up from what the tank holds. Do it with the flame lit and the tank goes up instead (`reagent_dispenser.dm`: "That was stupid of you").

**Securing furniture.** A wrench bolts furniture to the floor tile it stands on, or undoes the bolts, in 2 seconds with a ratchet sound (/tg/'s `default_unfasten_wrench`; owner, 2026-12-10). Bolted furniture can't be dragged. Loose furniture can, and a loose machine has no power and a loose generator makes none and won't start. Vending machines, the jukebox, the water cooler and the portable generator start bolted; lockers start loose. A running generator can't be unbolted. Bolting down needs a floor tile with no other furniture on it. A wrench also fastens a canister to a connector port (`atmospherics.md` §6) and takes chairs and tables apart (§9b).

**Carrying a machine (owner, 2026-12-17).** A microwave, blender, cell charger or booze dispenser starts bolted, to its table or to the floor. Unbolted, it has no power, and someone with both hands empty can pick it up. They hold it in front of them, whatever is in it included, and until they put it down their hands do nothing else and they can't sprint. A click puts it on a table or on a free floor tile next to them with no wall between, still loose (a window or a shut door counts as a wall, and so does a diagonal squeezed between two, as /tg/'s `Adjacent` refuses it); the drop key uses the tile in front of them. Bolting it down where it stands makes it work again, so one built from a machine frame on the floor can be moved to a table. On the floor, it has the tile to itself: no locker, table or other machine is built there. Knocked down, hurt in either arm, or gone, the carrier drops it on the nearest free tile on their side of any wall. When its table is destroyed, it ends up on the floor, loose. /tg/ has these machines dragged and slid onto the table instead; carrying one in both hands reads better in 3D.

**Anyone can build.** Holding the right tool and material is the only requirement; nobody builds faster for their job. The Engineer's advantage is kit and access: a toolbelt, sheets and tiles in their loadout, and the engineering storage. An Assistant who picks up a welder can help.

## 3. How a player builds

Everything in this doc is one action: **use the item in your active hand on a target in the world.** Sheets on a hull hole, a welder on a cracked wall, a crowbar on a floor tile. Hand crafting uses the same action on items (`crafting.md` §2).

**A placement ghost shows what a click will build** (owner, 2026-12-28). With a building material in your active hand, the tile or girder you point at shows the finished piece as a ghost: green where it can go, red with a short reason where it can't, and what it will use against what you hold ("2 / 14 steel sheets"). It covers every step that puts something new down: plating in a hull hole, a cable on open plating, a catwalk or a lattice, the very floor tile you hold on bare plating, a reinforced floor, a girder or a table frame on a floor, the top on a table frame, and the plated girder or the window a girder becomes. The ghost is of what a plain click does, and red only when the click can build nothing there; other choices stay in the radial menu. Repairing, prying and cutting show none, because they put nothing down.

**You build within your hand's reach:** 1.5 m from your arm's shoulder to the tile's near edge, the reach of every hand verb (`inventory-storage.md` §9; owner, 2026-12-05). That covers the tile you stand on and its eight neighbours, and the next tile along a line when you stand toward it. In SS13 you build on a turf next to you, the same one-tile adjacency as any click (`code/_onclick/click.dm`).

**Valid targets light up.** While a tool or material is in your active hand, the things it can act on are outlined, in a style distinct from the ordinary selection outline.

**Every step is timed and interruptible.** Moving away, being knocked down (by wind too) or taking a hit cancels it. **Nothing is spent until a step finishes**, so a cancelled step costs time, never sheets.

**There is no build menu.** No recipe list performs an action; the world does.

## 4. Floors and the hull

A floor has two layers, as `explosives-destruction.md` §3 defines: the floor tile you walk on, and the plating under it, which is the hull and holds the tile's pipes and cables.

| Situation | Action | Result |
|---|---|---|
| Hull hole (no plating) | Steel sheets on the hole, one placement | Plating; the tile is airtight again at once |
| Damaged or Cracked plating | Welder | Plating back to Intact |
| Bare plating | Floor tiles | A walkable floor; cosmetic, you can already walk on plating |
| Bare plating, catwalk or lattice | Cable coil | A length of cable on that tile, joined to its neighbours (`electricity.md` §3) |
| Floor tile, on purpose | Crowbar | The tile comes up into your hands; the plating, pipes and cables underneath are exposed |
| Bare plating | 2 steel rods, 3 s | A reinforced floor |
| Reinforced floor, on purpose | Wrench, 3 s | The two rods come back, or none from a cracked one; the plating underneath is exposed |

The floor is built from the bottom up and every layer shows. Prying a tile never vents a room; only a missing plating layer does.

**Rods hold a reinforced floor down** (owner, 2026-12-28), as around the supermatter. It is /tg/'s reinforced floor (`code/game/turfs/open/floor/reinforced_floor.dm`): the same wrench, rods and times. A crowbar does nothing to it there without a word; here it tells you a wrench is what you need. The plating-coloured floor tile, which /tg/ doesn't have, is an ordinary floor tile and pries up like one.

**Paint goes with the tile.** A floor's tile paint (`creative-mode.md` §2, Tile Paints) belongs to the tile it is on: prying the tile up, breaking it or building a wall on it takes the paint, and a tile laid there later starts bare. This is /tg/'s rule for turf decals, which go when the floor turf is replaced by plating (`/datum/element/decal` detaches when its turf is destroyed, and `ChangeTurf` destroys it). A door built over a floor keeps the floor, and its paint, under it.

**Patching a hole is fast enough to do in the wind.** The room is still venting while you work, and the wind can knock you down and cancel the step (§3). Patching a breach in a suit, ideally with magboots, is meant to be the heroic moment (`armor.md` §3).

**No new deck into space.** Plating goes only where the station already has a floor tile cell. Extending the hull outward is out of scope (§14).

## 5. Air after a patch

**A patched room gets its air back by itself.** Once the hole is sealed, the area's vents push air back in from the distribution network up to their normal target pressure (`atmospherics.md` §4), at a rate you can watch on the air alarm. An engineer can set the air alarm to its refill-after-a-breach preset to speed that up.

Without this, patching a hull hole would save nobody without a suit for the rest of the round, and the patch would mean nothing.

## 6. The wall ladder

| Stage | How you get there | What it looks like | Movement | Light and sight | Air |
|---|---|---|---|---|---|
| Open | — | Floor | passes | passes | passes |
| Girder | Steel sheets on a clear floor tile | A steel frame that joins up with neighbouring girders and walls | blocked | passes | passes |
| Plated | Steel sheets on a girder | Sheets bolted onto the frame, seams unwelded | blocked | blocked | **passes** |
| Sealed | Welder on a plated girder | A finished wall | blocked | blocked | sealed |

**Only the weld seals.** A plated wall looks solid and blocks the view, but air goes through its seams as if it were open. There is no slow leak to track: either the seams are welded or they aren't. The review already dropped partial leaks from cracked walls (`explosives-destruction.md` §3); this keeps the same single rule. The plated stage must look visibly unfinished, through seams, bolts or bare frame edges, so a player can tell it from a sealed wall at a glance.

**Sealed is Intact.** A wall the crew built is a wall like any other: it takes damage, cracks and breaks exactly as `explosives-destruction.md` §3 describes.

**Wall panels are decoration.** A floor tile used on a side of a plain wall or window that faces a room covers that side with a panel in the tile's colour or wood. It changes nothing about the wall's strength or seal. Reinforced walls take no panels. Panels come off before the wall does (§9).

**Build anywhere on existing floor.** A girder can go on any clear floor tile, not only where a wall used to be. Crews can barricade a corridor, close off a breach route or wall in a choke point. Build time, not a placement rule, keeps the crew from turning the vault into a fortress before the operatives arrive (§10). Requiring "a wall used to be here" would need a hidden memory of the map, which breaks "the object is the readout".

**Areas never change.** A new wall separates the air on its two sides, but both sides keep their area, power, access and cameras (`area.md` §3). Construction never re-zones the station, the same rule explosives follows for breaches (`explosives-destruction.md` §4).

## 7. Windows

**The material decides wall or window.** Steel sheets on a girder make a wall; **glass sheets on a girder make a window**, finished in one step with no weld. Building makes no grille and no separate low-wall step; the empty frame a broken dual-grid window leaves (below) is the only grille-like piece. A window is the transparent plate substituted at the plated step, sealed on completion, on a slightly longer timer than plating a wall.

A window blocks movement and air and lets light and sight through. Plain glass only; reinforced windows are out of scope (§14).

**You can knock on glass** (/tg/ `window.dm` `attack_hand`): an empty hand in help raps on any window or pane where you click. Those near, on both sides, hear it and read who knocked; the glass takes no harm. In harm the same click is a punch, which does break it. You knock only where your hand reaches. There is no drumming: the hand needs 0.8 s before the next knock, the same as after a shove or a hug (/tg/ `CLICK_CD_MELEE`).

**A broken dual-grid window leaves its frame** (owner, 2026-12-05; on the dual-grid walls, which every map uses since 2026-12-24). Its glass and its frame take damage separately, by where a hit lands (`explosives-destruction.md` §3). When the glass breaks, the empty frame stays: it still blocks movement, but air passes, so the room vents through it. This is SS13's broken window that leaves its grille behind. Glass sheets on a plain frame glaze it again, the girder's step at the girder's cost. A reinforced frame can't be glazed, since nothing builds a reinforced window; it is cut away instead (§9). On classic maps a window still breaks whole.

**A glass pane is a thin window on one side of a tile** (owner, 2026-12-24: "a glass panel that sits in an empty tile, in any of 4 directions"), like /tg/'s directional window. The tile stays open floor: people stand on it, furniture and machines fit beside the glass, and it takes up to four panes, one a side. A pane stops people, creatures, reach, shots, liquid and air on its own side only, and sight passes. It never shares a tile with a wall, window or airlock; a firelock on open floor may have panes beside it. Hits crack it, and a cracked pane lets air through; the next stage shatters it and leaves a glass shard. One glass sheet used on open floor puts a pane up on the side of the tile that was clicked, in two seconds; a crowbar lifts it out again and hands the sheet back, nothing if it was cracked. Moving one is taking it out and putting it up elsewhere.

## 8. Salvage

Destroyed structures drop real salvage you can pick up (`explosives-destruction.md` §3):

- **Non-devastating hits strip steel walls to a standing girder** and drop their degraded plating (one steel sheet, or one reinforced steel sheet for reinforced walls), matching `/tg/station`'s `dismantle_wall`. Engineers can plate and weld the standing girder straight back into a wall (§6), or cut it apart for steel sheets (§9).
- **Devastating blasts** (at least 1.5 times the wall's full integrity) obliterate the girder too and vaporize epicenter salvage; moderate blasts on other structures stay bounded to a single primary salvage item (up to 24 salvage spawns per blast wave) and strip floor tiles to bare plating without dropping loose floor tiles.
- **Non-blast destruction** of girders, window frames, doors, firelocks, grilles, furniture, and machines drops degraded salvage (half clean dismantling yield rounded down, minimum 1; glass sheets shatter into shards; violent machine destruction loses circuit boards and delicate stock parts).

Materials are finite: a loadout's stacks plus a stocked engineering closet. Salvage is one other source, and the recycler (`disposal.md`, "The trash room"), which gives back half of the steel and glass in what is thrown away, the other; so an operative breach feeds the crew's repairs, and "do we fix the vault wall or the corridor floor first?" is a real choice.

## 9. Repair and deconstruction

**Repair.** A welder returns a Damaged or Cracked wall, window or plating straight to Intact in one step (`explosives-destruction.md` §3). A Destroyed one is rebuilt (§6, §7), not repaired.

**Deconstruction runs the ladder backwards, from Intact only.** A damaged wall is repaired first; it can't be taken apart while damaged.

**Panelling comes off first.** A wall or window with a floor-tile panel on any side can't be taken apart until every panel is off. A crowbar used on the wall from any side pries one off, the face you click first, and hands its tile back. In SS13's top-down view a wall has no faces to pick between; in 3D, having to turn the camera to the right face hid the action.

| From | Action | To | Returns |
|---|---|---|---|
| Sealed wall | Welder: cut the seams | Plated | — |
| Plated | Crowbar: pull the plate off | Girder | steel sheets |
| Window | Crowbar: lift the pane out | Girder | glass sheets |
| Girder | Welder: cut it apart | Open | steel sheets |
| Empty window frame (dual-grid) | Welder: cut it apart | Open | steel sheets |
| Glass pane | Crowbar: lift it out | Open | its glass sheet |

Deconstruction takes clearly longer than building, and it makes no debris. Anyone can do it, operatives included: quietly cutting through a side wall instead of blowing it is fair play.

**Reinforced walls can be repaired, not deconstructed or built.** The vault and other reinforced walls still need explosives to open, so the vault stays the operatives' C4 problem.

**One exception: a reinforced window's empty frame** (owner, 2026-12-06). Once its glass is shot out it is a bare frame, not a reinforced wall, and nothing else would seal the breach. A welder cuts it away, about twice as long as a plain frame, and the engineer builds a plain window from a girder in its place. In SS13 the grille a broken reinforced window leaves is cut away too, with wirecutters there; here the frame is steel, so it takes the welder like every other steel step.

**The contrast is the point.** Deconstruction is slow, quiet, tool-gated and gives material back. A breach is instant, loud, and leaves salvage at best. Same structure, two exits.

## 9a. Machine frames

A machine is built from a frame, in /tg/'s order (`/obj/structure/frame/machine`, `code/game/machinery/machine_frame.dm`). **The circuit board says which machine it becomes**: one frame, many machines. The parts the board asks for go in, in any order.

| From | Action | Result |
|---|---|---|
| Clear floor | 5 steel sheets: Build machine frame | Empty frame, loose, facing the builder |
| Empty frame | 5 cable | Wired frame |
| Wired frame | A circuit board | Boarded frame |
| Boarded frame | Each part the board lists | The part goes into the frame |
| Boarded frame with every part | Screwdriver | The board's machine, facing as the frame did |

Sheets on a clear floor offer two things: the girder stays the plain click, and the frame is the second choice on the radial.

**Backwards, each step returns what it took.** A crowbar pulls the board and parts out; wirecutters take the cable; a welder cuts apart an empty, unbolted frame for its sheets (/tg/ `code/game/machinery/constructable_frame.dm`). On a finished machine, a screwdriver opens the maintenance panel and a crowbar then takes it back to a wired frame, bolted if the machine was, dropping the board, the parts and anything it held (/tg/ `default_deconstruction_crowbar`, `code/game/machinery/_machinery.dm`). What comes out lands on the side facing whoever took it apart, just clear of the frame and side by side, never inside or under it; a wall, a hole or a neighbouring machine on that side sends it round to the next side. /tg/ drops it all on the machine's own tile, where a sprite can't hide it; a 3D frame can. Machines already on the map come apart the same way. One standing on a table (a microwave, a cell charger) leaves no frame, because a frame doesn't fit on a table: it drops the frame's steel and cable with the rest, a departure from /tg/, where the frame lands on the table's tile. Cutting a frame apart takes about as long as building it, an exception to §9: it is /tg/'s 2 seconds.

- **The frame says what it needs.** Examine gives the next step and the parts still missing; a board's examine lists what it takes (/tg/ `code/game/objects/items/circuitboards/circuitboard.dm`). There is still no build menu (§3). The frame's wiring and circuit board meshes appear at the wired and boarded stages (matching /tg/'s `box_0` / `box_1` / `box_2` states); individual installed part models come later, with examine as the parts readout.
- **A machine keeps its board and parts.** They stay inside it as the real items (/tg/'s `component_parts`), so taking it apart drops the very parts that went in, at the grade and charge they were, never new, full ones. A built machine comes without the stock a mapped one starts with. An SMES runs on the five megacells put into its frame, charged as they were, the way /tg/'s SMES takes its capacity from its batteries, and the chem and booze dispensers hold the power cell put into theirs. A machine already on the map starts with the basic parts its board lists; a mapped SMES starts with five high-capacity megacells (/tg/'s `smes/full`). A saved station keeps which parts a machine holds, but, like every stored resource, not a cell's charge (persistence-save.md §3).
- **Nothing is lost quietly.** What went into a frame is inside it: blow the frame apart and it drops. A destroyed finished machine stays destroyed (`explosives-destruction.md` §9).
- **A new frame is loose.** Pull it where it belongs and wrench it down (§2). Most boards need it bolted before they go in, and keep it bolted while they are in. The boards /tg/ marks `needs_anchored = FALSE` go into a loose frame and finish it there, and the machine comes out loose, unpowered until it is bolted down: the cell charger, microwave, PACMAN, emitter, tesla coil, grounding rod, blender and booze dispenser. /tg/'s gibber and chem dispenser are on that list too, but ours have no floor bolts yet, so they need a bolted frame. Holding one of the others at a loose wired frame still offers to put it in, and says to bolt the frame down first, rather than offering nothing. A loose frame finishes on the tile it was pulled to.
- **Every frame on a map works.** A frame placed by a map is a working one, loose and empty.
- **Anyone can build** (§2), and the steps are timed and interruptible like every other (§3).
- **Supported machines.** Every part list is /tg/'s `req_components` (`code/game/objects/items/circuitboards/machines/machine_circuitboards.dm`), except the jukebox and cargo pad, which have no /tg/ board. /tg/ renamed the manipulator to the servo; SS3D keeps the manipulator.

  | Machine | Parts | /tg/ board |
  |---|---|---|
  | Cell charger | 1 capacitor | `cell_charger` |
  | Microwave | 1 micro laser, 1 matter bin, 1 capacitor, 2 cable, 2 glass sheets | `microwave` |
  | P.A.C.M.A.N. generator | 5 cable, 5 steel sheets. Must be switched off before crowbar teardown | `pacman` |
  | Emitter | 1 micro laser, 1 manipulator | `emitter` |
  | SMES | 5 cable, 5 megacells, 1 capacitor | `smes` |
  | Tesla coil | 1 capacitor | `tesla_coil` |
  | Grounding rod | 1 capacitor | `grounding_rod` |
  | Gibber | 1 matter bin, 1 manipulator | `gibber` |
  | Blender | 1 manipulator, 1 matter bin | `reagentgrinder` (the All-In-One Grinder) |
  | Booze dispenser | 2 matter bins, 1 capacitor, 1 manipulator, 1 glass sheet, 1 power cell | `chem_dispenser/drinks/beer` (inherits the chem dispenser's list) |
  | Chem dispenser | 2 matter bins, 1 capacitor, 1 manipulator, 1 glass sheet, 1 power cell | `chem_dispenser` |
  | Cryotube | 1 matter bin, 1 cable, 4 glass sheets | `cryo_tube` |
  | Sleeper | 1 matter bin, 1 manipulator, 1 cable, 2 glass sheets | `sleeper` |
  | Jukebox | 1 capacitor, 1 micro laser, 2 cable, 1 glass sheet | none: an SS3D recipe in line with comparable machines |
  | Photocopier | 1 scanning module, 1 micro laser, 1 matter bin | `photocopier` |
  | Cargo pad | 1 matter bin, 1 micro laser, 1 capacitor, 2 cable | none |
  | Civilian bounty pad | 1 scanning module, 1 micro laser | 1 scanning module, 1 micro laser, 1 card reader (SS3D has none) |

  - **Any grade fills a slot.** A board names a basic part, and any grade of that part takes the slot, as /tg/'s `req_components` do: a super capacitor where a capacitor is listed, a bluespace megacell in an SMES, any power cell in a dispenser. A megacell is not a power cell, nor the other way round.
  - **The gibber, blender and cryotube have no gameplay yet.** They are buildable anyway, so a room can be put back as it was mapped; building one gives the same prop the map places.
- **Boards and parts** are placed by the maps until there is a fabricator. Upgraded parts come from mappers now and from cargo later (owner, 2026-12-18).

### Upgrading a machine

/tg/'s stock parts come in four grades; the higher the grade, the better the machine that holds them (`code/modules/research/stock_parts.dm`).

| Part | Grade 1 | Grade 2 | Grade 3 | Grade 4 |
|---|---|---|---|---|
| Capacitor | capacitor | advanced | super | quadratic |
| Scanning module | scanning module | advanced | phasic | triphasic |
| Manipulator (/tg/'s servo) | micro | nano | pico | femto |
| Micro laser | micro laser | high-power | ultra-high-power | quad-ultra |
| Matter bin | matter bin | advanced | super | bluespace |

Power cells and megacells keep the grades they already have (`electricity.md` §3). Of the machines so far, only the photocopier takes a scanning module (`paper.md` §9).

**The Rapid Part Exchange Device (RPED)** is a tool that holds up to 50 stock parts and cells, and nothing else (/tg/ `code/modules/research/part_replacer.dm`). Used on a machine:

- **Panel open:** each part is swapped for the best strictly better part of its kind the RPED holds, and the old part goes into the RPED. Equal or worse parts are left alone.
- **Panel shut:** it lists the machine's parts and changes nothing.
- **On a boarded frame:** it puts in the parts the frame still lacks, best grade first.
- **On a loose part or cell:** it scoops it up, so parts never need putting down to load it.

It opens in hand like a box to show and sort what it carries. It is held and aimed as a rifle is (the pipe dispenser as a pistol): hold the right button to raise it at what it points at, from the hip, or at the shoulder with the other hand on it, and a click does the above. It sounds as /tg/'s does (`rped.ogg`).

There is no taking a single part out by hand; a part comes out by RPED swap or by crowbar teardown, as in /tg/. The bluespace RPED, which works at range with the panel shut, is left out.

**What better parts do** (owner, 2026-12-18: /tg/'s `RefreshParts`):

| Machine | Effect |
|---|---|
| Cell charger | Charge rate × the capacitor's grade |
| SMES | Capacity is the sum of its cells; input and output rates × the capacitor's grade |
| Emitter | A better micro laser fires faster (delay 12 − 2×grade s, down to 2.4 − 0.4×grade); a better manipulator draws less power (350 − 50×grade, against 300 at grade 1) |

The other machines take better parts but don't change with them yet, as the gameplay behind their /tg/ effect isn't here.

**Examine shows a machine's parts while its panel is open.** /tg/ shows them only to a research scanner, which SS3D doesn't have; this is a stopgap until it does (owner, 2026-12-18).

Feel: building the frame ~2.5 s, wiring ~2 s, board and parts ~1 s each, screwdriver ~0.5 s, crowbar and wirecutters ~2 s.

## 9b. Freestanding furniture construction and deconstruction

Freestanding furniture reuses the same physical assembly graph and tile placement rules, with reversible material recovery and position/orientation preservation across transformations:

| Object / stage | Build input & time | Next stage / swap | Deconstruction tool, gates & return | /tg/ precedent |
|---|---|---|---|---|
| Steel table frame | 2 steel rods on clear floor (2 s) | +1 steel sheet (2 s) → steel table; +1 glass sheet (2 s) → glass table | Wrench (3 s, clear surface) → 2 steel rods | `table_frames.dm` |
| Steel table | From steel frame | Screwdriver (2 s, clear surface) → steel table frame + 1 steel sheet | Wrench (4 s, clear surface) → 1 steel sheet + 2 steel rods | `tables_racks.dm` |
| Glass table | From steel frame | Screwdriver (2 s, clear surface) → steel table frame + 1 glass sheet | Wrench (4 s, clear surface) → 1 glass sheet + 2 steel rods | `tables_racks.dm` |
| Wooden table frame | 2 wood planks on clear floor (1.5 s) | +1 wood plank (2 s) → wooden table; +1 red carpet tile (2 s) → poker table | Wrench (3 s, clear surface) → 2 wood planks | `sheet_types.dm` / `table_frames.dm` |
| Wooden table | From wood frame | Screwdriver (2 s, clear surface) → wooden table frame + 1 wood plank | Wrench (4 s, clear surface) → 3 wood planks | `tables_racks.dm` |
| Poker table | From wood frame | Screwdriver (2 s, clear surface) → wooden table frame + 1 red carpet tile | Wrench (4 s, clear surface) → 1 red carpet tile + 2 wood planks | `table_frames.dm` (`/obj/item/stack/tile/carpet`) |
| Office chairs, every colour | 5 steel sheets on clear floor (2 s) | — | Wrench (2 s) → 5 steel sheets | `sheet_types.dm` + `chair.dm` (`buildstackamount = 5`) |
| Dinner booth | 2 steel sheets on clear floor (2 s) | — | Wrench (2 s) → 2 steel sheets | SS3D seat furniture |
| Ordinary, wardrobe and utility lockers with no lock (biohazard, fire, oxygen, radiation, tools, freezer, clown, mime) | 2 steel sheets on clear floor (1.5 s); starts empty | — | Welder (4 s; requires open, unlocked, empty, unbolted) → 2 steel sheets | `closets.dm` |
| Lockers with a lock: secure, departmental, reinforced and syndicate (taken apart only) | Not craftable (see exclusions below) | — | Welder (4 s → 2 steel sheets; 6 s → 2 reinforced steel sheets for the reinforced ones; requires open, unlocked, empty, unbolted) | `closets.dm` / `secure_closets.dm` |

**Intentional deviations & exclusions:**
- **Surface clutter guard (3D safety):** tables refuse tabletop removal and wrench dismantling while loose items, a machine or a person rest on their surface so nothing falls unexpectedly or clips through a replaced tile. A table destroyed under someone drops them to the floor, unhurt.
- **Empty-locker welder gate (3D safety):** SS3D requires lockers to be emptied before welding them apart (rather than `/tg/`'s spill-on-deconstruct) so players cannot accidentally weld apart a stocked locker and scatter dozens of items into walls or floor seams.
- **No free stock or privileged access:** only lockers with no lock and no stock can be built from steel sheets. Those with a lock can only be **taken apart** until locks and access can be assembled.
- **Carpet tile reuse:** a crowbar pries a red carpet up into stackable carpet tiles, so a poker table uses real carpet, as in /tg/.
- **Excluded existing furniture:** plastic chairs (SS3D has no plastic sheets, and steel is not substituted), supply crates (Cargo's, with a manifest and a lock), and paper bins (building one would give 30 free sheets of paper).

## 9c. Posters

A poster is something anyone can put up and anyone can take down, as in /tg/ (`code/game/objects/effects/posters/poster.dm`). Two rules are the owner's (2026-12-19): hanging is silent, and a rip leaves a ripped poster.

- **One rolled poster item for every kind.** It remembers which poster it holds and shows that poster's print on the outside of the roll, in the hand and in the inventory, so it looks like the same poster from wall to hand and back. /tg/ shares one `rolled_poster` icon (`contraband.dm`), a plain roll; here the roll is a 3D model that carries a print, and one fixed print made every poster look like the Lusty Xenomorph. Its name says which one too: "rolled poster - Lusty Xenomorph".
- **Hanging.** Use the poster on a finished wall (plain, reinforced or dual-grid, panelled or not) while standing on the floor cell directly in front of the face. Standing diagonally is refused ("Stand in line with the wall"), as is a window, a door or a girder ("Needs a finished wall"; /tg/ needs a closed turf). Hanging takes 3.7 s (/tg/ `PLACE_SPEED`) and makes no sound: /tg/'s mechanical whir doesn't fit paper (owner, 2026-12-19). The poster stays in your hand until the wall takes it. If you move, get hurt or cancel, nothing changes.
- **No room.** A wall face takes one low wall mount, and a poster also needs the two faces beside it on the same wall free: the face slots stand in for /tg/'s "no room!" count of things on a wall, which belongs to 2D pixel stacking.
- **Taking it down.** Wirecutters take it down in 3 s, about as long as hanging it, and it goes back into your free hand, else to the floor at your feet, ready to hang again. /tg/'s `wirecutter_act` is instant; here playtesting found that out of step with the slow hang (2027-01-02). If you move, get hurt or cancel, it stays up.
- **Ripping it.** A plain click with an empty hand rips it down in 3 s, and anyone in sight sees it (/tg/ `attack_hand`, `tear_poster`). /tg/ rips at once; the delay is the owner's (2027-01-02), and it also forgives a stray click, which is easier in 3D. If you move, get hurt or cancel, the poster stays up. Scraps showing its print fall at your feet, where /tg/ leaves none (owner, 2027-01-02): litter that a mop takes up, one heap to a tile. Its torn edges stay on the wall as a ripped poster (/tg/ `/obj/structure/sign/poster/ripped`), shaped like the poster (portrait or landscape) and still showing its print. It can't be ripped again or taken down whole, and it keeps the face, so nothing new hangs there until wirecutters clear it, which leaves nothing.
- **From the front only.** Hanging, cutting, ripping and clearing all happen from the floor cell in front of the face, the cell the poster belongs to for sight ([fov.md](fov.md)).
- **When the wall goes, the poster goes with it**, like every wall mount. /tg/ drops a sign backing that can't be hung again.

## 10. Feel targets

Exact numbers are a balancing pass. These set the intended feel for a short round:

| Action | Target |
|---|---|
| Lay a floor tile | ~1 s |
| Patch a hull hole | ~3 s, short enough to finish in the wind |
| Weld a repair | ~4 s |
| Rebuild a wall, girder to sealed | ~15 s across its three steps |
| Deconstruct | about twice the build time |

Patching a breach is fast and heroic; fortifying costs real time while the operatives are on the clock.

## 11. HUD touchpoints

No new permanent chrome. Everything below is temporary or lives on the object.

- **Progress ring** over the target while a timed step runs, for every timed action in the game (defusing and medical too). It shows done, and on a cancel a brief reason ("Knocked down", "Moved away").
- **Placement ghost** with its fail reason and cost (§3).
- **Valid-target outline** while a tool or material is in the active hand (§3).
- **Examine** shows a structure's stage and its next step with the tool or material it needs, e.g. "Plated girder. Seams unwelded: a welder would seal it." (`examine.md` §5, §7).
- **Radial menu verbs and nested build categories:** where a held material offers several constructions on a target (such as steel sheets over clear floor, or in-hand material conversions), the root wheel shows a single **Build** category alongside ordinary actions (Examine, Drop, Drag). Opening **Build** replaces the wheel in place with arbitrary-depth domain categories (e.g. `Furniture` → `Seating` → `Office chairs`, or `Furniture` → `Lockers` → `Wardrobes` → `Classic` / `Bright`, keeping each wheel compact at ≤ 5–6 choices) and leaf items showing their rendered 3D item icons and names; single-option categories flatten automatically so unambiguous steps (like steel rods or wood planks on clear floor) stay one click away. Clicking the central hub steps back up one level (or closes at the root).
- **Sound, smoke and particles** carry the work: welding hisses and throws sparks, a crowbar pries, and a sheet, tile or pane clunks into place. Active building and assembly steps emit light rising smoke puffs and spinning material particles (plate scraps for steel, shards for glass, splinters for wood, components and wire clippings for electronics/wiring), ending in a crisp completion puff when the stage finishes. Nuts, bolts and gears come only out of something with a mechanism: a machine, its electronics, or a door. The same rule holds when something is hit or broken, so a plain steel wall, table or locker sheds only scraps whether it is being built, shot or blown apart. They are the primary feedback alongside the ring.
- **Hands stay clear of consumable stacks while working** (3D readability): during timed building and assembly steps that consume a material, tile, cable, board or part, that held item hides in hand until the step completes, cancels, or leaves the hand, so sheets and panels do not clip through the work pose. Tools (welder, crowbar, wrench, wirecutters, screwdriver) always stay visible in hand.
- **The air alarm on the wall** is the readout for a room refilling after a patch (§5).

A paper engineering quick reference in the engineering closet is a possible later aid if testers can't work out the steps. The PDA construction guide waits for the PDA (`crafting.md` §2).

## 12. Worked examples

**A — Patching a breached corridor:**

| Step | What happens | System state |
|---|---|---|
| 1 | A bomb blows the corridor floor through to space (`explosives-destruction.md` §8 E) | Hull hole; the corridor vents; wind pulls toward the hole |
| 2 | An engineer in a suit and magboots holds steel sheets over the hole | Green ghost, "1 / 20 steel sheets" |
| 3 | The wind knocks them down halfway through | Step cancelled, "Knocked down"; no sheets spent |
| 4 | They brace and patch it in ~3 s | Plating; the hole is sealed |
| 5 | The corridor's vents refill it; the engineer sets the air alarm to refill | Pressure climbs back on the alarm; the crew can take their masks off |
| 6 | Floor tiles go down over the bare plating | Cosmetic; the corridor looks whole |

**B — Rebuilding the blown wall:**

| Step | What happens | System state |
|---|---|---|
| 1 | The charge took the wall out, girder and all | Open to the next room. A weaker hit would have left the girder standing (§8), and the rebuild would start with plating it |
| 2 | Steel sheets on the tile | Girder: blocks movement; air and sight pass |
| 3 | Steel sheets on the girder | Plated: blocks sight; air still passes |
| 4 | Welder on the plate | Sealed: an Intact wall; the two rooms' air is separate again; both keep their areas |

**C — A barricade, and an operative's answer:**

| Step | What happens | System state |
|---|---|---|
| 1 | Two crew build a line of girders and plates across the corridor to the vault | Sight blocked; air passes until welded |
| 2 | They weld it before the operatives arrive | A sealed wall on what was open floor |
| 3 | An operative cuts the seams with a welder and pulls a plate off | Slow and quiet, but a route opens without spending a charge |
| 4 | The vault's reinforced wall can't be cut | The vault still needs C4 |

## 13. Integration notes

| Construction element | Touches |
|---|---|
| Floor tile and plating layers, hull holes, salvage | `explosives-destruction.md` §3 |
| Sealed = Intact; damage on built walls; repair to Intact | `explosives-destruction.md` §3 |
| No re-zoning when walls go up or come down | `area.md` §3, `explosives-destruction.md` §4 |
| Refill after a patch | `atmospherics.md` §4 (vents, air alarm presets) |
| Canisters on connector ports; pipes taken out and fitted | `atmospherics.md` §6, §8 |
| Working in vacuum and wind | `armor.md` §3 (suit seal, magboots), `atmospherics.md` |
| Stacks of sheets and tiles | `inventory-storage.md` §5 |
| Use-item-on-target action | shared with `crafting.md` |
| Machine frames, hand assembly | `crafting.md` §2a, `electricity.md` (what a built machine draws) |
| Examine stage and next-step text | `examine.md` §5, §7 |
| Radial verbs, outlines | `main-hud.md` |

## 14. Out of scope for this pass

- **Doors.** Rebuilding or building a door needs electronics and access, which machine frames (§9a) don't cover. A destroyed door stays destroyed this pass
- **Fabricators**: nothing prints boards or parts
- **Making light floor tiles**, for later. They only come from prying up a light floor the map already has. /tg/ makes one from a glass sheet, five lengths of cable and an iron sheet (`code/datums/components/crafting/tiles.dm`)
- **Repairing broken machines and furniture**: a broken one is built again (§9a, §9b)
- **Eye damage from welding.** /tg/ hurts the eyes of anyone welding without protection (`tool_flash`). SS3D has no eye damage, so it waits for that. The welding mask already shields the eyes from a flash (`health.md` §5a)
- **People doused in fuel**, whom /tg/'s lit welder sets alight. SS3D doesn't put fuel on people
- **Posters:** the glass-shard booby-trap, mood and beauty, holiday and random posters, contraband as a trait, printing them and burning them (§9c)
- **Computer consoles**, which need /tg/'s computer frame
- **The bluespace RPED**, and better parts' effects on the machines that have no gameplay for them yet (§9a)
- **New deck into space**: lattice, catwalks, plating beyond the station's existing floor, hull extensions
- **Reinforced walls and windows**: building or deconstructing them (repairing them is in)
- **Glass panes**: unscrewing one and pushing it about loose, as /tg/ does with its directional windows (§7), and repairing a cracked one
- **Grilles**
- **Screwdriver, rod and wrench steps** in walls, windows and ordinary floors (reinforced floors have theirs, §4)
- **A build menu, blueprints or multi-tile templates**, and RCD-style instant building
- **The PDA construction guide**, until the PDA exists
- **Area changes from construction**, by the 2026-10 review (`area.md` §3)
- Exact material costs and timings (a balancing pass; §10 sets the feel)
- Multi-deck construction: the station is a single plane (`vision.md` §3)
- Load-bearing structure beyond the stages above
