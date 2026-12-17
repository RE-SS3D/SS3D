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

| Missing | Notes |
|---|---|
| Wrapping closets and crates | /tg/'s big parcels. `IDisposalDelivery` is what the tagger and sorting read |
| The emag item | Outlets implement `IEmaggable`; nothing calls it |
| Up and down turns, the handheld pipe dispenser | No levels to join, and no art |
| Two pipes crossing on one tile | One disposal object per tile |
| A wrenched-down unit, outlet or chute piece blocking the way | It is an item, so bodies pass it. Loose pieces aren't solid in /tg/ either |
| Taking things back out of a trash bag after a delay | It opens at once |
| Importing /tg/ map pipe dispensers | The DMM import brings in no machines of this kind |

## 3. Art

Junctions, sorting junctions and rotators carry the markings /tg/ draws on them, and a loose straight pipe has its own collared mesh (`Tools/export_disposal_pipes.py` exports all of them). /tg/ has toggle-junction sprites but no code that uses them, so the toggle arrow and the other markings in the source file are unused. The delivery chute wears the chemical dispenser's model and the pipe dispenser the table drink dispenser's. Parcels are a cardboard box, the wrapper a toilet paper roll and the tagger the hand labeler. The unit's model stays (owner, 2026-12-16). No code-made models (owner).
