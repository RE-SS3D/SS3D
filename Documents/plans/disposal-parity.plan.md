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
  - id: small-gaps
    content: "The audit's small gaps: power stops the pump, open panel, shove knockdown, rider's narrowed view, chute takes loose pieces, thrown, tag and unwrap feedback, cardboard boxes wrapped, names and descriptions, broken pipes not imported; unit and piece examine lines and the insert rustle removed"
    status: completed
  - id: trunk
    content: "The trunk is its own piece in the dispenser and a machine built in a round needs one; the /tg/ import lays it, and a map-placed pipe under a machine still becomes one"
    status: completed
  - id: chute-front
    content: "The delivery chute wears the outlet's body and doors, takes things only from the front, and takes what is thrown at it from there"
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
| Two pipes crossing on one tile | /tg/ only refuses pipes sharing a direction; we keep one disposal object per tile, so imported crossings are lost. Kept as is (owner, 2026-12-17): two pipes in a tile can't yet be shown without art problems | Large |
| Tagger, wrapper and trash bag in a normal round | Nothing spawns or stocks them; the DMM import maps none of them, nor the pipe dispenser. Kept as is (owner, 2026-12-17): map makers place the tools | Medium |
| The handheld pipe tool (RPD disposal mode) | Builds and wrenches in one go, deletes loose pieces | Medium to large |
| Riders stuck in a loop | /tg/ stops the load after 1000 steps and a rider struggles free, breaking the pipe, with its messages; we spill it | Medium |
| Parcel extras | Gift wrap (documented, not built: owner, 2026-12-17), the sales tagger and its export barcodes, the roll's cardboard tube | Medium |
| Up and down turns (`multiz.dm`) | No levels to join | Large |
| The emag item | Left for later (owner). `IEmaggable` is ready | |

Waiting on a system we don't have: conveyors, mail, body bags, push broom, T-ray scanner, skateboard, animals in units, dish drive, MOD disposal selector, borg tagger.

## 3. Art

Junctions, sorting junctions and rotators carry the markings /tg/ draws on them, and a loose straight pipe has its own collared mesh (`Tools/export_disposal_pipes.py` exports all of them). /tg/ has toggle-junction sprites but no code that uses them, so the toggle arrow and the other markings in the source file are unused. The delivery chute wears the chemical dispenser's model and the pipe dispenser the table drink dispenser's. Parcels are a cardboard box, the wrapper a toilet paper roll and the tagger the hand labeler. A tagged parcel wears the art's barcode (/tg/'s destination overlay; its barcode is a sales one) and unwrapping leaves the art's torn cardboard. The box cutter is a copy of the kitchen knife until it has a model (owner, 2026-12-17). The unit's model stays (owner, 2026-12-16). No code-made models (owner).
