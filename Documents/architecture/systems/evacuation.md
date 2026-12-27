> Code paths: Assets/Scripts/SS3D/Systems/Evacuation/, Assets/Scripts/SS3D/UI/MachineInterface/CommsConsole*.cs, Assets/Scripts/SS3D/UI/MainHud/Components/EvacChip.cs
> Entry points: EvacuationSubSystem, EvacStateMachine, EvacShuttle, CommsConsoleController
> Status: shipped
> Verified: 7b78b2dfa — 2026-12-27

# Evacuation

## Overview

The crew's way to end a round ([round-end.md](../../design/round-end.md) §3): a Command ID calls the shuttle at a communications console, it flies in and docks, leaves with whoever is aboard, and its arrival at CentCom ends the round. The shuttle is a moving grid ([shuttles](shuttles.md)) flown by the clock; nobody steers it.

**The clock leads, the shuttle follows.** `EvacStateMachine` (pure) goes Idle → Called → Docked → InTransit → Arrived, or Called → Returning → Idle on a recall, and is the only thing that decides when. `EvacuationSubSystem` ticks it on the network tick, stops it while `RoundHolds.ClockHeld`, and tells `EvacShuttle` where to be by the seconds left. A late, blocked or damaged shuttle never delays a phase. Clients get the phase, whole seconds, the recall lock and the dock's name, and nothing else.

**What it holds of the round** (`RoundSubSystem.Holds`, [rounds-lobby](rounds-lobby.md)): `TimeLimitHeld` from the call until arrival or recall, `ArrivalsClosed` (late join and respawn) from departure, and `RequestRoundEnd(RoundEndRequest.Evacuated(…))` on arrival. The request carries an `IEvacuationResult`: everyone's fate, and whether a thing is aboard, which Nuke Ops asks about the disk ([gamemodes-roles-traits](gamemodes-roles-traits.md)).

**Aboard** means the outermost holder stands over a floor or door cell of the shuttle. `EscapeRoster` is locked at departure and resolved on arrival: escaped, lost aboard, left behind, died.

## Start here

- `Systems/Evacuation/EvacuationSubSystem.cs` — calls, recalls, the automatic call, announcements, the round's side; on `NetworkSystemsHub`
- `Systems/Comms/CommsAudioTrackIds.cs` — the announcer's clips for called, docked and recalled (/tg/), played after the chime; the departure has none, as in /tg/
- `Systems/Evacuation/EvacEngineAudio.cs` — the hyperspace sounds (/tg/), from the engines, on each change of the drive's state (`Due`, pure): revving up as it charges, the jump, and coming out at the station and before CentCom. The jump is also heard where it was made, by those left behind. The hum aboard is the generic room ambience
- `Systems/Evacuation/EvacStateMachine.cs`, `EvacAutoCallRule.cs`, `EscapeRoster.cs`, `EvacTimes.cs` — pure rules and durations
- `Systems/Evacuation/EvacShuttle.cs`, `EvacShuttleRoute.cs` — the flight. In: hyperspace (270 m out, at rest), out of it 8 s before the dock takes over, 25 m in front, slowing to a 1.5 m standoff, then `GridDocking`. Out: backs off 4.5 m in 6 s, charges for 5.5 s, jumps, and comes out 6 s before CentCom. Both set the `ShuttleDrive`, and a jump with people aboard calls `HyperspaceJolt`
- `Systems/Evacuation/EvacShuttleBuilder.cs` — lays the template on the shuttle's own map over some frames, out of sight
- `Systems/Evacuation/EvacDockClearing.cs`, `LooseThings.cs` — empties the place it docks at; people and items are moved out, builds removed
- `Systems/Evacuation/EvacHatch.cs` — shuts and bolts the hatch in any power state, and moves whoever stands in it inside
- `UI/MachineInterface/CommsConsoleController.cs` — the console page ([machine-interface](machine-interface.md)); checks who asks, the subsystem checks the rules
- `UI/MainHud/Components/EvacChip.cs` — the countdown, for everyone in the round, with or without a body
- `Systems/IngameConsoleSystem/Commands/EvacCommand.cs` — `evac call|recall|dock|launch|status`; an admin's call also works in the first minutes
- `Systems/Evacuation/Editor/EvacuationContentRecipe.cs` — tier-B recipe for the console, the shuttle's root and the dock marker

## Extension points

- **Another shuttle layout:** edit the official template `Builds/Game/Data/Templates/Evacuation.json`: one door cell with the dock's direction, floor under every cell, no decals or paint. `EvacuationLayoutTests` says what is missing.
- **A station that can be evacuated:** place the **Evac Dock** marker (Scripts → Spawn Points) in the airlock, pointing out to space (`SpawnPointKind.EvacDock`, the first one counts), and a `CommunicationsConsole`. Validate Map warns when there is no dock or the hull has no room.
- **Something that reads who escaped** (an objective): `RoundOutcomePlayer.Fate`, or `IEvacuationResult.Fates` while the round ends.
- **Another thing on the console:** add it to `CommsConsoleSnapshot` and its serializer.
- **Testing one:** `evac call`, `evac dock`, `evac launch` cut each wait to 8 s.

## Pitfalls

- **A skipped countdown makes the shuttle jump.** `evac dock` leaves it 8 s of a 40 s run. Only an admin sees this.
- **After a jump, wait `SettlingTicks` before docking.** The grid's speed is the jump's for a tick, and docking takes it over: the hull shot past its dock.
- **The dock is cleared before the hull is within 20 m.** Once the deck is under somebody they are its passenger and can't be put out of its way.
- **A dock with no floor never docks:** `DockFit` answers `NoPort` for good. The shuttle stands at its place anyway and `ServerAtDock` is true, so ask that and not the grid's dock phase.
- **A hull on a chunk's edge held its air through a breach:** a cell with no chunk beside it is walled off there. `LaySpaceAround` makes the chunks before the first tile stands ([atmospherics](atmospherics.md)).
- **The shuttle's template isn't in the player.** A release has it in `Data/Maps/Official/Templates` (`manifest.py package`); a build made straight from the Editor has no such folder and reads `Data/Templates` (`PersistencePaths.OfficialTemplates`). A server with neither refuses every call with `EvacRefusal.NoShuttle`.
- **Rounds must not reference Evacuation.** It would close a folder cycle (`SystemsFolderCycleTests`): the round exposes two flags and an interface, and Evacuation sets them.

## Tests

- EditMode: `EvacuationRulesTests` (state machine, automatic call, roster, timer), `EvacShuttleRouteTests`, `EvacuationLayoutTests` (the shipped shuttle, and dock and console on both stations), `CommsConsoleTests`, `NukeOpsRulesTests`.
- PlayMode: `scenarios:Evacuation`: one whole evacuation in the test room, with things in the dock, a breach, somebody in the hatch and somebody left behind.

## Depends on / Used by

- Depends on: [shuttles](shuttles.md), [tile](tile.md), [rounds-lobby](rounds-lobby.md), [furniture](furniture.md) (airlocks), [entities](entities.md), [atmospherics](atmospherics.md), [chat-audio-screens](chat-audio-screens.md) (announcements).
- Used by: [machine-interface](machine-interface.md), the main HUD, the lobby's Join.

## Related docs

- [evacuation-shuttle plan](../../archive/plans/evacuation-shuttle.plan.md) (decision log), [shuttles.md](../../design/shuttles.md) §1, [antagonist-content.md](../../design/antagonist-content.md) §6
