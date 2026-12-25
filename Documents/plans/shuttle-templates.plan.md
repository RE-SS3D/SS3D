---
name: Shuttle art and templates
overview: "Bring the shuttle art into the game, turn saved tile groups into a Templates tool with its own top-bar button, and use it to build, save and load whole shuttles. Arrival and departure come later"
todos:
  - id: art-simple
    content: "Floors (8 colours), passenger and command seats, engines and compressors (light and dark), shuttle airlock, placeable from the library"
    status: completed
  - id: art-displays
    content: "Status display, and the shuttle and communications consoles as props"
    status: pending
  - id: art-walls
    content: "Shuttle wall and window kits, recut from the old whole-tile pieces for the dual-grid walls"
    status: completed
  - id: ui-prototype
    content: "Templates tool drawn in the UI bible's map editor page, and approved by the owner before any Unity work"
    status: completed
  - id: tool
    content: "Templates tool with its own button and key 6; group placing and saving moved out of the Select tool"
    status: completed
  - id: format
    content: "Template kind (Room, Shuttle), shuttle details, room names; old group files still load as rooms"
    status: completed
  - id: free-power
    content: "A \"needs no power\" setting on rooms, saved with the map and with shuttle templates"
    status: completed
  - id: official
    content: "Official templates committed to the repo and shipped with builds, beside each server's own"
    status: completed
  - id: shuttles
    content: "The first two shuttles, built in the editor and saved as official templates"
    status: pending
  - id: docs
    content: "Docs: creative-mode.md §2 and §5, shuttles.md, area.md, the tile and electricity maps, the art index"
    status: pending
isProject: false
---

# Shuttle art and templates

In SS13 every shuttle is its own small map, loaded at a dock. SS3D already saves pieces of a station as tile groups, so a
shuttle is a tile group that knows where its docking door is. This plan covers the art, the tool and
the first shuttles, which stand still on the map like any other template.

**Not in this plan:** docks (a marker that loads and swaps shuttles), calling the shuttle, countdowns, moving it with people aboard, transit, and round end
([round-end.md](../design/round-end.md) §3). The [older shuttle plan](shuttle_system_design_a3dd2e04.plan.md) has a second,
movable tile map; it stays as the reference for shuttles that really fly.

## What the owner asked for (2026-12-24)

- All the art first, and a way to load different shuttles in. Arrival and departure later.
- Until then shuttles are static things on the map, so no docks in this plan.
- Expand the saved room templates to hold shuttles too.
- A better UI for it, with its own button on the top bar instead of a panel under the Select tool.

## 1. The art

Everything is in SS3D-Art under `Assets/Models/`, on the shared palette materials. `Tools/export_shuttle_parts.py` exports the
floors, seats, engines and airlock.

| Piece | Source | Work |
|---|---|---|
| Floors: black, dark grey, grey, white, blue, red, orange, purple | `Structures/Floors/Tiles/ShuttleFloor.blend` | **Done:** one tile asset and one tile item each |
| Passenger seat (dark grey), with a separate belt mesh; command seat (blue) | `Furniture/Generic/Seats/ShuttleSeat.blend` | **Done:** bolted down, the belt shown only while someone sits |
| Engine and compressor, light and dark | `Furniture/Machines/Engineering/ShuttleEngine.blend` | **Done,** as scenery. /tg/ lines them up as a heater row and an engine row at the stern |
| Status display | `Structures/WallMounts/StatusMonitor.blend` | Import with a blank screen; the countdown comes later |
| Hull airlock | `AirlockShuttle.L` and `.R` in `Structures/Doors/Airlocks.blend` | **Done,** on the existing airlock recipe. Single only: /tg/ has no double shuttle airlock |
| Shuttle console | `ClassicComputerGrey` in `Furniture/Machines/Computers/ClassicComputer.blend` | **Done** as a prop. Its monitor plays a flipbook drawn in the UI bible (`#gameplay/escape-shuttle`, `gameplay/console-screens.js`) on `StationScreen.shader`, with the SMES terminal's glow and afterglow |
| Communications console | `ClassicComputers.fbx`, already in game | A prop that does nothing yet |
| **Walls and windows** | `Structures/Walls/ShuttleWalls.blend` | **Recut, see below** |

**The walls are the real work.** The shuttle walls are whole-tile pieces (end, straight, corner, T, cross, lone) made for the
retired wall system. New maps only take dual-grid walls, which draw each tile as four quarters. So the pieces are cut into two
kits, `DualGridShuttleWall` and `DualGridShuttleWindow`:

1. Copy the straight, corner, T, cross and end pieces into `DualGridWalls.blend`, which stays the only source for wall kits.
   They are 2.06 m tall and the station's are 2.0 m, so match the height there.
2. Cut and export them with `Tools/split_wall_quarters.py` and `Tools/export_dual_grid_walls.py`, then run
   `DualGridWallPrefabRecipe`.
3. Let the window share its tile with the grille (below).
4. Check wall to window, wall to airlock, and shuttle wall beside station wall, since a docked shuttle touches the station.

**A shuttle window matches /tg/'s as closely as possible** (owner, 2026-12-24). Theirs is `reinforced/shuttle`: one window piece,
a pale titanium frame round the glass, over an ordinary grille on bare plating. There is no wall in the tile.

