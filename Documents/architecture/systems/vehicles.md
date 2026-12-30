> Code paths: Assets/Scripts/SS3D/Systems/Vehicles/, Assets/Scripts/SS3D/Systems/Entities/Humanoid/Driving/, Assets/Content/Data/Vehicles/, Assets/Content/WorldObjects/Furniture/Generic/Janicart.prefab
> Entry points: RiddenVehicle, VehicleStep, DriveRules, VehicleProfile, VehicleIgnition, SeatRegistry.TryGetVehicle
> Status: partial
> Verified: fdd8c3397 — 2026-12-30

# Vehicles

## Overview

Things a player rides and drives. The janicart ([cleaning.md](../../design/cleaning.md) §4a) is the first and only one: it goes, steers, reverses, brakes, needs its key and passes airlocks. Its trash bag hook, floor buffer and vacuum are `Janicart`'s, in [cleaning](cleaning.md). It has no motor sound. No map has one; it, its key and its upgrades come from the B menu (search "janitor"), and `spawn Janicart` stands one in front of you.

**A vehicle is a seat.** `RiddenVehicle` implements `IVehicle`, an `ISeat`, so getting on and off, a knockdown and a pull all run through `BodySeating` as for a chair ([furniture](furniture.md)). It answers no to `Rolls`, `Spins` and `ComesAlong`, so sprays, glide and chair bumps leave it alone. A conveyor belt moves it through its rider's step (`VehicleStep.TryCarry`), as far as the vehicle has room. Ridden, every peer puts it on what it stands on, a conveyor belt or the floor (`DeckSteps.Settle`), and `VehicleRoom` doesn't count a belt as in the way.

**The body does the moving.** While someone rides, their root is the vehicle's centre and they are drawn on the footplates behind it (`RiderOffset`). The predicted body step hands over to `VehicleStep.Take`, on owner, server and replays; `BodyMoveState.Drive` (speed, reverse latch, the way it lines up along) goes back in the reconcile. The vehicle follows the drawn body in `LateUpdate` on every peer, and stays where it was left.

**Two folders, one direction.** What a body needs to ride (`IVehicle`, `VehicleProfile`, `DriveRules`, `VehicleStep`, `VehicleFall`) is in `Entities/Humanoid/Driving`, beside its seats; `Systems/Vehicles` is the vehicles themselves and depends on it. Nothing in Entities or Furniture may use `Systems/Vehicles` (`SystemsFolderCycleTests`).

