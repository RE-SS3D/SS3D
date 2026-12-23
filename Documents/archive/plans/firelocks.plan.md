---
name: Firelocks, fire alarms and emergency beacons
overview: Emergency shutters that seal a room when its air turns dangerous, fire alarms that work, and rotating red lights that show where the trouble is (catalog ATM6, first part)
todos:
  - id: external-airlock
    content: "External airlocks draw the secure airlock's model, freeing the firelock model for firelocks"
    status: completed
  - id: hazard
    content: "AirHazard: one definition of dangerous air for air alarms and firelocks; freezing added"
    status: completed
  - id: firelock
    content: "Firelock on its own tile layer around an airlock: shuts, seals air and sight, reopens, pried with a crowbar"
    status: completed
  - id: alarm
    content: "Fire alarm: pull, reset, trips on fire, rings its whole area"
    status: completed
  - id: beacon
    content: "Emergency beacon: turns while the area's alarm rings or a firelock is needed"
    status: completed
  - id: maps
    content: "Firelocks on the interior doors and a beacon per fire alarm on the shipped maps"
    status: completed
  - id: checks
    content: "EditMode tests, mppm:firelock (removed 2026-12-19), owner hand test"
    status: completed
  - id: own-model
    content: "Firelocks draw their own model (SS3D-Art#226), solid and with a window as the Glass variant"
    status: completed
  - id: external-airlock-back
    content: "External airlock back on its emergency airlock model (EmergencyAirlock.fbx), undoing the borrow"
    status: completed
isProject: false
---

# Firelocks, fire alarms and emergency beacons

The first of five deliveries against plasma fires (the others: extinguisher and cabinet, fire suit, holofan, fire axe). Design: `design/atmospherics.md` §5, catalog row **ATM6**.

## Decisions

| Decision | By |
|---|---|
| A firelock wraps the airlock on the same tile (new `TileLayer.Firelock`); it may also stand alone in an open doorway | owner |
| It looks as SS3D-Art's `Firelock.blend` does. External airlocks drew the secure airlock's model while the firelock had none of its own; since SS3D-Art#226 they are back on the emergency airlock model | owner |
| It shuts on any dangerous air, below 80 kPa included; /tg/ uses heat and cold only. Simulated breaches emptied a room long before it froze | owner |
| Rotating emergency beacons, kept apart from the lights' own blackout glow. They turn on the area's fire alarm or a needed firelock. /tg/ only reddens the room's lights; SS14's turn on blackout or alert level, which can be added later | owner asked; trigger proposed |
| While beacons turn, the area's ordinary lights drop to their emergency glow; a plain power cut doesn't start the beacons | owner, 2026-12-10 |
| An airlock can't open inside a shut firelock (neither /tg/ nor SS14 stops it) | owner, 2026-12-10 |
| No access and no power needed on a firelock; a crowbar pries it while the holder stands in it; a body in the doorway stops it shutting | `atmospherics.md` §5 |
| A fire alarm needs power and stays on until reset, then ignores a fire for 10 s so it can be silenced | proposed |
| The solid firelock blocks sight. The windowed one from SS3D-Art#226 is the Glass variant in the Map Editor's Firelock family and lets sight through, like glass airlocks; the shipped maps keep the solid one | owner asked for the new models; variant split proposed |

## Placement rule

Firelocks go on interior doors. Leave them off doors to air that is meant to be bad (space airlocks, test chambers, freezers): they would stay shut for good.

## Later

- **External airlock back on its own model** (done, owner 2026-12-11). It draws `EmergencyAirlock.fbx` again, from the owner's `newairlocks.blend`, as before 2026-12-10. That is `Firelock.blend`'s `Airlock` object plus the wire hatch shape key, so the `Airlock` object is not exported. `newairlocks.blend` is not in SS3D-Art; its `Emergencylock.blend` is an unrelated static door from 2023.
- **External airlock door lights.** It has none: on the secure model it showed power, denial and bolts on that door's panel, and /tg/'s external airlock shows the usual airlock lights (unverified). `EmergencyAirlock.fbx` carries an `Emissive Green (Power On)` material, but nothing draws it as a light yet.
