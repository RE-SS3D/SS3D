> Code paths: Assets/Scripts/SS3D/Systems/Director/, Assets/Scripts/SS3D/Systems/Rounds/EventDirectorSettings.cs, Assets/Scripts/SS3D/UI/Lobby/LobbyEventSettings.cs
> Entry points: DirectorSubSystem, DirectorRun, IStationEvent, StationEvents, StationSense, EventDirectorSettings
> Status: partial
> Verified: 8bdeb05a3 — 2026-12-30

# Event director

## Overview

Starts station events by how the round is going ([event-director.md](../../design/event-director.md)). Built: the waves, tension, the storytellers, and the events the design lists as built. The rest are planned in the [effort](../2026-12_event-director.md).

`DirectorSubSystem` is a plain server service that syncs nothing. Once a second of an ongoing round (`SimulationClock` channel `director`) it has `StationSense` fill a `StationReading` and hands that to the round's `DirectorRun`. The run holds the wave (`DirectorWave`), who has waited for work (`JobDemand`), what has happened (`EventHistory`), the picked event in its 30 s warning, in which only an admin hears of it, and the ones under way. An announced event is under way from its announcement and starts after its `Lead`. `EventPicker` says which events are possible and why the others aren't. The rules are plain C# that touch no scene.

On is the default. **Shadow** picks, logs and pretends, and starts nothing. **Off** starts nothing new. Switched off mid-round, the run stays, so running events still end and it remembers them when it is switched on again; what only pretended in shadow doesn't use up an event's share. The settings are a server rule: saved, applied at once in any round state, and edited in Server Settings > Events. Each control sends only its own field (`EventDirectorSettings.TryMerge`), so quick changes and two admins don't undo each other. How often scales the gaps, the build-up and the rest.

The folder is a leaf: only the console, the lobby and `SystemsBootstrap` use it, and no gameplay system calls it.

## Start here

| Need | File |
|------|------|
| The tick, admin actions, telling the station | `Systems/Director/DirectorSubSystem.cs` |
| One round's decisions | `Systems/Director/DirectorRun.cs` |
| Waves and holds; tension | `Systems/Director/DirectorWave.cs`, `Tension.cs` |
| Why an event can't come now | `Systems/Director/EventPicker.cs` |
| Every number | `Systems/Director/DirectorTuning.cs`; per storyteller `StorytellerRules.cs` |
| What it sees of the station | `Systems/Director/StationSense.cs`, `StationReading.cs` |
| Where events hit | `Systems/Director/StationRooms.cs`, `StationHull.cs`, `DustLine.cs` |
| The events | `Systems/Director/Events/` |
| Meteors in flight, and sparks clients see | `Systems/StructuralDamage/HazardSubSystem.cs`, `MeteorView.cs` |
| The log | `Systems/Director/DirectorJournal.cs` |
| The `director` command | `Systems/IngameConsoleSystem/Commands/DirectorCommand.cs` |
| Settings and their form | `Systems/Rounds/EventDirectorSettings.cs`, `UI/Lobby/LobbyEventSettings.cs` |

## Extension points

- **A new event** is one class in `Events/`, deriving from `StationEvent`; `StationEvents.All` finds it by type. `TryPlan` picks a real target, `Start` hits it, `Step` runs once a second for what unfolds over time, `IsOver` says when it is dealt with. `Lead` is the crew's time to prepare, and `RoundChance` makes it a rare surprise. An event keeps no state: what it must remember goes in a subclass of `EventPlan`.
- **A larger version** is an event of its own with the same `Family`, which the cap, the gap and the switch in the settings count by.
- **A fault of a larger event** implements only `IStationFault`, so the director never picks it by itself: `PumpSurgeFault`, `CellOverloadFault`. `ElectricalStormEvent.Kinds` lists the storm's, and small events can be faults too.
- **A request:** `IsRequest` is already understood by the wave and the picker, and no event sets it.
- **An event for the station AI** derives from `StationAiEvent`, which finds the core an AI lives in and talks to its `IAiCoreResident`. Never refer to `Systems/StationAi`.
- **Tuning:** play or simulate rounds in shadow mode and read the `DirectorPick`, `DirectorPhase` and `DirectorTension` lines.

## Pitfalls

- **Tests that want picks without consequences must ask for shadow mode.** `EventDirectorSettings.Default` is On. `ScenarioFixture` sets shadow for every scenario; `DirectorRulesTests.Shadow` is the EditMode one.
- **A saved Shadow stays.** A server that saved its settings before the default became On keeps shadow until an admin changes it.
- **`StationReading` must never hold an antagonist or the mode.** Crew are the players on the public manifest (by ckey, not by a name that can change), so nobody can read secrets from what the director does.
- **Events that share a `StationSystem` block each other.** Rats and carp are `Vents` and `Space`: as one system, the frequent rats kept the large school away for good.
- **The main job alone is served when an event starts.** A side job's wait ends when `StationReading` shows it has work (`JobDemand.Step`): patients for the Doctor, hostile creatures for Security.
- **An APC's cell socket is on its `ApcCover`**, not on `AreaRecord.Apc`. An APC breaks at 20 force and can't be repaired, so a blast beside one stays under that, and `StationHull` passes over hull spots where a meteor would break one.
- **The supply line sits near room pressure**, so a tear in it does nothing. `BurstPipeEvent` only bursts a line at least 50 kPa off the room, in practice the waste line.
- **The old pipes are noted in the round's first second, also while the director is off** (`StationSense.NoteOldPipes`). Noted later, pipes players laid would count as old.
- **What must stop on time can't rely on an event's `Step`**, which stands still while the director is paused. A hammered pipe asks for itself whether its pump still runs (`PipeFaults.Hammer`).
- **An error stops the director for the round**, logged once, so that it can't stop the others on its clock. `director status` says so.

## Tests

- EditMode: `Tests/EditMode/Director/` (`DirectorRulesTests`, `DirectorRunTests`, `StationEventListTests`), and the settings in `ServerSettingsTests` and `LobbyViewTests`.
- PlayMode: `StationEventScenarios`, on Firststation: each event finds a target, does its one thing, and is over once repaired. Automated rounds have no station AI, so a stand-in resident is put in the core.

## Depends on / Used by

- Depends on: Rounds, Entities, Roles (manifest), Health, Area, Atmospherics (`PipeFaults`, `AirHazard`), Electricity (`IApcMainBreaker`, `LightFixtureBulb`), Gravity, Npc (`ServerSpawn`, `ServerMigrate`), StructuralDamage, Evacuation, Comms (announcements).
- Used by: IngameConsoleSystem, the lobby, Bootstrap.

## Related docs

- [2026-12_event-director](../2026-12_event-director.md) — the effort, with the starting numbers
- [rounds-lobby](rounds-lobby.md) — Server Settings and the round clock
- [npcs](npcs.md), [electricity](electricity.md), [atmospherics](atmospherics.md), [gravity](gravity.md) — what the events act on
