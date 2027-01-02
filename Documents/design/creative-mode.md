# Creative Mode & Map Authoring — design document

> Status: active

How maps get made: the in-game **Map Editor** an admin opens to build or change a station, what it can place, how a map is checked before it's played, and how a finished map gets from one person's editor into everyone's game. It also covers bringing an existing SS13 map in as a starting point.

## 1. Design philosophy

**An authoring tool, not a gamemode.** The Map Editor is something an admin opens in **any** session — on an empty server, between rounds, or in the middle of a playtest to fix a wall. It isn't a special round type with its own role. That keeps the loop short: build, play a round on it, open the editor again, fix what the round showed you. A dedicated Builder gamemode is a later pass (§15).

**It builds real data, not a parallel sandbox.** Every wall, door, area and device placed in the editor is the same object every other doc already reads and writes. There's no separate "creative buffer" to reconcile later, which is what makes a saved map genuinely playable.

**The editor's palette is a deliberate exception to "no abstract menu."** Everywhere else in this project, a floating menu independent of the world is exactly what gets redesigned away. The editor is different in kind: it's an out-of-fiction authoring context, the same carve-out round config's settings screen makes (`round-config.md` §1). Confining the exception to this tool keeps it from becoming precedent anywhere else.

**Cover what a playable map needs, then grow.** The editor's first job is to make every map a supported gamemode can run on buildable without leaving the game. Every device from every system doc is the eventual goal, not the first pass.

## 2. The Map Editor

An admin opens it from the in-game admin tools. While it's open, the admin flies a free camera over the station and builds with a palette.

**The palette is grouped by what you're placing** — floors, walls, wall attachments (lights, alarms, APCs), furniture and devices, items, pipes and cables, and markers (spawn points, areas). The groups follow how a map is layered, so it's always clear what a placement will sit on top of or replace.

### The palette's layout

**Written for someone who has never mapped SS13.** The first people outside the project to build a station arrive with no SS13 vocabulary, so tab and sub-tab names are plain words (*Subfloor*, not *Plenum*; *Starting Air*, not gas markers). The entries themselves keep their in-game names (an SMES is called SMES), which is what an SS13 veteran searches for and what examining the object in a round shows.

**An object goes where it sits, not with the system it serves.** An APC is a wall attachment even though it belongs to the power network; a vent stands on the floor with the machines even though it belongs to atmospherics. This keeps the layering promise above: the tab you took something from tells you what it occupies. When an object exists both as a placed structure and as something you carry (a floor tile, a cable coil, a sheet of steel), what you place decides: the placed form follows its layer, the carried form is an item.

Five tabs, each sub-tab in the order a room gets built (§13 example A):

