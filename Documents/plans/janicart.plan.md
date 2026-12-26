---
name: Janicart
overview: The first ridden vehicle, /tg/'s janicart. A janitor puts the key in, stands on the footplates and drives it through the station. A trash bag hooks on, and a floor buffer or a vacuum fits under it. The riding part is a small vehicle layer a second vehicle can reuse. Built in two parts, A (ride and key) and B (bag and upgrades), delivered in one PR.
todos:
  - id: drive-rules
    content: "blind, PR A — new Systems/Vehicles: DriveRules (pure): turn toward the keys at a limited rate, drive along the heading, coast, Space brakes, a blocked turn backs up and stays in reverse until the keys change, people within 0.75 m block, another ridden cart at both footprints. VehicleProfile asset (speed, turn rate, radius, rider's spot, pose id, key). EditMode (DriveRulesTests)"
    status: completed
  - id: seat-seam
    content: "blind, PR A — ISeat gains RootPosition, its own exit spots, and whether it comes along when its sitter is dragged (replacing BodyDraggable's IDragTarget lookup). SeatAnchor answers as it behaves today. SeatRegistry.TryGetVehicle. EditMode (SeatRulesTests)"
    status: completed
  - id: ridden-vehicle
    content: "blind, PR A — RiddenVehicle : NetworkActor, ISeat. Ride and get off; the cart follows the body in LateUpdate; parked place from its NetworkTransform; a nudge clear of walls on release (0.25 m at most); boxes on the Characters layer while ridden, and the solid ones end ahead of the footplates; wheel and handlebar angle derived on each peer. EditMode for the nudge's cap"
    status: completed
  - id: drive-step
    content: "blind, PR A — a BodyCapabilities entry lets a rider move, and the predicted step drives through a new VehicleStep, outside HumanoidLivingController (it is about 900 lines, the class-size cap). Drive mode, speed and the reverse latch go in BodyMoveReconcile together; the controller's radius follows the mode; no wind while riding; the rider's spot and the two front corners are checked against fixed things, and a turn or move that would put one in is held back or slides along the wall; without gravity it can't be driven and coasts with its rider. Protocol-Bump: yes. EditMode"
    status: completed
  - id: contact-doors-slips
    content: "blind, PR A — BodySoftContact uses the sum of both radii and the rider's spot as a second point; airlock approach reach grows by the footprint's extra radius, and the doorway scan counts the ridden cart; a rider slips as if in galoshes (lube and ice only). EditMode (BodyMoveNetTests, AirLockProximityServiceTests, slip rule)"
    status: completed
  - id: vehicle-key
    content: "blind, PR A — VehicleIgnition (the key is a plain item the profile names): click puts it in, the rider's menu takes it out, no key means no drive with a line at most every 5 s, examine lines. EditMode (key gate)"
    status: completed
  - id: model-export
    content: "rig, PR A — Tools/export_janicart.py in the style of export_janitorial_cart.py, FBX into Assets/Art/Models/Entities/Vehicles, art index rerun. Janicart.blend goes to SS3D-Art Entities/Vehicles in a PR there, not open yet"
    status: completed
  - id: cart-prefab
    content: "rig, PR A — cart and key prefabs written by hand (profile, footprint box, Draggable, 300 integrity, no floor bolts), cart and key in the B menu, icons from the icon baker, the standing pose authored in the pose viewer's Objects tab"
    status: completed
  - id: ride-scenarios
    content: "rig, PR A — PlayMode JanicartScenarios: key, ride, door, corridor reverse, stop at a person, F knocks the rider off, park at an angle and drag it out, get off beside a wall. A second client by hand, or an existing mppm scenario, for driving and late joining"
    status: in_progress
  - id: bag-hook
    content: "blind, PR B — the bag hook: hook on, put things in from the menu, anyone unhooks it, its own shapes while hooked (TrashBag.ShowAs). Reuses CartSlot. EditMode"
    status: completed
  - id: upgrades
    content: "blind, PR B — one upgrade slot, screwdriver out; the buffer (a dry wipe beside ServerMop that leaves a pool of mainly water or lube, FloorLitter.ServerClear, small items and lying people washed); the vacuum (loose items the bag accepts). Each on tiles entered, however the cart moves. EditMode (tiles entered, what the bag takes, which pools stay)"
    status: completed
  - id: upgrade-prefabs
    content: "rig, PR B — buffer and vacuum prefabs made by hand, both in the B menu, icons, hook and slot wired by the cart recipe"
    status: completed
  - id: cleaning-scenarios
    content: "rig, PR B — JanicartScenarios: the buffer takes a blood pool and litter, adds no wetness and leaves a water puddle; the vacuum bags shards, stops at a full bag and does nothing without one; the bag and upgrade come off and go with a destroyed cart. A second client sees the clean floor"
    status: in_progress
  - id: docs
    content: "blind, PR A and B — update-system-docs: a vehicles system map, INDEX, cleaning and furniture maps, JAN24 and L11 status, roadmap"
    status: completed
