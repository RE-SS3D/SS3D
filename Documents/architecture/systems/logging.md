> Code paths: Assets/Scripts/SS3D/Logging/
> Entry points: Log, Logs, LogManager, LogSettings
> Status: shipped
> Verified: 7dda711ee — 2026-12-05

# Logging

## Overview

Serilog-based structured logging with a mandatory sender and a `Logs` category, namespace-level filtering via the `LogSettings` ScriptableObject, Unity console and file sinks, and client-ID enrichment for multiplayer.

## Start here

- `Assets/Scripts/SS3D/Logging/Log.cs` — primary API: `Verbose` / `Debug` / `Information` / `Warning` / `Error` / `Fatal`
- `Assets/Scripts/SS3D/Logging/Logs.cs` — category enum (`Generic`, `Important`, `ServerOnly`, `ClientOnly`, `Physics`, `UI`, `Testing`, …)
- `Assets/Scripts/SS3D/Logging/LogManager.cs` — Serilog pipeline setup, file sink format choice
- `Assets/Scripts/SS3D/Logging/LogSettings/LogSettings.cs` — namespace filters, `UseCompactJsonFormatter`
- `Assets/Scripts/SS3D/Logging/ClientIdEnricher.cs` — multiplayer client ID enrichment
- `Assets/Scripts/SS3D/Logging/SS3DUnityTextFormatter.cs` + `LogColors.cs` — colored Unity console output
- `Assets/Scripts/SS3D/Logging/RuntimeLogHandler.cs` — player builds only: timestamps the player log, writes a repeated exception or error line once a minute and counts the rest, mirrors exceptions into the structured log

## Playtest telemetry

Lines a playtest's server log can be read back from (added after the 2026-12-04/05 playtests):

| Line | Where | What |
|------|-------|------|
| `ServerPerf fps=… frames=… p95Ms=… maxMs=… hitches=… ticks=… tickDeficit=… multiTickFrames=… maxTicksInFrame=… gc0=… heapMb=… clients=…` | `Systems/Rounds/ServerPerf.cs`, once a minute | Server frame times. A server slower than its 30 Hz tick runs the missing ticks back to back (`multiTickFrames`: clients get updates in bursts) and, once frame after frame needs more than ten, drops the rest (`tickDeficit`, [networking-session](networking-session.md)) |
| `ServerNet outBytesPerSec=… inBytesPerSec=… wireOutBytesPerSec=… wireInBytesPerSec=… lossPct=… kinds=… top=… objects=… inTop=… inKinds=… tapCallsPerSec=…` | `Systems/Rounds/ServerNetTraffic.cs`, after each `ServerPerf` line | The server's bandwidth. `out`/`in` are FishNet's bytes, `wire*` LiteNetLib's (headers, acks and resends included; `lossPct` is its lost-packet share). The lists are `name=bytesPerSec`, busiest first, the rest summed as `+N=…`: `kinds` every outbound message kind, `top` the senders (`SyncType:{behaviour}`, `ObserversRpc:{behaviour}#{rpc hash}`, `Broadcast:{message}`, `ObjectSpawn:{prefab}`), `objects` the busiest objects (`{name}#{objectId}`), `inTop`/`inKinds` what clients sent. Counted by FishNet's `TrafficTap` (an SS3D patch). The senders count RPCs and SyncVars times their recipients, and spawns per connection; on a host they include its own client. `tapCallsPerSec` is how many counts the tap took, its own cost at a few hundred ns each |
| `ClientNet {ckey} outBytesPerSec=… wireOutBytesPerSec=… wireInBytesPerSec=… wireOutPacketsPerSec=… lossPct=… rttMs=… kinds=…` | same, one per remote client | That client's share: FishNet bytes sent to it, its LiteNetLib peer's wire bytes both ways, lost packets, transport round trip, and its three biggest message kinds |
| `Server hitch {frameMs} ms {secondsAgo} s ago ({hitches} hitches since the last line, the slowest shown): {three slowest phases}, gc {n}; tick {ms} ms ({slowest channels}), round {id} {state}` | same, player builds, at most one per 5 s | The slowest frame of 100 ms or more since the last line (`HitchLogGate`), with how long before the line it was, to match lag reports. The phases come from `ClientFrameProbe`; ticks run inside `Update.ScriptRunBehaviourUpdate`, so the line adds the time inside FishNet's ticks (`OnPreTick` to `OnPostTick`) and up to three of its parts of 1 ms or more: simulation channels (`ServerTickStages`, from `SimulationChannel.FireMs`) and `other`, the tick time no channel accounts for (incoming messages and RPCs, prediction, body ticks) |
| `ClientHealth {ckey} fps=… p95Ms=… maxMs=… hitches=… rttMs=… exceptions=… gc=… heapMb=… worstPhase=… worstPhaseMs=… worstGc=… inRound=… mainMs=… waitMs=… renderMs=… gpuMs=… worst=…` | `Systems/PlayerControl/PlayerSubSystem.ClientHealth.cs`, once a minute per remote client | Each player's frame rate, round trip, exceptions, garbage collections and managed heap, and the player-loop phase the minute's slowest frame spent longest in (`ClientFrameProbe`), with the collections in that frame. When that frame was a hitch, `worst` is its `Client hitch` breakdown, network-tick time included; empty otherwise. `inRound` is the share of the minute (0–1) the player controlled a body or ghost; filter on 1 to drop lobby time. `mainMs`, `waitMs`, `renderMs` and `gpuMs` are averages per frame (`ClientFrameTimings`), to compare with the frame time, 1000 / `fps`: `gpuMs` near it means the graphics card limits the player, `mainMs` or `renderMs` near it the processor, none of them a frame cap or vsync (unless `gpuMs` is 0, which could also hide the graphics card). `mainMs` leaves out `waitMs`, the main thread's wait to present. `gpuMs` is 0 when the driver does not measure it. The figures need Frame Timing Stats, which `ProjectSettings` has on in every build so release players report them too |
| `ClientSystem {ckey} gpu=… vramMb=… api=… cpu=… cores=… ramMb=… os=… screen=WxH refreshHz=… window=… quality=… vsync=… frameCap=… renderScale=… upscaler=… aa=…` | `Systems/PlayerControl/PlayerSubSystem.ClientHealth.cs`, with a remote client's first `ClientHealth` and again within seconds of any value changing, once it has held for 3 s (`ClientSystemWatch`) | The player's hardware and the display settings the engine runs with (`ClientSystemProbe`), so a frame rate reads against them: `vsync` above 0 caps fps at the refresh rate, `frameCap` -1 is uncapped; `upscaler` is `none` at full render scale |
| `ClientHeap {ckey} stage=… reason=… heapMb=… reservedMb=… nativeMb=… fps=… censusMs=… objects=… truncated=… context=… top=… growth=…` | `Systems/PlayerControl/PlayerSubSystem.ClientHeap.cs`, at most twice a session per remote client | A leak raises no error, so a client counts what it holds when its heap passes 1.5 GB or its floor (the lowest of the last 3 minutes) rose 300 MB over the 3 before (`HeapTripwire`). Stage 1 is the trip, with `top`, the largest holders. Stage 2 comes a minute later, with `growth`, what grew since: that names the leak. The census (`HeapCensus`) adds up every list, dictionary, set, array and event's handlers by `Type.field` on live MonoBehaviours and the statics of SS3D and FishNet, two levels into the plain objects they hold, plus the elements under each UI document and live Unity objects by type. One pass hitches the client for up to a few seconds. The client writes the full text to its own log; a log watcher on the server host can alert on both stages |
| `Client hitch {frameMs} ms {secondsAgo} s ago ({hitches} hitches since the last line, the slowest shown): {three slowest phases}, gc {n}; tick {ms} ms` | same, in the client's own `Player.log`, player builds, at most one per 5 s | The slowest client frame of 100 ms or more since the last line and where it went. `tick` is the time in FishNet's ticks, where incoming messages and spawns run, inside `Update.ScriptRunBehaviourUpdate` |
| `Unhandled {exceptionType} in {site}` | `RuntimeLogHandler` | Every exception (first of its kind per minute), with the throwing method |
| `Chat R{roundId} {chatLine}` | `CommsServerLog.Append` | Every chat line, also in `Comms.txt` with UTC time, round id and ckey; local speech included. Speech and radio name the character itself, whatever ID they present |
| `Death of {character} ({ckey}) at {position}, {openPanels} storage panels open` | `Human.LogDeath` | Every player death |
| `Client report ({reason}) from {ckey} on {version}: {summary}` | `BugReportIntake`, full report in `ServerMeta/client-reports.jsonl` | Player builds send these without F8 (`ClientAutoReports`): the first of each exception per session, a connection lost without leaving, a crash (session marker left behind, with the end of `Player-prev.log`). They wait on disk until the next accepted login; at most 10 per player per hour |
| `Moved {name} back into the station: found at {from} …` | `StationBoundsRescue.LogRescue` | An item or body was above the ceiling or below the deck and was put back: look for the way out. Debug while a round reset or a map load takes the floors away |
| `Server refused … for {ckey}` | `InteractionController.LogRevalidationFailure` | `InteractionRefusalLog`. Adds the player, eye distance and the target's container. Debug for a lone refusal, which a click on a stale view earns rightly; a warning starting `Repeated:` once the same action on the same target is refused three times with no other refusal and at most 10 s between (`RefusalStreaks`): the client and server disagree, look into it. Clicks on an item that no longer exists stay Debug |