**Aboard a shuttle** it drives in the deck's terms: `VehicleStep` gives `DriveRules` its place, heading, keys and room as the body's `GridFrame` has them (`GridRoom` asks the world's room), and turns the answer back. Without a grid the frame is the world. The cart is loose furniture, so it hangs under the hull it stands on, ridden or not.

**What stops it.** Its controller, widened to `VehicleProfile.Radius` for the move, meets walls and furniture. `VehicleRoom` adds the rider's spot and the front corners, against fixed things only: bodies and loose furniture stand in different places for owner and server. People and creatures stop it by distance (`VehicleStep.StopAtOthers`). Deep liquid slows it by a walker's `WadeSpeedFactor`. Ridden, its boxes go on the Characters layer; let go, `VehicleParking` nudges it out of walls before they turn solid.

## Start here

- `Systems/Entities/Humanoid/Driving/DriveRules.cs` — pure: turning toward the keys, speed, reversing, braking, stopping at a person
- `Systems/Entities/Humanoid/Driving/WayRound.cs` — pure: finds the doorway it meets off its middle or at an angle and lines up with it, for every ridden vehicle
- `Systems/Entities/Humanoid/Driving/VehicleStep.cs` — the driving part of the body's step, with and without gravity
- `Systems/Vehicles/RiddenVehicle.cs` + `VehicleInteractions.cs` — who rides, the seat phases, Ride, Get off, Insert key, Take key
- `Systems/Vehicles/VehicleIgnition.cs` — the key, shown in the keyhole, and the line that says there is none
- `Systems/Vehicles/VehicleRoom.cs`, `VehicleParking.cs` — room for the rider and corners; the nudge on letting go
- `Systems/Vehicles/VehicleSteering.cs` — bars and, the other way, the rear wheel, on each peer from the turn it sees
- `Systems/Vehicles/VehicleEngineShake.cs` — the idle shake while the key is in, of the `Body` child alone, never the networked root; what hangs on the body (key, bag) is its child; the wheels, the rider and the bars they hold aren't
- `Systems/Entities/Humanoid/Driving/VehicleFall.cs` — which way a knocked-off rider falls; `RagdollPush` asks it
- `Content/Data/Vehicles/JanicartProfile.asset` — speeds, turn rate, radius, corners and key, tunable while playing
- `HumanSeatPoses.asset`, pose `Janicart` — how the rider stands, fingers closed round the bars ([entities-procedural-poses](entities-procedural-poses.md))
- `Tools/export_janicart.py` — builds `Janicart.fbx`, `JanicartKey.fbx` and the two upgrades' models from the `.blend`
- Tests: `DriveRulesTests`, `WayRoundTests`, `AimLimitTests` (EditMode), `JanicartScenarios` (PlayMode), `mppm:janicart` (a remote client drives under lag, leaves, and rejoins to a cart the host rides)

## Extension points

- **Another ridden vehicle:** a prefab with `RiddenVehicle`, a `VehicleProfile` asset of its own, a rider's spot and a pose in the seat pose library. Leave the profile's key empty and the ignition off for one that needs none.

- **The key in the lock:** the `KeySlot` child stands where the key does, and the key's `LockPoint` lands on it; another vehicle's key needs one too. Its container shows its item but isn't an `IOpenStorage`, so a click takes no key: only the rider's Take key does.
- **Hands on something that moves:** `ISeat.TryGetHandles` gives its pivot and its turn from rest. `SeatLayer.FollowHandles` keeps the hands where the authored pose holds it, on any seat (a yoke, a joystick). It must turn before the body poses: `VehicleSteering` runs at order 3, `ProceduralGameBody` at 5. `SeatLayer.HoldHandles` puts the hands back once the aim or a look has turned the torso, and a gun aimed in one hand takes only that arm off.
- **How far a sitter aims:** `ISeat.TryGetAimArc` gives an `AimArc` (gun hand's side, across the body, both hands), the vehicle's from its profile. `SeatedAim.LimitOf` picks the side for the hold; `ProceduralGameBody` poses the gun within it on every peer and `SeatedAim.ShotRay` fires within it on the server. A seat that turns to the aim (a chair) returns false and nothing is limited. Throws and swings aren't limited by it.

## Pitfalls

- **It couldn't pass any airlock:** an open one leaves only 0.81 m between its leaves, less than its tile. `VehicleProfile.Radius` must stay under 0.4 m, and the corners inside it. The janicart's model is wider and overlaps the door's edges by about 10 cm.
- **It stuck in doorways met at an angle:** `WayRound` turns it to the opening and moves it sideways, only into free room. Doorposts stand out from the wall, so a front corner beside one blocks the way sideways and it backs off first (`WayRound.LineUp`). `VehicleRoom.Clear` is the test for free.
- **It couldn't leave a wall it stood along:** its back, with the rider, swings into the wall as it turns off, so steering away did nothing, or it followed the wall. `WayRound.EaseOff` slides it toward the keys until it can turn, and `PullsAway` keeps it from looking for a doorway then.
- **It wavered beside a doorway:** the way the keys point opens and shuts every step next to a corner. `DriveState.LinesUp` keeps it on its way until the keys' way is open for a metre. Keep that latch in the predicted state, or owner and server disagree.
- **The rider rode on in the air after a vent:** the controller climbed it and nothing brought it down. `VehicleStep.Slide` runs `BodyGround.Step` before each move.
- **The rider's feet swung off the plates at speed:** the seated flop (`SeatFlop`) is for office chairs. `SeatLayer` skips it for a seat with handles (`ProceduralBodyState.HasSeatHandles`).
- **A knocked-off rider got up on top of it:** the push from behind threw the ragdoll onto its box. The seat lets go before the ragdoll is pushed, so `RagdollPush.NoteVehicle` notes where the vehicle lies first, and `VehicleFall.Off` turns the push to the side or back.
- **A rider and the camera vanished:** a seat pose with a number that didn't parse loads as NaN with no error, and reaches the skeleton. Check a hand-written entry of `HumanSeatPoses.asset`: every rotation has length 1.
- **It drives through a combat dummy:** a dummy's `HumanoidLivingController` is off, so it isn't solid to walkers either. Remove `CombatDummyBootstrap` and enable the controller to test against a person.

- **It drove at full speed without gravity:** a seat holds its sitter to the deck, and that kept the step from floating. `HumanoidSpaceSupport.GetSupportFor` leaves vehicles out. Afloat, `VehicleStep.Drift` keeps the rider's room as driving does, or the back goes into a wall, and `FloatBob` leaves seated bodies alone, or the rider bobs off the bars.
- **A disconnected rider's cart rolled in the wind:** nobody's step runs then, `UnownedStep` does, and it drops the pushes on a vehicle.
- **Its key and bag fell out when it broke:** `BlastLooseItems.EmptyPlaced` empties broken furniture onto the floor first, when its own plating goes too. `IKeepsContents`, on `RiddenVehicle`, has them destroyed instead; the nuke disk is rescued.

- **Shots and swings went through a ridden one:** on the Characters layer it was out of their masks. `RangedStructuralHitResolver` and `MeleeStructuralHitResolver` look there too, and leave out what the attacker rides (`SeatRegistry.VehicleOf`).
- **A rider couldn't hit an item on the floor ahead:** their own cart was the first surface the aim met. A new aim check of a swing leaves out what the swinger rides too, as `MeleeItemHit.IsOwn` and `SwingTarget.TryFind` do.
- **A client could take the key or upgrade by container command:** a container without a panel is still open to those. Put `ShutContainer` on each place only the machine may fill, on the place, not the root, or the hooked bag is shut too.
- **It slides and squares up along x and z.** A hull is turned, so those are the deck's axes, not the world's: anything new in `DriveRules` or `WayRound` gets deck terms and must not read the scene itself; ask `IVehicleRoom`.
- **A rider never slipped:** a seated body isn't on its feet. `BodySoles.MaySlip` lets lube and ice through, and `SlipLaunch` turns the throw off the vehicle.

## Depends on / Used by

- **Depends on:** [body-network](body-network.md) (the predicted step), [entities](entities.md) (`BodySoftContact`), [furniture](furniture.md) (seats, airlocks), [dragging](dragging.md) (an empty one is pulled), [inventory](inventory.md) (the key's slot)
- **Used by:** [cleaning](cleaning.md) (the janicart)

## Related docs

- Design: [cleaning.md](../../design/cleaning.md) §4a
- Plan: [janicart](../../plans/janicart.plan.md)
- Catalog: [expected-content-station.md](../../milestones/expected-content-station.md) (JAN24)