| Tab | What it holds | Sub-tabs |
|---|---|---|
| **Upper** | Everything the crew walks on, through, or past | **Floors** · **Walls & Windows** · **Doors** · **Wall Panels** (the panelling crew fit from floor tiles, painted face by face; cosmetic) · **Wall Mounts** (lights, switches, alarms, APCs, posters) · **Furniture** (tables, seats, plants, lockers, crates) · **Machines** (anything powered or interactive that stands on the floor: vendors, kitchen and medical machines, SMES and generators, vents and scrubbers, disposal bins) · **Decals** · **Tile Paints** (/tg/'s floor tile colours, named by colour rather than department, since /tg/ itself paints chemistry yellow and virology green: Dark Blue, Red, Yellow, Blue, Purple, Brown, Green, Grey, Black, White, Dark Green, Dark Red, Maroon; cosmetic) |
| **Lower** | The runs laid under the floor, dragged out tile by tile | **Subfloor** (plenum, lattice, catwalk) · **Cables** · **Gas Pipes** (with the valves, pumps, filters, mixers and meters that sit inline on them) · **Disposal Pipes** |
| **Items** | Anything lying loose at round start, grouped by what it *is*, not who uses it | **Tools** · **Materials & Parts** · **Clothing** · **Medical** · **Food & Drink** · **Devices** (IDs, PDAs, headsets, radios) · **Weapons** · **Botany** (seeds, fertilisers, garden tools) · **Containers** (beakers, bottles, boxes) · **Misc** |
| **Substances** | What fills a tile rather than standing on it | **Liquids** (spills: water, blood, oil and the rest; below) · **Gases** (a cloud of any gas the station's air carries; below) · **Starting Air** (what a room's air starts as) |
| **Scripts** | The markers of §2's list — things a player never sees as an object | **Spawn Points** (jobs and antagonists) · **Rooms** (areas, §7) · **Creatures** (space carp, `npcs.md` §7) · **Patrol** (bot patrol beacons, `bots.md` §2) |

Lower mirrors §4's three run types one for one, under the subfloor they all rest on. Substances keeps the liquid, the gas and a room's starting air side by side, so an author setting up a flooded hall or a plasma leak finds everything that fills a tile in one place (owner, 2026-12-20). Items are grouped by kind because each item then has exactly one obvious home; a crowbar belongs to every department but is only ever a tool. Objects a mode's fit check requires (§8), such as the nuclear device and its disk, are filed like anything else — the device with the machines, the disk with the devices — and the fit check names what's missing so search can find it.

**Search reaches the whole palette.** Typing a name finds the entry in any tab and shows which tab it lives in, so knowing where something is filed is never a requirement for placing it. Searching by department ("security") turns up that department's items, and a heading's name everything under it in every tab ("janitor": the carts, the janicart's key and attachments, the mop and the bucket), which covers stocking a room without grouping items by department.

**Big sub-tabs get headings, not more tabs.** Once a sub-tab passes roughly twenty entries it is divided under headings (Machines under Atmos, Power, Kitchen, Medical, Vendors, Disposal; Tools under Engineering, Janitorial, Kitchen, Medical; Clothing under uniforms, shoes, headwear and so on), which gives the per-department view a veteran mapper expects. A heading becomes its own sub-tab only when it holds about a dozen entries *and* a newcomer can tell which side of the line an object falls on. A sub-tab with nothing in it is not shown, and nothing appears in the palette ahead of the system that makes it work. The editor reopens on the tab last used, and on Upper › Floors the first time.

**The eraser is not a palette entry.** It's a tool beside the others, because it clears every kind of placement the same way (below).

**Placing works like placing anything in the game.** A selected entry follows the cursor as a preview on the tile it would occupy; rotate it, then click to place. What gets placed is the **finished object** — a sealed wall, a working door, a device in its default state — with no material cost and no build stages. Placing onto a tile resolves adjacency (wall joins, pipe connections) exactly as a normal build would.

**Loose things can stand at any angle.** Dragging while placing turns loose furniture, small machines and items off the grid. Walls, doors, wall mounts, pipes and furniture that joins up keep to the four directions.

**Small machines go on tables (owner, 2026-12-17).** A microwave, blender, cell charger or booze dispenser is only placed on a tile that has a table, and stands on it. If its table goes, it drops to the floor, and the map check points it out.

**The eraser applies uniformly** — a tile, a device, an item or a pipe segment clears the same way, straight back to absent.

**What a first-pass map needs, the editor places:**

- **Structure** — floors, walls, doors, windows.
- **Devices** — APCs, air alarms, vents, scrubbers, lights, lockers, vending machines, and the rest of the station's furniture.
- **Items** — anything that should be lying on the map at round start, including the **nuclear device** and its **authentication disk** (`antagonist-content.md` §6).
- **Spawn points** — job spawn points, and antagonist spawn points such as the Nuclear Operative spawn pad.
- **Creatures** — a marker on a tile holds one creature, which is there when the round starts (/tg/ `_maps/`, mobs placed on the map). Placed while building, it comes alive at once.
- **Patrol beacons** — a marker a patrolling bot walks to (`bots.md` §2), one to a tile and never alongside a spawn point or creature. Each has a **name** and the name of the **next** one. A new beacon joins the route after the last one placed, so placing them in walking order makes a loop; removing one joins its neighbours up again (/tg/ `_maps/`, `next_patrol`).
- **An evac dock** — where the emergency shuttle docks (`round-end.md` §3): a spot and the direction it leaves in. While you place it the editor shows the whole shuttle where it will stand, green, and red on tiles something is in the way on: docking removes what is built there. The map check looks at the same tiles. The room it is in needs no access, because the whole crew has to reach it: Arrivals on Firststation asks for none. A station without one can't be evacuated, and the map check says so.
- **Taking one away:** click its pin with the Select tool and press Delete. Only the marker goes, not the tile it stands on.
- **A cargo dock** — where the cargo shuttle docks (`cargo.md` §6), placed like the evac dock, in an airlock of the cargo bay, and out of the emergency shuttle's way. A map without one still gets its shuttle, at the airlock nearest the ordering console that has room for it.
- **Areas** — painted onto tiles, each with a **name, department and access** (§7).
- **Starting air** — enclosed rooms start the round full of breathable air; the author can mark a room as vacuum or as holding something else.

**Liquid hangs in the air until the round runs.** A placed liquid floats over its tile as a ball, as big as the amount picked. When the author closes the editor, it falls and spreads as any spill would (`cleaning.md` §2). Placing on a ball that is already there adds to it, and the two mix. This way an author sets up a spill in peace and watches it happen. **Delete** on the Liquids tab takes liquid away from the ball and from what lies on that floor, spilled in the round or not; taking all of it clears the footprints and drips too. Drag it, with the amount turned up, to clear a room (owner, 2026-12-11). An amount runs from a litre to a flood of 1000 L. Hold the click on a tile and turn the wheel to change it, as when filling a locker, and let go to place it. **Delete** takes that many litres away, not the whole tile: 10 L off a 50 L ball leaves 40 L, and an amount bigger than what's there clears it, prints and all (owner, 2026-12-11). Pointing at a tile on the Liquids tab says what it holds: the ball, and the litres of each liquid on its floor with how deep it stands (owner, 2026-12-11).

**The spill belongs to the map.** It is saved, and every round on that map starts with it on the floor. The editor still shows where it was placed after it has fallen, so it can be erased or added to. The map keeps what the author placed, not what the playtest made of it: blood from a fight or a puddle that dried changes nothing in the file.

**Gas hangs over its tile as a cloud until the round runs (owner, 2026-12-20).** The Gases tab offers every gas the station's air carries. A placed gas floats over its tile as a see-through cloud in that gas's colour, as big as the amount picked: from a mole to 1000 mol, where a tile of station air holds about 100. When the author closes the editor, or an admin resumes the paused round, the cloud goes into that tile's air and spreads as any release would (`atmospherics.md`). Placing on a cloud adds to it, and the gases mix; it needs a floor under it. The amount is set and taken away as with liquids: the wheel while holding the click, and **Delete** takes that many moles off the cloud, all of it when the amount is bigger. Gas already let into the air stays there for the round. Pointing at a tile on the Gases tab says what its cloud holds. Like a spill, the cloud belongs to the map: it is saved, let go at the start of every round on that map, and still shown faintly on the Gases tab after it was let go, so it can be erased or added to. Moving cells carries their clouds along. This is the local counterpart of Starting Air, which fills a whole room: /tg/ maps get the same effect from a turf's own gas mix (`initial_gas_mix`, as on the atmos tank floors).

## 3. Placing and configuring

**Most objects carry no placement-time setup of their own; the Settings panel below is the exception.** An APC inherits whatever area its tile belongs to (`area.md` §5). A vending machine's stock, a locker's contents or an air alarm's preset are set through that object's own interface after it's placed, exactly as a player would in a round. A locker can also be filled straight from the editor: hold the picked item on it, and the wheel sets how many go in. A full one spills them on the floor in front of it. The same goes for anything a player opens to put things in: a crate, a parcel, a backpack, a belt, a toolbox, a medkit (owner, 2026-12-20). Stocking a station's lockers one carried item at a time is busywork, not building, and SS13's mappers don't do it either: they put the items on a closet's tile, and it takes them in as the map loads (`/obj/structure/closet/LateInitialize`, `take_contents`).

**The Select tool's Settings panel sets objects up without walking to them (owner, 2026-12-13).** Clicking a placed object with the Select tool opens a panel listing what can be set on it: a vent's switch and room target, a pump's switch and target, a scrubber's rate and gases, a filter's rate and the gases it takes, a mixer's settings, a canister's valve and release pressure, an air alarm's mode, a locker's door and lock, a machine's floor bolts, an SMES's input, output and starting charge, whether a fuel generator starts running, and whether an airlock opens when someone walks up to it or only when it is used, and whether it starts open or shut and bolted (owner hand test, 2026-12-13). A door that is open only because someone is walking through doesn't save as open. It's one generic panel, not one per machine, so a new setting shows up once the object declares it. Each change is an undo step and saves with the map, the same as a change made through the object's own interface. **Selecting a storage lists what it holds** (owner, 2026-12-20: "when I select a toolbox, or any container thing, I want to be able to edit the contents"): a locker, crate, parcel, bag or toolbox shows its contents in the panel, and what a bag inside holds under it. From there the author takes an item out, changes a stack's size, empties it, or searches the item palette to add some, as many as they type, into the storage itself or into a bag or box inside it. Pointing at an item, found or already inside, and pressing a number from 1 to 9 puts that many in. Items show their palette icons. The object picked is marked with four corner brackets round it, so the mark never hides the object (owner, 2026-12-20). These are undo steps and save with the map too. A box that comes packed (the survival box) lists nothing: its contents aren't the map's, it packs itself each round.

**A locker comes with its type's preset contents unless the author switches them off** (owner, 2027-01-01). Each type of locker has a default kit (`inventory-storage.md` §8), as a /tg/ closet's type fills it (`PopulateContents`). The panel has a **Preset contents** switch, on for every new locker, and under it the same items list as before for whatever the author adds. What the preset brings is in the list too, marked PRESET; it goes in or out as a whole, by the switch, never item by item. The map keeps the switch and the added items only, so a better security kit reaches every station without anyone editing a map. A preset item taken out by hand while building is back when the map loads.A locker filled in a map from before presets keeps exactly what its author put in it, with the switch off. One that was left empty gets the preset.

**Areas and markers are the exception.** An area's name, department and access, a spawn point's job or antagonist role, and a patrol beacon's name and next stop *are* what those things are — there's no in-world interface for them — so the editor sets them in fields: an area or spawn point when you place or select it, the beacons in a list shown with the **Patrol** sub-tab.

**Devices start in their prefab's default state unless the Settings panel sets them otherwise** — a portable generator starts unfuelled, and the panel doesn't change any default. A newly built section stays honest about what it needs to come online.

## 4. Utility routing — cables & pipes

**Cable and pipe segments place the same way tiles do**, and a placed segment connects to any matching segment on an adjacent tile. Three types, never one generic "pipe":

- **Cable** — one type (`electricity.md` §3).
- **Gas pipe** — distribution and waste networks (`atmospherics.md` §6).
- **Disposal pipe** (`disposal.md` §3).

Placing the wrong type where a builder meant another is a real, visible mistake, not something the tool smooths over. **Endpoints** (APC, SMES, vent, scrubber, chute) are ordinary devices from §2 — place the device, then route to it.

### Seeing what's connected

Pipes and cables are the hardest part of a map to get right, and the easiest to get wrong without noticing: a vent one tile off its pipe looks finished until a round shows the room never fills. The editor therefore has **systems views** that show the whole station's networks: **Atmos** and **Power**, with what is happening in them, and **Patrol**, for the bots' routes. They answer "what is connected to what" first, and "what is it doing" on demand. Like the palette, they are out-of-fiction (§1) and exist only while the editor is open.

**Who and when.** Anyone who can open the editor gets the views, including players building on an open server (`sandbox-server.md` §5). The Power view turns on by itself on Lower › Cables, the way room painting shows rooms. The Atmos view does not turn on by itself on Lower › Gas Pipes: it dims the pipes' own Supply and Waste paint, which is what an author laying pipe runs needs to see (owner, 2026-12-13); the toolbar toggle turns it on. The Patrol view turns on by itself on Scripts › Patrol. A toolbar toggle (Off, Atmos, Power, Patrol) keeps one on from any tab, so you can place vents from the machines tab while watching their network. While the Atmos or Power view is on, floors and upper objects are dimmed so the runs underneath show through. The Patrol view is about the floor itself (owner, 2026-12-17: the runs under it made it confusing): the station stays as it is, cables, pipes and disposals are dimmed, and only the beacons keep their markers. Turning a view off restores whatever layers you had visible, unless you changed them in the meantime.

**Atmos view.**

- **Every pipe network gets its own colour**, laid over the real pipes. One network is one connected run on one line; a valve, pump or filter sits between two networks. Colour per network, not per line, is what answers "is this vent on the same network as that pump?". Hovering a pipe names its line (Supply, Mixed, Waste, Surface).
- **Every device shows its state**: vents and scrubbers on or off and their mode, valves open or closed, and an arrow on each pump, filter and mixer showing which way gas moves. A device between two networks shows both colours, one at each end. A pump fitted backwards is visible at a glance.
- **Room air** is an optional sub-toggle that tints floors by pressure, which is how you see a vent actually filling its room. It is off by default so it doesn't bury the pipes.

**Power view.** Power has two tiers (`electricity.md` §3, §4): cables join generators, SMES units and APCs, and every other machine draws from its room's APC with no cable at all.

- **Every cable circuit gets its own colour**, and each APC shows which circuit it hangs off.
- **Each room is tinted with its APC's circuit colour.** A room with no APC is hatched as unpowered.
- **Every consumer shows a status dot**: powered, its channel switched off, or unpowered. "Why is this light off?" is answered by the room, not by a cable the light doesn't have.

**Patrol view.**

- **Each route is a colour**: the beacons that lead to one another, with a line along the way a bot would really walk from each to its next.
- **Every beacon shows an arrow** setting off toward the next one.

**Tracing.** With the Select tool, clicking a pipe, cable or device **traces** its network: everything else dims, the network gets a name label ("Supply 3", "Circuit 2") so nothing depends on colour alone, and a panel shows what it is doing:

- **Atmos**: pressure, temperature, gas mix and volume, and every attached device with **Locate**. Clicking a device between two networks traces both and labels which side is which.
- **Power**: supply against demand, each generator's output, each SMES's charge and rate in and out, and each APC's charge, channels and breaker. Clicking a room shows its APC and the machines it powers.

**Live, and pausable.** Opening the editor during a running round pauses it (owner, 2026-12-02): air, power, liquids, gas clouds, creatures (`npcs.md` §7) and the round clock all stop, so nothing changes under the author's hands. The round goes on when the admin closes the editor, presses **Resume** or disconnects. **Step** runs a paused round one tick at a time. Resuming with the editor still open shows the station as it runs, so an author can watch a room fill or a battery drain. Builders on an open server never pause, because that would stop the round for everyone else on it.

**Colours stay put.** Networks split and merge as you edit. When they do, the larger side keeps its colour, so the picture doesn't reshuffle every time a pipe is placed.

**The views point out problems.** A marker sits on each spot that will clearly not work:

- **Atmos**: an open pipe end where gas leaks out; a device on no pipe; a vent or scrubber whose network has nothing feeding it or nowhere to send gas; a powered device in a room with no power.
- **Power**: an APC on no cable; a circuit with no generator or storage; a circuit whose demand exceeds its supply; a room with machines but no APC; an SMES not on any circuit.
- **Patrol**: a beacon a bot can't walk on from; a next beacon that isn't on the map; a beacon with no next one; two beacons with the same name.

These are the same findings the map check reports (§8), as warnings with Locate, so a problem is caught whether the author is looking at the view or at the check. Only certain mistakes get a marker; a guess about intent (a pump that *might* point the wrong way) stays out, because false alarms teach authors to ignore markers.

**Plain words.** A collapsible legend explains every colour, badge, dot and marker in words a newcomer understands ("Open pipe end — gas leaks out here"). It is open the first time a view is used and stays how the author left it after that (§2's plain-words rule).

## 5. Bulk tools

- **Rectangle-fill** — for floors, walls and repeated objects. Drag a rectangle; every tile inside gets the selected entry, exactly as if placed one by one.
- **Path draw** — for cables and pipes. Drag from a start tile to an end tile; the tool lays a straight or right-angled run between them. Nobody hand-clicks two hundred cable tiles.
- **Room** — drag a rectangle to get a whole room: walls on its border, floor inside, and subfloor under both.
- **Move a region** — with the Select tool, drag a box round part of the station and move it as one piece. It can be turned by quarter turns either way while it is dragged.
- **Templates** (owner, 2026-12-23; own tool, 2026-12-24) — save part of the map under a name and place it again anywhere, turned by quarter turns either way. They belong to no map: one saved on one station can be built on another. The Templates tool lists them as cards with a picture, under Rooms and Shuttles.
- **Shuttle templates** (owner, 2026-12-24) — a whole shuttle: its hull without the space around it, the door it docks by, and its own rooms with everything set on them: name, department, access, light, ambience and whether they need power (`area.md` §5).
- **Official templates** (owner, 2026-12-24) — ship with the game and can be placed but not changed. A server's own sit beside them.
- **Shared walls** (owner, 2026-12-23) — when a moved or placed room's wall lands on a wall that is already there, the two become one. What the other room had on its side stays.
- **Empty tiles** (owner, 2026-12-23) — the author chooses whether the empty tiles of a moved or placed selection clear what they land on or leave it.
- **Copy-paste (stamp)** — select a built region (tiles, objects and areas together) and paste it elsewhere in the same session.

**A bulk operation is one undo step**, not one per tile (§6).

## 6. Undo/redo

**One shared history for the session.** Undo reverts the most recent edit, whoever made it; redo puts it back. A new edit after an undo clears the redo history. With one admin building, as is usual, that's simply their history. On an open server a player can undo only while the newest edit is their own (`sandbox-server.md` §5). Separate per-builder histories, which only matter with several people editing at once, are a later pass (§15).

## 7. Areas

**Areas are painted.** Select the area tool, paint tiles, and set the area's name, department and access (`area.md` §3). This is how a vault becomes a locked vault and a maintenance tunnel becomes a place with no power.

**A starting set for maps without areas.** An imported map (§11) or a fresh build gets areas spread outward from each APC as a default (`area.md` §3); the author repaints from there.

## 8. Checking a map fits a mode

A map is only playable for a gamemode if it has what that mode needs. The check is **per gamemode**:

- **Every job** the mode offers has at least one spawn point.
- **The mode's own needs are on the map.** Nuclear Operatives needs the nuclear device, the authentication disk and an operative spawn point (`antagonist-content.md` §6).

The check runs in two places:

- **On save**, as a **warning** — "this map can't run Nuclear Operatives: no disk" — so the author knows while they're still editing. Saving a map that isn't ready for every mode is fine.
- **Before a round starts**, as a **block** — a round can't begin on a map that doesn't fit its mode (`round-config.md` §5).

## 9. Saving, playtesting and promotion

**Saving writes the map to a station file** on the server: tiles, areas, objects, items, pipes and cables, spawn points, creatures, patrol beacons, starting air, placed liquids and gas clouds. Save as often as you like, under different names.

**Official maps are never saved over in the game.** Saving an official station writes *your copy* of it under the same name, and records which official version it started from. The Load list shows both, and a copy says when the official map has changed since. Only the project changes official maps, through the repository.

**The edit → playtest → edit loop.** Editing happens inside a running round: an admin with a body opens the editor on the live station, builds, closes it and plays what they built straight away. Ending the round unloads the station, so edits must be saved before then. An admin who presses Stop with unsaved edits is asked to **save and stop, discard and stop, or cancel**. A round that ends any other way (timer, gamemode) saves unsaved edits as a separate `<map>-autosave` file and never overwrites the original. A saved map can be picked for the next round (`round-config.md` §2). That loop is the whole point of the tool.

**Promotion is a file handoff.** A map gets into everyone's game when its author exports it (**Save & Export**), posts the zip in the project's Discord, and a maintainer adds it to the game itself. If the official map changed meanwhile, the author's changes are merged onto it; where both changed the same spot, the official version stays until a maintainer or the author settles it. There's no in-game approval queue.

**Official maps come from one list.** The game ships the maps on its official list and nothing else. Firststation is the playable station and the default. Test and dev maps (Classic MiniStation, which lacks many of the game's features; the disposal test map; and RuntimeStation, a small Nuke Ops test station) ship too, but the map picker and the editor's Load list hide them until **Show dev maps** is ticked; that choice is each viewer's own and never stops a server loading a dev map. Retired maps (the old MiniStation and test station) stay on the list so their old copies can be recognised, but no longer ship. Everything else is a player's own map.

**Maps survive game updates.** Every station file records which version of the format it was saved in. When the game changes, older maps still load; anything that can't be carried over is **listed when the map loads** ("12 objects of a removed type were dropped") rather than silently vanishing.

## 10. Round integration

The editor runs inside an ordinary session (§1), so it needs nothing from round config beyond the ability to pick a saved map for the next round. Players stay in the session while an admin edits and see what the admin changes. The round itself waits until the admin resumes it or closes the editor (§4).

## 11. Importing an SS13 map

An existing SS13 map can be imported as a **starting point**. The import converts what it can — walls, floors, doors, windows, common devices and their positions — and produces a **gap report**: every object it couldn't convert, by type and count, so the author knows exactly what to place by hand. Rooms come in furnished, with loose items and job spawn points, and all of it follows the same build rules as a placement by hand: what doesn't fit is left out and counted. Something without a counterpart here (a shutter, a windoor, an officer's start point) is left out and listed rather than stood in for by a thing that does another job. Areas start from the APC default (§7). An imported map is never playable unedited; it's a head start, not a port.

## 12. HUD touchpoints

The editor's palette, fields and systems views (§4) are the one deliberate departure from "no abstract menu" in this project, and they appear only while the editor is open. Nothing about a normal round's HUD changes because the editor exists.

## 13. Worked examples

**A — Building a Nuclear Operatives test station:**

| Step | What happens | System state |
|---|---|---|
| 1 | Admin opens the Map Editor on an empty server | Free camera, palette open |
| 2 | Builds a small station: floors, walls, doors, an APC per room, lights, air alarms | Finished objects, no material cost |
| 3 | Paints a vault area with Command access | The vault's doors now require Command access (`area.md` §5) |
| 4 | Places the disk in the vault, the nuclear device, crew spawns and an operative spawn pad | Every piece the mode needs |
| 5 | Saves | The fit check passes for Nuclear Operatives |

**B — The fit check catching a gap:**

| Step | What happens | System state |
|---|---|---|
| 1 | Author saves a map with no Cargo Technician spawn | Save succeeds with a warning |
| 2 | An admin picks the map for a round | The start is blocked: "Cargo Technician has nowhere to spawn" |
| 3 | Author places a Cargo spawn and saves again | The check passes |

**C — Playtest loop:**

| Step | What happens | System state |
|---|---|---|
| 1 | A round is played on the new map | The breach route into the vault turns out to be too short |
| 2 | After the round, the admin opens the editor, thickens the vault walls, saves | Same file, new version |
| 3 | The next round uses the updated map | No restart needed |

**D — Importing an SS13 station:**

| Step | What happens | System state |
|---|---|---|
| 1 | Author imports an SS13 map | Walls, floors, doors and common devices convert |
| 2 | Gap report lists 40 unconverted object types | The author's to-do list |
| 3 | Areas start from the APC default | Author repaints the vault and the maintenance tunnels |

**E — Finding why a room won't fill:**

| Step | What happens | System state |
|---|---|---|
| 1 | During a playtest the medbay stays at low pressure | The author opens the editor and turns on the Atmos view |
| 2 | Medbay's vent is a different colour from the distribution line beside it | The vent sits on its own one-tile network; a marker says nothing feeds it |
| 3 | The author clicks the distribution line to trace it | It ends one tile short of the vent; the open end has a leak marker |
| 4 | The author places the missing pipe and presses Resume | The vent takes the line's colour, both markers clear, and the room fills while they watch |

## 14. Integration notes

| Element | Touches existing / needed system |
|---|---|
| Areas painted with fields | `area.md` §2, §3, §5 |
| Cables, gas pipes, disposal pipes | `electricity.md` §3, `atmospherics.md` §6, `disposal.md` §3 |
| Atmos view: networks, devices, room air | `atmospherics.md` §2, §4, §6, §7 |
| Power view: circuits, APCs, rooms, consumers | `electricity.md` §3, §4, §5; `area.md` §5 |
| Patrol beacons and the Patrol view | `bots.md` §2 |
| Who may pause the simulations | `admin-tools.md` §2; `sandbox-server.md` §5 |
| Nuclear device, disk, operative spawn | `antagonist-content.md` §6 |
| Picking a map for a round; start blocked by the fit check | `round-config.md` §2, §5 |
| Job spawn points | `lobby.md` §5, §7 |
| Opening the editor | `admin-tools.md` |

## 15. Out of scope for this pass

- **A Builder gamemode** — a round type with a single Builder role where everyone present builds.
- **Separate undo histories per builder**, and arbitration between several builders editing the same tiles.
- **The full device vocabulary** — every device from every system doc; the palette grows as systems ship.
- **Liquid pipes** — `atmospherics.md` §12.
- **An in-game map pool or approval queue** — promotion is a file handoff (§9).
- **Copies kept across sessions** — copy-paste is session-scoped; what should last is saved as a template (§5).
- **Map metadata beyond a name** — author, tags, thumbnails.
- **Griefing prevention while editing** — server policy, not a mechanic.
- **A disposals view** alongside Atmos and Power (§4).
- **Systems views outside the editor**: an admin toggle during a normal round, and in-world tools that show pipes and cables or read a pipe's gas. The in-world tools are gameplay and belong to `atmospherics.md` and `electricity.md`.
- **Markers that guess at intent**, such as a pump that may point the wrong way (§4).
