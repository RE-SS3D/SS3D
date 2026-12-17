---
name: Disposal parity
overview: Bring the disposal pipes, outlet and unit to /tg/station's behaviour. Pipes route piece by piece with junctions and sorting junctions, only wrapped parcels carry a destination, and the outlet throws as /tg/'s does.
todos:
  - id: pipes
    content: "Piece kinds and routing (DisposalPipeRouting), segments that shape themselves and keep their ends, junction, Y and sorting prefabs, tile-by-tile transit without a network registry, DMM import of every piece, classic-ministation's pipes"
    status: completed
  - id: outlet-unit
    content: "Outlet throw delay, sounds and multitool setting, no grace window or space ejection; dragging a bag onto a unit empties it; climbing in with full hands"
    status: completed
  - id: parcels
    content: "Package wrapper, parcels by size, destination tagger and its window; loose-item tags removed"
    status: completed
  - id: building
    content: "Loose constructs, pipe dispenser, wrench and weld, slicing and breaking with stubs and popped floor tiles, unit panel, delivery chute, tagger sets sort junctions, /tg/ import keeps mail-sorter filters, trash bag, no ID lock, disposaltest station"
    status: completed
  - id: play
    content: "Play it and run the tests: compile is the only check this change has had (owner, 2026-12-16: no local runs until asked)"
    status: pending
---

# Disposal parity

## 1. Implements

- Design: [disposal.md](../design/disposal.md) §2 to §7.
- System map: [disposal](../architecture/systems/disposal.md).

## 2. Still missing against /tg/

Audit of 2026-12-16, /tg/ code against ours, read and not played. Most noticeable first.

| Missing | Notes | Size |
|---|---|---|
| Two pipes crossing on one tile | /tg/ only refuses pipes sharing a direction; we keep one disposal object per tile, so imported crossings are lost | Large |
| Tagger, wrapper and trash bag in a normal round | Nothing spawns or stocks them; the DMM import maps none of them, nor the pipe dispenser | Medium |
| The handheld pipe tool (RPD disposal mode) | Builds and wrenches in one go, deletes loose pieces | Medium to large |
| Riders stuck in a loop | /tg/ stops the load after 1000 steps and a rider struggles free, breaking the pipe, with its messages; we spill it | Medium |
| Parcel extras | Paper notes, gift wrap, barcodes and the sales tagger, boxcutter opening, the roll's cardboard tube | Medium |
| A tagger mounted on a unit | Right-click on and off, with examine lines | Small to medium |
| Units without power | /tg/ stops pumping and blocks the window; ours works anyway, as [electricity](../design/electricity.md) §4 says | Small |
| Wrap offered on things too heavy for it | A bug: it then does nothing | Small |
| Wrapping | Cardboard boxes are refused; a parcel wrapped on the floor should end up in the hand | Small |
| Shoving someone into a unit | /tg/ knocks them down, so they can't climb straight out | Small |
| Narrowed view from inside a unit | | Small |
| Messages and sounds | Thrown item landing or bouncing off the rim, the tagger's beep and destination line, the unwrap rip and litter | Small |
| The chute taking anything pushed into it | Loose pipe segments stay out of ours | Small |
| Unwrenching the pipe dispenser | 4 s in /tg/, so it can be moved | Small |
| An open panel | /tg/ then won't pull the handle and hides the lamps | Small |
| An empty trash bag | /tg/ only empties it into a unit; ours can put the bag inside | Small |
| DMM import of `disposalpipe/broken` | It arrives as a working pipe | Small |
| Explosions reaching riders | | Small |
| Names and descriptions | The built unit is "Disposal Bin", /tg/ says "disposal unit"; some descriptions differ | Small |
| Up and down turns (`multiz.dm`) | No levels to join | Large |
| Wrapping closets, crates and canisters; the emag item | Left for later (owner). `IDisposalDelivery` and `IEmaggable` are ready | |

Ours and not /tg/'s: examine lines on a unit (pressure, loaded, handle, screws) and on a loose piece (that it is loose, its facing, attached), and a rustle on every insert.

Waiting on a system we don't have: conveyors, mail, body bags, push broom, T-ray scanner, skateboard, animals in units, dish drive, MOD disposal selector, borg tagger.

## 3. Art

Junctions, sorting junctions and rotators carry the markings /tg/ draws on them, and a loose straight pipe has its own collared mesh (`Tools/export_disposal_pipes.py` exports all of them). /tg/ has toggle-junction sprites but no code that uses them, so the toggle arrow and the other markings in the source file are unused. The delivery chute wears the chemical dispenser's model and the pipe dispenser the table drink dispenser's. Parcels are a cardboard box, the wrapper a toilet paper roll and the tagger the hand labeler. The unit's model stays (owner, 2026-12-16). No code-made models (owner).