A log watcher on the server host can alert on lag from it: a minute that dropped 5% of its ticks, or bunched ticks in 20% of its frames, is a good threshold.

## Extension points

- Call `Log.Information(this, "Template {Value}", Logs.Generic, value)`: sender first, a message template with named holes, an optional `Logs` category, then the values. Use this instead of `Debug.Log`.
- Levels: `LogSettings.DefaultLogLevel` is Debug. Verbose is for lines that repeat per object (container setup, inventory dumps): they are dropped everywhere unless a namespace override turns them on.
- New category: add a value to `Logs`. `LogType.cs` is a legacy duplicate of the first five values and has no users.

## Pitfalls

- **`LogType` is ambiguous inside `SS3D.Logging`:** the legacy `SS3D.Logging.LogType` enum shadows `UnityEngine.LogType`, so implementing `ILogHandler` there needs `UnityEngine.LogType` spelled out: a file-level `using` alias loses to the namespace's own type, and the error reads as a missing interface member.

- **`worstPhase` goes blank or stale after a player-loop rewrite:** `ClientFrameProbe` adds marker systems to the player loop on a remote client's start and strips them on stop. Code that later calls `PlayerLoop.SetPlayerLoop` with a copy taken before the probe installed drops the markers, and the window stops getting frames. Take the current loop, change it, set it back.

- **Harness waits forever on `LogServer.json`:** the multiplayer harness tails compact-JSON logs. Player builds and any `-testscript=` run always write JSON (`LogManager`). In Editor Play Mode the format follows `LogSettings.UseCompactJsonFormatter`, whose C# default is `true` because Unity re-serializes the asset on open and a `false` default silently reverted it.

## Tests

- EditMode `LogTests.cs` (Unity console formatting of dictionaries, structs, lists); the multiplayer harness depends on the JSON sink.

## Depends on / Used by

- **Used by:** all systems; `Testing/multiplayer/` reads the JSON logs.

## Related docs

- [networking-session](networking-session.md) — multiplayer harness
