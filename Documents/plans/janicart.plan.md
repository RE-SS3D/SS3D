---
name: Janicart
overview: The first ridden vehicle, /tg/'s janicart. A janitor puts the key in, stands on the footplates and drives it through the station. A trash bag hooks on, and a floor buffer or a vacuum fits under it. The riding part is a small vehicle layer a second vehicle can reuse. Delivered in two PRs, A (ride and key) and B (bag and upgrades).
todos:
  - id: drive-rules
    content: "blind, PR A — new Systems/Vehicles: DriveRules (pure): turn toward the keys at a limited rate, drive along the heading, coast, Space brakes, a blocked turn backs up and stays in reverse until the keys change, people within 0.75 m block, another ridden cart at both footprints. VehicleProfile asset (speed, turn rate, radius, rider's spot, pose id, key). EditMode (DriveRulesTests)"
    status: pending
  - id: seat-seam
    content: "blind, PR A — ISeat gains RootPosition, its own exit spots, and whether it comes along when its sitter is dragged (replacing BodyDraggable's IDragTarget lookup). SeatAnchor answers as it behaves today. SeatRegistry.TryGetVehicle and a BodyCapabilities entry. EditMode (SeatRulesTests, exit order)"
    status: pending
  - id: ridden-vehicle
    content: "blind, PR A — RiddenVehicle : NetworkActor, ISeat. Ride and get off; the cart follows the body in LateUpdate; parked place from its NetworkTransform; a nudge clear of walls on release (0.25 m at most); boxes on the Characters layer while ridden, and the solid ones end ahead of the footplates; wheel and handlebar angle derived on each peer. EditMode for the nudge's cap"
    status: pending
  - id: drive-step
    content: "blind, PR A — the predicted step drives through a new VehicleStep, outside HumanoidLivingController (it is about 900 lines, the class-size cap). Drive mode, speed and the reverse latch go in BodyMoveReconcile together; the controller's radius follows the mode; no wind while riding; the rider's spot is checked against fixed things and an offending turn or move is undone. Protocol-Bump: yes. EditMode"
    status: pending
  - id: contact-doors-slips
    content: "blind, PR A — BodySoftContact uses the sum of both radii and the rider's spot as a second point; airlock approach reach grows by the footprint's extra radius, and the doorway scan counts the ridden cart; a rider slips as if in galoshes (lube and ice only). EditMode (BodyMoveNetTests, AirLockProximityServiceTests, slip rule)"
    status: pending
  - id: vehicle-key
    content: "blind, PR A — VehicleKey item and VehicleIgnition: click puts it in, the rider's menu takes it out, no key means no drive with a line at most every 5 s, examine lines. EditMode (key gate)"
    status: pending
  - id: model-export
    content: "rig, PR A — Janicart.blend into SS3D-Art Entities/Vehicles (its own PR there), Tools/export_janicart.py in the style of export_janitorial_cart.py, FBX into Assets/Art/Models/Entities/Vehicles, art index rerun"
    status: pending
  - id: cart-prefab
    content: "rig, PR A — tier-B recipe for the cart (profile, footprint boxes, Draggable, 300 integrity, no floor bolts), the key prefab made by hand, tile palette entry, icons from the icon baker, the standing pose authored in the pose viewer's Objects tab, motor sound"
    status: pending
  - id: ride-scenarios
    content: "rig, PR A — PlayMode JanicartScenarios: key, ride, door, corridor reverse, stop at a person, F knocks the rider off, park at an angle and drag it out, get off beside a wall. A second client by hand, or an existing mppm scenario, for driving and late joining"
    status: pending
  - id: map-placement
    content: "rig, PR A — the cart and its key in the custodial closet of a map (owner, in the map editor; Q1)"
    status: pending
  - id: bag-hook
    content: "blind, PR B — the bag hook: hook on, put things in from the menu, anyone unhooks it, one shape while hooked (TrashBag.ShowAs). Reuses CartSlot. EditMode"
    status: pending
  - id: upgrades
    content: "blind, PR B — one upgrade slot, screwdriver out; the buffer (ServerMop with no mop, FloorLitter.ServerClear, small items and lying people washed); the vacuum (loose items the bag accepts). Each on tiles entered, however the cart moves. EditMode (tiles entered, what the bag takes)"
    status: pending
  - id: upgrade-cargo
    content: "blind, PR B — SupplyCatalogSetup: Janicart upgrades (one buffer, one vacuum), Supplies, 400 (Q3). AssetAudit (SupplyCatalogAssetTests)"
    status: pending
  - id: upgrade-prefabs
    content: "rig, PR B — buffer and vacuum prefabs made by hand, icons, hook and slot wired by the cart recipe, supply catalog recipe run"
    status: pending
  - id: cleaning-scenarios
    content: "rig, PR B — JanicartScenarios: the buffer takes blood and litter and leaves the floor dry; the vacuum bags shards, stops at a full bag and does nothing without one; the bag and upgrade come off and go with a destroyed cart. A second client sees the clean floor"
    status: pending
  - id: docs
    content: "blind, PR A and B — update-system-docs: a vehicles system map, INDEX, cleaning and furniture maps, JAN24's status (and its slice once accepted, Q7), roadmap"
    status: pending