---

# Janicart

## 1. Implements

- **Catalog:** `JAN24` in [expected-content-station.md](../milestones/expected-content-station.md) (new row, tier `later`), slice L11 of [crew-life.md](../milestones/crew-life.md), outside the gate.
- **Design:** [cleaning.md](../design/cleaning.md) §4a (new); §3 for what cleaning does to a floor; §5 for the bag.
- **Deviates from /tg/** where 3D needs it, each recorded in §4a: limited turning and reversing, braking before getting off, a stunned rider falls off, riding ends when someone pulls the rider.

## 2. Starting state

- **Seats:** `Systems/Furniture/Seats/SeatAnchor.cs` behind `ISeat`; the body runs the sitting (`Humanoid/Body/BodySeating.cs`, `SeatRules.cs`). An office chair rolls inside the predicted step (`SeatedStep.cs`, `HumanoidLivingController.Prediction.cs`). Its sitter's capsule is narrower than the chair, which is fine for a chair and not for a cart whose nose is a metre ahead of the rider.
- **Cleaning:** `FloorLiquidSubSystem.ServerMop`, `FloorLitter.ServerClear` and `CleanerWash` already clean dry, for the cleanbot, foam and spray. `Cleaning/Cart/CartSlot.cs` holds a tool on the pushable cart. `TrashBag` holds litter.
- **Missing:** anything driven, a vehicle key, the upgrades.
- **Model:** cleaned and exported, not in either repo. Body 1.02 × 1.14 × 1.02 m with both front wheels fixed, a rear wheel and handlebars that turn, the key, both upgrades. Footplates 0.27 m up, 0.6 m behind the centre. The game's human fits it.
- **Open PRs touching the same files:** `RE-SS3D/SS3D#2024` (melee feel) and `RE-SS3D/SS3D#2009` (handcuffs), both in `HumanoidLivingController.Prediction.cs`. Start `drive-step` after they land, or expect conflicts.

## 3. Owner questions

All answered by the owner, 2026-12-25. None is open.

| # | Question | Answer | Todos |
|---|----------|--------|-------|
| Q1 | Which map gets a janicart? | None. It is spawned from the B menu; mappers add it later | cart-prefab |
| Q2 | How should steering feel? | By experiment. Start at 180° a second, with the numbers in the profile asset so they can be tuned while playing | drive-rules |
| Q3 | Where do the upgrades come from? | The B menu, unless /tg/ sells them in cargo. It doesn't: they are researched and printed (`techweb/nodes/service_nodes.dm`, `misc_designs.dm`). No stand-in source | upgrade-prefabs |
| Q4 | May the buffer clear whole puddles? | As /tg/. There it removes a mess such as blood or vomit however much there is, and leaves a wet floor wet (decision 32) | upgrades |
| Q5 | Is clipping into walls fine? | Slight is, half the vehicle isn't. So the front corners are checked from the start: at most about 10 cm | drive-step |
| Q6 | What does the motor sound like? | /tg/'s janicart makes no sound, nor do its scooters and golf cart; only cars and mechs do. So no motor sound, only the vacuum's rustle | upgrades |
| Q7 | Accept `JAN24`? | Yes, as slice L11, which the gate **A quiet shift** doesn't wait for | docs |
| Q8 | What happens over open space? | As /tg/: it can't be driven there, and cart and rider drift on together, the rider still aboard | drive-step |

## 4. Design changes

| Doc | Change | Source |
|-----|--------|--------|
| cleaning.md §4a (new) | The janicart: key, riding, steering, people and doors, coming off, bag, buffer, vacuum | `code/modules/vehicles/pimpin_ride.dm`, `ridden.dm`; `code/datums/components/riding/` |
| crew-life.md | Slice L11, Riding the janicart, outside the gate | owner, 2026-12-25 |
| cleaning.md §8 | The janicart leaves "Out of scope" | as above |

## 5. Decision log

From a self-grill of three question rounds, which ended with an empty frontier; 24a and 24b close the two gaps its last pass found and were not questioned again. `Q` marks a row that is also an owner question.

| # | Decision | Tag | Source |
|---|----------|-----|--------|
| 1 | A new row and a slice outside the gate; two parts, A (ride and key) and B (bag and upgrades), in one PR since they were ready together | SS3D | owner, 2026-12-25 (Q7), 2026-12-26 |
| 2 | 3 m/s, three quarters of a run, one speed. The rider's health, gear and tiredness don't change it | tg | `riding.dm` `vehicle_move_delay = 2`; `config/game_options.txt` `RUN_DELAY 1.5` (`pimpin_ride.dm`'s `movedelay = 1` is unused) |
| 3 | Deep liquid slows it as it slows a walker | adaptation | cleaning.md §2; /tg/ has no deep liquid |
| 4 | It turns toward the keys at a limited rate, drives along its heading, and can turn on the spot | adaptation (Q2) | `riding_vehicle.dm` `handle_ride` steps any way at once |
| 5 | A blocked turn backs up at half speed, and stays in reverse until the keys are let go or point over 45° elsewhere | low-confidence (Q2) | no source; a playtest settles it |
| 6 | Riding and getting off take the seat's times and reach, measured to the footplates | SS3D | `SeatRules.cs` (owner, 2026-12-15) |
| 7 | Space brakes; held once nearly stopped, it gets off | adaptation | `SeatRules.HoldToStandSeconds`; Space is also the run key |
| 8 | Anyone puts the key in; it stays in; only the rider takes it out; you can mount without it but not drive | tg | `ridden.dm` `item_interaction`, `click_alt`; `riding_vehicle.dm` `driver_move` |
| 9 | Taking the key out is in the cart's menu, not alt-click | adaptation | `ridden.dm` `click_alt` |
| 10 | Spawned from the B menu for now; mappers place it later with its key. Not sold by cargo, and a lost key isn't replaced | SS3D / tg | owner, 2026-12-25 (Q1); `_maps/map_files/MetaStation/MetaStation.dmm`; `cargo/packs/service.dm` |
| 11 | Riding, the body's root is the cart's centre and the rider is drawn 0.6 m behind it | adaptation | `riding_vehicle.dm` janicart offsets: one shared tile, the rider drawn 12 px off |
| 12 | A 0.36 m circle collides, the same on owner, server and replays, and the model's front corners are probed | adaptation (Q5) | measured in Unity: an open airlock leaves 0.81 m between its leaves, so the 1.02 m wide model overlaps them by 10 cm a side, and a wall beside it by up to 15 cm |
| 13 | A turn or move that puts the rider in something fixed, or a front corner more than 10 cm in, is undone. Bodies, loose furniture and items don't count | adaptation (Q5) | owner, 2026-12-25; keeps owner and server in agreement |
| 14 | A standing person within 0.75 m stops the cart; the cart isn't pushed by them, and they drift clear at 0.7 m. Lying people are rolled over | tg | `/obj/vehicle` `density = TRUE`; `BodySoftContact.cs` |
| 15 | Doors open to the rider's access, from 0.2 m further out than for a walker | tg | `riding.dm` `vehicle_bump`; `AirLockOpener.cs` |
| 16 | Knocked down, Downed, dead or shoved with F: off the cart, which stays where it is | SS3D | `BodySeating.ServerLeave`, `BodyShove.ServerKnockOutOfSeat` (owner, 2026-12-15); /tg/ keeps a stunned janicart rider on |
| 17 | Pulling the rider pulls them off; a ridden cart can't be pulled | adaptation | the booth rule in `BodyDraggable.cs` (owner, 2026-12-15) |
| 18 | No rule about hands: riders use items, shoot, carry two things and even drive cuffed | tg | `riding_vehicle.dm` janicart sets no `ride_check_flags`; `ridable.dm` passes `NONE` |
| 19 | The cart never turns to the rider's aim. A free hand holds the bars | adaptation | `SeatLayer.cs` held weights |
| 20 | A rider slips only on lube and ice, as in galoshes | tg | `_open.dm` `slip()`, `GALOSHES_DONT_HELP` |
| 21 | Neither wind nor a mild blast moves a ridden cart; a blast that knocks the rider down takes them off it | adaptation | `HumanoidLivingController.Prediction.cs` `PushStep` has no seat check today |
| 22 | It doesn't drive without gravity. Going over the edge, cart and rider drift on together, and the rider can still get off | tg (Q8) | `riding.dm` `Process_Spacemove`; `code/game/atoms_movable.dm` `newtonian_move` |
| 23 | An empty cart is dragged and shoved, key or not. It has 300 integrity, and key, bag and upgrade go with it | tg | `_vehicle.dm`; `pimpin_ride.dm` `Destroy` |
| 24 | On release it is nudged out of fixed things, 0.25 m at most, then turns solid | adaptation | [dragging.md](../architecture/systems/dragging.md) Pitfalls; `DragRules.OverlapStopsMove` |
| 24a | The parked cart's solid boxes end ahead of the footplates, so it never turns solid around someone getting off; the footplates stay clickable | adaptation | `SeatAnchor.cs`: a controller inside a seat's colliders climbs onto it |
| 24b | Two ridden carts stop each other about 1.15 m apart, nose to nose | adaptation | decision 14's distance is for a person and lets the models overlap |
| 25 | A new `RiddenVehicle` behind `ISeat`; it neither rolls nor spins, so sprays, glide and chair bumps never touch it | SS3D | 2026-07_agent-first-composition.md; `ISeat.cs` |
| 26 | The body stays authoritative; mode, speed and the reverse latch are reconciled together | SS3D | networking-session.md; `BodyMoveNet.cs` |
| 27 | Anyone hooks, fills and unhooks the bag, rider aboard or not | tg | `pimpin_ride.dm` `item_interaction`, `try_remove_bag` |
| 28 | Putting things in the bag is from the menu. It swells on the hook as it fills, in shapes of its own there (owner, 2026-12-26) | SS3D | cleaning.md §4 |
| 29 | One upgrade at a time; a screwdriver takes it out | tg | `pimpin_ride.dm` `screwdriver_act` |
| 30 | Upgrades are spawned from the B menu until the Service lathe (`SCI2`) exists | SS3D (Q3) | owner, 2026-12-25; /tg/ prints them: `misc_designs.dm` `buffer_upgrade`, `vacuum_upgrade` |
| 31 | The buffer is free and leaves the floor dry; it cleans each tile entered, small loose items and lying people | tg | `code/datums/elements/cleaning.dm` |
| 32 | It takes a whole pool of blood, vomit, fuel and the like, and leaves one that is mainly water or lube, though its stains and litter go | tg (Q4) | `cleanable.dm` `wash`; `wet_floor.dm` never answers a wash |
| 33 | One tile at a time, and both within 0.15 m of a seam | adaptation | /tg/ vehicles are always on one tile |
| 34 | Buffer and vacuum work however the cart moves, dragged or keyless too | tg | `COMSIG_MOVABLE_MOVED` in both files |
| 35 | The vacuum takes every loose item the bag accepts, IDs and small guns included; a refusal is silent | tg | `code/datums/components/vacuum.dm` |
| 36 | Ridden, the cart's boxes sit on the Characters layer: walkers ignore them. Shots and swings look there too, but for what the attacker rides | adaptation | `BodySoftContact.ExcludedLayers` |
| 37 | No motor sound | tg (Q6) | `code/modules/vehicles/pimpin_ride.dm` plays none; `components/vacuum.dm` rustles |
| 38 | A rider aims a gun only as far round as arms and back reach; a one-handed gun leaves the other hand on the bars | adaptation (owner, 2026-12-25) | `combat.md` §3; `ISeat.TryGetAimArc`, `SeatedAim`. A 2D rider fires any way |
| 39 | A vehicle lines itself up with a doorway it meets off its middle or at an angle; walls stay solid | adaptation (owner, 2026-12-25) | `cleaning.md` §4a; `WayRound`. A 2D cart moves a tile at a time and never meets a door at an angle |

## 6. Phases

**Blind, PR A** (in order): `drive-rules`, `seat-seam`, `ridden-vehicle`, `drive-step`, `contact-doors-slips`, `vehicle-key`.
**Blind, PR B:** `bag-hook`, `upgrades`.
**Rig, PR A:** `model-export`, `cart-prefab`, `ride-scenarios`.
**Rig, PR B:** `upgrade-prefabs`, `cleaning-scenarios`.
**Each PR:** `docs`.

PR B needs PR A's cart prefab, so its rig work comes after A's. Both landed together.

## 7. Done when

| Check | Lane, tier | Todos |
|-------|------------|-------|
| Without a key it doesn't move and says why; with one it drives at 3 m/s | blind EditMode; rig PlayMode | drive-rules, vehicle-key, ride-scenarios |
| It passes a one-tile airlock the rider has access to, and stops at one they don't | rig PlayMode | contact-doors-slips, ride-scenarios |
| While turning, reversing, getting off or parking, the rider never ends up in a wall and the cart no more than about 10 cm | blind EditMode; rig PlayMode | drive-step, ridden-vehicle, ride-scenarios |
| It stops at a person, one against a wall too, and at another ridden cart | blind EditMode; rig PlayMode | contact-doors-slips, ride-scenarios |
| Office chairs, booths and walking into people behave as before | blind EditMode; existing PlayMode | seat-seam, contact-doors-slips |
| The rider looks right standing on it, with free, one-handed and full hands | rig visual | cart-prefab |
| A remote driver isn't pulled back while driving; a second client and a late joiner see it where it is | rig, existing mppm or a second client by hand | drive-step, ride-scenarios |
| The buffer clears a bloody corridor and leaves a water puddle; the vacuum bags its shards | blind EditMode; rig PlayMode | upgrades, cleaning-scenarios |
| Anyone can hook, fill and take the bag; one upgrade fits, a screwdriver takes it out; a destroyed cart leaves none of it | blind EditMode; rig PlayMode | bag-hook, upgrades, upgrade-prefabs, cleaning-scenarios |
| Cart, key and upgrades spawn from the B menu | rig PlayMode or by hand | cart-prefab, upgrade-prefabs |
| It drives well through a real station's corridors and doors | hand test: feel (Q2) | drive-rules, cart-prefab |

## 8. Risks

| Risk | Shows early as |
|------|----------------|
| A remote driver rubber-bands, because owner and server see people or doors in different places | the second-client check in `drive-step`, before any art goes in |
| `ISeat` changes break chairs | the sitting tests, run with `seat-seam` |
| The Characters layer doesn't take clicks on the cart | `ridden-vehicle`: read the interactions-runtime Pitfalls first; a layer of its own is a new decision. `Systems/Combat`'s structural hit resolvers skip that layer, so check that a ridden cart still takes damage |
| The corner checks make it stick in corridors and doorways | `drive-rules`' EditMode corridor cases, then the first ride |
| `HumanoidLivingController` passes the 900-line cap | the Class size check on `drive-step` |

## Implementation notes

- `JanicartScenarios` covers the key, the ride through an airlock, braking and getting off, stopping at a person and being shoved off. Not covered yet: reversing in a corridor, dragging it out from an angle, and getting off beside a wall.
- `mppm:janicart` covers a remote driver at 75 ms each way and a late joiner.
- The rider doesn't flop with the cart as a chair's sitter does, or their feet leave the plates. Their hands go with the bars (`ISeat.TryGetHandles`).
- A rider knocked toward the cart falls off its side or back, never onto it (owner, 2026-12-25).
