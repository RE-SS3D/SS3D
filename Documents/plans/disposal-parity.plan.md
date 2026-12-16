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
  - id: play
    content: "Play it and run the tests: compile is the only check this change has had (owner, 2026-12-16: no local runs until asked)"
    status: pending
---

# Disposal parity

## 1. Implements

- Design: [disposal.md](../design/disposal.md) §3 to §7.
- System map: [disposal](../architecture/systems/disposal.md).

## 2. Still missing against /tg/

| Missing | Notes |
|---|---|
| Building pipe in a round | /tg/ uses a pipe dispenser, wrench and welder. Design §3 still says a stack and a cutter |
| Building, unanchoring and breaking units and outlets | No wrench, weld or damage |
| Delivery chute | No model |
| Wrapping closets and crates | /tg/'s big parcels |
| Setting a sorting junction's filter with the tagger | Only the map editor's settings panel does it |
| Broken pipe | /tg/ lifts the floor tiles where a load bursts out |
| Emag | No emag |
| Rotator and multi-level pipes | No levels to join |
| Mail-sorter filters on /tg/ maps | The DMM import keeps wrapped-parcel sorting and drops the rest |

## 3. Art

Parcels, the wrapper and the tagger are stand-in meshes: SS3D-Art has none, though its unimported `HandLabeler.blend` could stand in for the tagger. The sorting junction is the junction's model with its arrow tinted amber. The unit's model stays (owner, 2026-12-16).