---

# Janicart

## 1. Implements

- **Catalog:** `JAN24` in [expected-content-station.md](../milestones/expected-content-station.md) (new row, tier `later`, still proposed). No slice yet: one can't name a proposed row (Q7).
- **Design:** [cleaning.md](../design/cleaning.md) §4a (new); §3 for what cleaning does to a floor; §5 for the bag.
- **Deviates from /tg/** where 3D needs it, each recorded in §4a: limited turning and reversing, braking before getting off, a stunned rider falls off, riding ends when someone pulls the rider.

## 2. Starting state

- **Seats:** `Systems/Furniture/Seats/SeatAnchor.cs` behind `ISeat`; the body runs the sitting (`Humanoid/Body/BodySeating.cs`, `SeatRules.cs`). An office chair rolls inside the predicted step (`SeatedStep.cs`, `HumanoidLivingController.Prediction.cs`). Its sitter's capsule is narrower than the chair, which is fine for a chair and not for a cart whose nose is a metre ahead of the rider.
- **Cleaning:** `FloorLiquidSubSystem.ServerMop`, `FloorLitter.ServerClear` and `CleanerWash` already clean dry, for the cleanbot, foam and spray. `Cleaning/Cart/CartSlot.cs` holds a tool on the pushable cart. `TrashBag` holds litter.
- **Missing:** anything driven, a vehicle key, the upgrades.
- **Model:** cleaned and exported, not in either repo. Body 1.02 × 1.14 × 1.02 m with both front wheels fixed, a rear wheel and handlebars that turn, the key, both upgrades. Footplates 0.27 m up, 0.6 m behind the centre. The game's human fits it.
- **Open PRs touching the same files:** `RE-SS3D/SS3D#2024` (melee feel) and `RE-SS3D/SS3D#2009` (handcuffs), both in `HumanoidLivingController.Prediction.cs`. Start `drive-step` after they land, or expect conflicts.

## 3. Owner questions

None blocks the build. Q7 blocks only the milestone edit it names.

| # | Question | Recommendation the build follows | Todos |
|---|----------|----------------------------------|-------|
| Q1 | Which map gets a janicart? Until one does, nobody can ride it. | Firststation's custodial closet, cart and key together, as /tg/'s maps do. You place it in the map editor | map-placement |
| Q2 | How should steering feel? | The cart turns toward the keys at about 180° a second and drives the way it points. In a corridor too narrow to turn in, it backs up. Settled by a playtest | drive-rules |
| Q3 | Where do the upgrades come from, with no lathe yet? | A cargo pack with both, 400 credits, until the Service lathe exists (`SCI2`) | upgrade-cargo |
| Q4 | May the buffer clear whole puddles, not only stains? It is fast and free, so it beats the mop. | Yes: it has to be bought, it can't get between furniture, and foam and spray already do | upgrades |
| Q5 | Is a little clipping fine? The driving shape is a circle, so the front corners can dip into a wall by up to 25 cm at an angle. | Yes for the first version; add nose checks if it looks bad | drive-step |
| Q6 | What does the motor sound like? | A quiet electric hum that rises with speed | cart-prefab |
| Q7 | Accept `JAN24`, and where does it go? | Accept it, in a new slice of [crew-life.md](../milestones/crew-life.md), "Riding the janicart", which the gate **A quiet shift** doesn't depend on. **Blocking** only for that slice | docs |
| Q8 | What happens over open space? | The rider floats off and the cart drifts as loose furniture does | ridden-vehicle |

## 4. Design changes

| Doc | Change | Source |
|-----|--------|--------|
| cleaning.md §4a (new) | The janicart: key, riding, steering, people and doors, coming off, bag, buffer, vacuum | `code/modules/vehicles/pimpin_ride.dm`, `ridden.dm`; `code/datums/components/riding/` |
| cleaning.md §8 | The janicart leaves "Out of scope" | as above |

## 5. Decision log

From a self-grill of three question rounds, which ended with an empty frontier; 24a and 24b close the two gaps its last pass found and were not questioned again. `Q` marks a row that is also an owner question.

| # | Decision | Tag | Source |
|---|----------|-----|--------|
| 1 | A new proposed row, later a slice outside the gate; two PRs, and A ships alone | low-confidence (Q7) | crew-life.md Slices |
| 2 | 3 m/s, three quarters of a run, one speed. The rider's health, gear and tiredness don't change it | tg | `riding.dm` `vehicle_move_delay = 2`; `config/game_options.txt` `RUN_DELAY 1.5` (`pimpin_ride.dm`'s `movedelay = 1` is unused) |
| 3 | Deep liquid slows it as it slows a walker | adaptation | cleaning.md §2; /tg/ has no deep liquid |
| 4 | It turns toward the keys at a limited rate, drives along its heading, and can turn on the spot | adaptation (Q2) | `riding_vehicle.dm` `handle_ride` steps any way at once |
| 5 | A blocked turn backs up at half speed, and stays in reverse until the keys are let go or point over 45° elsewhere | low-confidence (Q2) | no source; a playtest settles it |
| 6 | Riding and getting off take the seat's times and reach, measured to the footplates | SS3D | `SeatRules.cs` (owner, 2026-12-15) |
| 7 | Space brakes; held once nearly stopped, it gets off | adaptation | `SeatRules.HoldToStandSeconds`; Space is also the run key |
| 8 | Anyone puts the key in; it stays in; only the rider takes it out; you can mount without it but not drive | tg | `ridden.dm` `item_interaction`, `click_alt`; `riding_vehicle.dm` `driver_move` |
| 9 | Taking the key out is in the cart's menu, not alt-click | adaptation | `ridden.dm` `click_alt` |
| 10 | Placed on maps with its key, not sold by cargo. A lost key isn't replaced | tg (Q1) | `_maps/map_files/MetaStation/MetaStation.dmm`; `cargo/packs/service.dm` |
| 11 | Riding, the body's root is the cart's centre and the rider is drawn 0.6 m behind it | adaptation | `riding_vehicle.dm` janicart offsets: one shared tile, the rider drawn 12 px off |
| 12 | A 0.45 m circle is what collides, the same on owner, server and replays | adaptation (Q5) | a one-tile doorway is 1 m clear |
| 13 | A turn or move that puts the rider in something fixed is undone. Bodies, loose furniture and items don't count | adaptation | keeps owner and server in agreement |
| 14 | A standing person within 0.75 m stops the cart; the cart isn't pushed by them, and they drift clear at 0.7 m. Lying people are rolled over | tg | `/obj/vehicle` `density = TRUE`; `BodySoftContact.cs` |
| 15 | Doors open to the rider's access, from 0.2 m further out than for a walker | tg | `riding.dm` `vehicle_bump`; `AirLockOpener.cs` |
| 16 | Knocked down, Downed, dead or shoved with F: off the cart, which coasts to a stop | SS3D | `BodySeating.ServerLeave`, `BodyShove.ServerKnockOutOfSeat` (owner, 2026-12-15); /tg/ keeps a stunned janicart rider on |
| 17 | Pulling the rider pulls them off; a ridden cart can't be pulled | adaptation | the booth rule in `BodyDraggable.cs` (owner, 2026-12-15) |
| 18 | No rule about hands: riders use items, shoot, carry two things and even drive cuffed | tg | `riding_vehicle.dm` janicart sets no `ride_check_flags`; `ridable.dm` passes `NONE` |
| 19 | The cart never turns to the rider's aim. A free hand holds the bars | adaptation | `SeatLayer.cs` held weights |
| 20 | A rider slips only on lube and ice, as in galoshes | tg | `_open.dm` `slip()`, `GALOSHES_DONT_HELP` |
| 21 | Wind doesn't move a ridden cart; a blast does | adaptation | `HumanoidLivingController.Prediction.cs` `PushStep` has no seat check today |
| 22 | It doesn't drive without gravity; over open space the rider floats off | tg / low-confidence (Q8) | `riding.dm` `Process_Spacemove` |
| 23 | An empty cart is dragged and shoved, key or not. It has 300 integrity, and key, bag and upgrade go with it | tg | `_vehicle.dm`; `pimpin_ride.dm` `Destroy` |
| 24 | On release it is nudged out of fixed things, 0.25 m at most, then turns solid | adaptation | [dragging.md](../architecture/systems/dragging.md) Pitfalls; `DragRules.OverlapStopsMove` |
| 24a | The parked cart's solid boxes end ahead of the footplates, so it never turns solid around someone getting off; the footplates stay clickable | adaptation | `SeatAnchor.cs`: a controller inside a seat's colliders climbs onto it |
| 24b | Two ridden carts stop each other about 1.15 m apart, nose to nose | adaptation | decision 14's distance is for a person and lets the models overlap |
| 25 | A new `RiddenVehicle` behind `ISeat`; it neither rolls nor spins, so sprays, glide and chair bumps never touch it | SS3D | 2026-07_agent-first-composition.md; `ISeat.cs` |
| 26 | The body stays authoritative; mode, speed and the reverse latch are reconciled together | SS3D | networking-session.md; `BodyMoveNet.cs` |
| 27 | Anyone hooks, fills and unhooks the bag, rider aboard or not | tg | `pimpin_ride.dm` `item_interaction`, `try_remove_bag` |
| 28 | Putting things in the bag is from the menu, and it keeps one shape on the hook | SS3D | cleaning.md §4 |
| 29 | One upgrade at a time; a screwdriver takes it out | tg | `pimpin_ride.dm` `screwdriver_act` |
| 30 | Upgrades come from cargo for now | taste (Q3) | /tg/: `misc_designs.dm` `buffer_upgrade`, `vacuum_upgrade` |
| 31 | The buffer is free and leaves the floor dry; it cleans each tile entered, small loose items and lying people | tg | `code/datums/elements/cleaning.dm` |
| 32 | It takes whole pools too | taste (Q4) | `ServerMop`, as `CleanerFoam.cs` and `SprayPuff.cs` use it |
| 33 | One tile at a time, and both within 0.15 m of a seam | adaptation | /tg/ vehicles are always on one tile |
| 34 | Buffer and vacuum work however the cart moves, dragged or keyless too | tg | `COMSIG_MOVABLE_MOVED` in both files |
| 35 | The vacuum takes every loose item the bag accepts, IDs and small guns included; a refusal is silent | tg | `code/datums/components/vacuum.dm` |
| 36 | Ridden, the cart's boxes sit on the Characters layer: walkers ignore them. That clicks and shots still reach them is checked in the build | adaptation | `BodySoftContact.ExcludedLayers` |
| 37 | The motor's sound | taste (Q6) | /tg/'s janicart is silent |

## 6. Phases

**Blind, PR A** (in order): `drive-rules`, `seat-seam`, `ridden-vehicle`, `drive-step`, `contact-doors-slips`, `vehicle-key`.
**Blind, PR B:** `bag-hook`, `upgrades`, `upgrade-cargo`.
**Rig, PR A:** `model-export`, `cart-prefab`, `ride-scenarios`, `map-placement`.
**Rig, PR B:** `upgrade-prefabs`, `cleaning-scenarios`.
**Each PR:** `docs`.

PR B needs PR A's cart prefab, so its rig work comes after A lands.

## 7. Done when

| Check | Lane, tier | Todos |
|-------|------------|-------|
| Without a key it doesn't move and says why; with one it drives at 3 m/s | blind EditMode; rig PlayMode | drive-rules, vehicle-key, ride-scenarios |
| It passes a one-tile airlock the rider has access to, and stops at one they don't | rig PlayMode | contact-doors-slips, ride-scenarios |
| Neither cart nor rider ends up in a wall while turning, reversing, getting off or parking | blind EditMode; rig PlayMode | drive-step, ridden-vehicle, ride-scenarios |
| It stops at a person, one against a wall too, and at another ridden cart | blind EditMode; rig PlayMode | contact-doors-slips, ride-scenarios |
| Office chairs, booths and walking into people behave as before | blind EditMode; existing PlayMode | seat-seam, contact-doors-slips |
| The rider looks right standing on it, with free, one-handed and full hands | rig visual | cart-prefab |
| A remote driver isn't pulled back while driving; a second client and a late joiner see it where it is | rig, existing mppm or a second client by hand | drive-step, ride-scenarios |
| The buffer cleans a bloody corridor, dry; the vacuum bags its shards | blind EditMode; rig PlayMode | upgrades, cleaning-scenarios |
| Anyone can hook, fill and take the bag; one upgrade fits, a screwdriver takes it out; cargo sells the pair; a destroyed cart leaves none of it | blind EditMode, AssetAudit; rig PlayMode | bag-hook, upgrades, upgrade-cargo, upgrade-prefabs, cleaning-scenarios |
| A janitor on a real map rides from the closet to a mess and back | hand test: feel | map-placement |

## 8. Risks

| Risk | Shows early as |
|------|----------------|
| A remote driver rubber-bands, because owner and server see people or doors in different places | the second-client check in `drive-step`, before any art goes in |
| Something reads the body's root as where the person is, and is now 0.6 m off | clicks, shoves or the camera feeling off in the first ride |
| `ISeat` changes break chairs | the sitting tests, run with `seat-seam` |
| The Characters layer doesn't take clicks on the cart | `ridden-vehicle`: read the interactions-runtime Pitfalls first; a layer of its own is a new decision. `Systems/Combat`'s structural hit resolvers skip that layer, so check that a ridden cart still takes damage |
| `HumanoidLivingController` passes the 900-line cap | the Class size check on `drive-step` |
