---
name: Fire extinguisher and wall cabinet
overview: A handheld extinguisher that cools the tiles ahead, and the wall cabinets it hangs in (catalog U26 and the rest of ATM6)
todos:
  - id: extinguisher
    content: "Extinguisher: safety, spray cone, charge, push in zero gravity, refill at a water tank"
    status: completed
  - id: cabinet
    content: "Wall cabinet: spawns full, gives it up and takes it back through a glass door"
    status: completed
  - id: maps
    content: "Cabinets on the shipped maps"
    status: completed
  - id: checks
    content: "EditMode and scenario tests, mppm:extinguisher (removed 2026-12-19)"
    status: completed
  - id: hand-test
    content: "Owner hand test: the spray's look, the grip, the cabinets' places"
    status: completed
isProject: false
---

# Fire extinguisher and wall cabinet

The second of five deliveries against plasma fires, after [firelocks](firelocks.plan.md). Design: `design/atmospherics.md` §5, catalog rows **ATM6** and **U26**.

## Decisions

| Decision | By |
|---|---|
| 100 units of water, 5 a spray, 1.2 s between sprays; starts with the safety on, use-in-hand toggles it | /tg/ `extinguisher.dm` |
| The spray reaches three tiles (/tg/: at most five, and no further than the click) | owner, 2026-12-11: "just a few tiles" |
| Spraying is a Help click; Harm swings it as a club (13 blunt) | /tg/ force; SS3D's Help and Harm |
| With the safety off every click sprays but one on a water tank or a cabinet, so a panel can't be worked with it in hand | /tg/ |
| The whole cone is cooled at once: a tile keeps a quarter of its heat, never below 20 °C. /tg/ flies droplets that halve it each | proposed |
| It also puts out napalm and burning people in the cone | proposed |
| Walls and shut doors stop the water | proposed |
| A click on open space sprays too, or it couldn't push a floating body | `atmospherics.md` §5 |
| With the safety off the other hand holds the horn out front (a combat stance hangs it up), and sprays leave from it. That hand is reserved, like a rifle's off-hand: it must be free to take the safety off | owner, 2026-12-11 |
| Out of the hands, the safety goes back on, so picking it up never needs both hands | proposed |
| The cabinet opens and shuts like a locker, and the extinguisher is taken by clicking it; /tg/ hands it over through the shut door | owner, 2026-12-11 |
| The cabinet always spawns full, its contents aren't saved, and breaking it leaves its door open | /tg/ |

## Left out

- **Wet floors** (`cleaning.md` §3, catalog JAN8): they don't exist yet, so the spray leaves the floor dry.
- Unscrewing a cabinet from the wall, and foam or other variants (`atmospherics.md` §12).