- **Two pieces, one tile:** `DualGridShuttleWindow` (a hull-coloured frame and its glass, one piece) on Turf, over the existing
  `DualGridGrille` on FurnitureBase. Today only the glass panel may stand on a grille, so `GlassPanelRules.TakesGrille` gains the
  shuttle window. The library places both at once, like the glass panel set.
- **Shape:** the frame runs unbroken along a row of windows, and closes with a post where it meets the hull wall. It reads as a
  window frame, not as a wall with a hole in it.
- **Breaking it:** frame and glass go together and the grille stays, so air passes and walking doesn't. No empty frame.
- **Taking it out:** /tg/'s comes out slowly: heat the screws, unscrew, pry, cut the bars, unbolt. Our reinforced windows can't be
  taken apart yet, so the shuttle window is marked `reinforced` until they can.

**Done when** a small hull with floor, windows, an airlock, seats and engines can be built from the library, holds air, and has
no gaps or flickering faces from all four camera angles.

## 2. The Templates tool

**Prototype first.** The tool is drawn in the UI bible's map editor page (`ui-bible/editor/`), and Unity work waits for approval.

What the prototype shows:

- **A Templates button** on the top bar after Room, key **6**.
- **A library panel** while the tool is on, taking the place of the tile library at the bottom, so there is room for pictures.
- **Tabs: Rooms and Shuttles**, with a search field.
- **Cards** with a large top-down picture, the name and the size. A mark shows the official ones. Shuttle cards also show the
  seat count and what the shuttle is for.
- **Click a card to hold it**, then place it with the ghost, turning and undo that groups have today.
- **Save new:** drag a box, or arrive with a Select selection, then give a name and choose Room or Shuttle.
- **Card actions:** rename, save over, delete. Delete asks once, as it does now.

The Select tool goes back to selecting and moving. It keeps the "Clear under empty tiles" switch, because moving uses it too.

**Code.** `MapEditorView` is already over the 900-line limit and `MapEditorSubSystem` is at its cap, so the tool gets its own files:
`MapEditorTemplateTool` takes the group half of `MapEditorSelectTool`, and `MapEditorTemplateDock` (cards, save form) replaces
`MapEditorTileGroupPanel`. `TileGroup`, `TileGroupCapture`, `CellLanding` and `PlaceTileGroupCommand` stay.

**What a template gains:**

- **Kind:** Room or Shuttle. A file without one is a Room, so groups already saved keep working.
- **For a shuttle:** its purpose (evacuation, cargo, mining, other), and its docking door's cell and direction. Saving one is refused
  without exactly one docking door.
- **Its outline:** open space around the hull is dropped on save, so a shuttle isn't a rectangle that erases the station beside it.
- **Its rooms:** groups leave out which room a tile is in. A shuttle needs its own named rooms, or it has no lighting, power or name.
- **Its power:** a room can be set to need no power, as on /tg/'s shuttles ([shuttles.md](../design/shuttles.md) §7), so
  everything in it works without an APC. It is a switch in the Room tool's settings, off by default, saved with the map and the
  template. A shuttle template keeps each room as it is set on the map, so a ship that makes its own power still needs
  it when placed. Floor in no room, and rooms in files that don't say, need none.

**Official templates.** Groups are saved in `Data/TileGroups/`, which git ignores, so none would ship. Official ones go in
`Builds/Game/Data/Templates/`, committed and packaged with builds. Only the Unity Editor writes them; a player build shows them
read-only next to the server's own, the way official and user maps work.

**Done when** a room and a shuttle can both be saved, found, placed, turned and undone from the new tool, by the host and by a
remote admin, and groups saved before this still place. Lights, an airlock and a console work in a room that needs no power, with
no APC on the map.

## 3. The first shuttles

Placed on a map with the Templates tool, beside a station airlock, and saved with the map. Nothing loads or moves them in a round.

**The first two**, built in the editor and saved as official templates:

| Shuttle | Modelled on | Size | Why |
|---|---|---|---|
| Standard | /tg/ `emergency_box` | 11 × 22, about 43 seats | Bridge, brig, medbay, main cabin, cargo hold and seven engines: it uses every art piece |
| Backup | /tg/ `emergency_backup` | 8 × 8 | A small second one, to try the tool with two |

**Done when** both can be placed beside Classic MiniStation, turned both ways, saved with the map and walked into from the station.

## Order

All of this is one PR. The art and the UI prototype don't depend on each other. The Templates tool needs the approved prototype. The shuttles need the art and the tool.

## Tests

- EditMode: a room that needs no power feeds its devices, keeps the setting through a save, and old maps load with it off.
- EditMode: template kind and old files, outline trimming, docking door rules, and undoing a placed shuttle.
- By hand: a remote admin saves and places a shuttle.

## Decisions for the owner

Each has a default, used unless the owner says otherwise.

1. **Diagonal hull corners.** /tg/ shuttles have slanted corners; the art has only square ones. *Default: square for now.*
2. **Hull airlock.** **Settled:** a pale metal single door like /tg/'s, and no double, since /tg/ has none. It opens when someone walks up, as
   /tg/'s does (owner, 2026-12-25); a mapper can set a door to open only when clicked.
3. **Copying /tg/ layouts.** The map importer could be taught their shuttle files, but then we ship converted copies of their
   maps. *Default: build ours by hand, using theirs as reference.*
