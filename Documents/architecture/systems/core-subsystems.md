> Code paths: Assets/Scripts/SS3D/Core/, Assets/Scripts/SS3D/Systems/Bootstrap/, Assets/Scripts/SS3D/Systems/WorldReadiness/, Assets/Scripts/SS3D/Networking/NetworkSystemsHub.cs
> Entry points: SubSystem, NetworkSubSystem, SubSystems, SystemsBootstrap, WorldReadinessSubSystem, NetworkSystemsHub
> Status: partial
> Verified: 78f1104f3 — 2026-12-21

# Core / SubSystems

## Overview

Base actor/subsystem pattern and runtime service locator. All gameplay domains expose a `*SubSystem` registered via `SubSystems.Get<T>()`. `NetworkSubSystem` extends FishNet `NetworkActor` for networked subsystems.

Process-wide services: `SystemsBootstrap` (DDOL, `AfterSceneLoad`; creates network session, command-line, player settings, scene, input, world readiness, screen effects, ambience/personal audio, automation, vision, server-status publisher, client session (`ClientSessionSubSystem`), structural damage, bug reports (not in batch mode), the airlock proximity service, the floor-decal and area-stripe views, the debug-build-only local-speech and screen-effects debug tools, client main menu, then `ApplicationInitializerSubSystem` last). Systems types do not self-bootstrap with `AfterSceneLoad`; add new process-wide services here so the Test Runner guard covers them. A scene with a `StandaloneSceneMarker` (the [procedural animation viewer](entities.md)) skips the cold start entirely. World/session networked systems: `NetworkSystemsHub` Resources prefab (spawned Online). The hub also owns transient [napalm surface fire](combat-napalm.md), so it survives its shooter and clears on world reset. Boot/Game do not place per-system SubSystem GameObjects ([session-world-lifecycle](../../archive/architecture/2026-07_session-world-lifecycle.md)).

State lifetimes (contributor-scale debt Phase E): everything that outlives a scene declares how long it lives, and `SessionScope` resets it. **Domain** resets run on Play Mode without a domain reload, **Session** resets when a session begins or ends (driven by [networking-session](networking-session.md)), **Round** resets when a round's station unloads ([rounds-lobby](rounds-lobby.md)). A reset that expected nothing (`ResetExpect.Empty`) and found something is a leak: a warning in the editor and dev builds, a failure in the leak tests.

## Start here

- `Assets/Scripts/SS3D/Core/Behaviours/SubSystem.cs` — non-networked subsystem base (bootstrap-owned)
- `Assets/Scripts/SS3D/Core/Behaviours/NetworkSubSystem.cs` — networked subsystem base (hub prefab only)
- `Assets/Scripts/SS3D/Core/Behaviours/PeerGuard.cs` — `RefuseOnClient` / `RefuseOffClient`, the guards of server-only and client-only methods ([networking-session](networking-session.md) Extension points)
- `Assets/Scripts/SS3D/Core/Subsystems.cs` — locator; FindObject fallback skipped while quitting / WaitingForServer, and logs a warning on every hit (removed once none are seen). `WaitForRegistered<T>` / `WhenRegistered<T>` wait for a subsystem to register
- `Assets/Scripts/SS3D/Core/SessionScope.cs` — runs every reset (`BeginSession`, `EndSession`, `EndRound`, Domain on Play Mode), `KeepAcrossScenes` (the one `DontDestroyOnLoad`), `ISessionScoped`, `Clear(collection)`
- `Assets/Scripts/SS3D/Attributes/ScopedStateAttributes.cs` — `[SessionReset]`, `[ProcessScoped(reason)]`, `[SessionScoped]`, `[RoundScoped]`
- `Assets/Scripts/SS3D/Core/SimulationClock.cs` — one clock on FishNet `TimeManager.OnTick` with named fixed-rate channels (`atmos`, `electricity`, `health`, `napalm`, `liquids`, `npc`); `WorldSimSuspension` pauses the channels that opt in
- `Assets/Scripts/SS3D/Core/SceneRegistry.cs` — `SceneRegistry<T>`: components register on enable (or spawn), so gameplay never scans the scene
- `Assets/Scripts/SS3D/Core/BlittableEquality.cs` — allocation-free `IEquatable<T>` for plain-data `[SyncVar]` structs
- `Assets/Scripts/SS3D/Core/WorldReadiness/IWorldReady.cs` + `WorldReadyPhase.cs` — readiness contract
- `Assets/Scripts/SS3D/Systems/WorldReadiness/WorldReadinessSubSystem.cs` — phase coordinator
- `Assets/Scripts/SS3D/Systems/Bootstrap/SystemsBootstrap.cs` — DDOL process-wide services
- `Assets/Scripts/SS3D/Systems/Bootstrap/CodeWarmup.cs` — compiles `SS3D.Systems` and URP's decals on a background thread as a player starts
- `Assets/Scripts/SS3D/Networking/NetworkSystemsHub.cs` + `Assets/Resources/NetworkSystemsHub.prefab` — Online hub
- `Assets/Scripts/SS3D/Editor/Bootstrap/` — tier-B hub append recipes (`AdminInspectorHubRecipe`, `FloorLiquidHubRecipe`)
- `Assets/Scripts/SS3D/Core/Debugging/DebugTools.cs` — named F1 debug-tool registry (usage in [inputs](inputs.md), [ui-shell](ui-shell.md))

## Extension points

- New process-wide SubSystem: add to `SystemsBootstrap.EnsureProcessWideServices`, before `ApplicationInitializerSubSystem`. Types in assemblies `SS3D.Systems` cannot reference (Networking, CommandLine, Launcher) go through `EnsureSubSystemType` by assembly-qualified name.
- New networked domain: append it to the hub prefab with a tier-B recipe (`ConstructionHubRecipe`, `ActionMessageHubRecipe`: `AddComponent`; FishNet 4 lists the behaviour at runtime) — do not edit Game.unity. There is no full hub rebuild: the old one copied settings from Game's system objects, which the Phase 3 strip removed, so it reset every hub component's settings and was deleted (2026-12).
- World sim: implement `IWorldReady`; notify via `WorldReadinessSubSystem` after TileMapLoaded / AreasFlooded — never treat `OnMapCreated` as ready.
- Fixed-rate sim: `SimulationClock.GetOrCreate(name, interval, pausedByWorldSuspension)` and `Subscribe`, never an `Update` accumulator. Every caller of a name must agree on its interval. `SimulationChannel.Step()` fires one counted tick now, paused or not (never during a world suspension): the map editor's admin step ([map-editor-systems-views](map-editor-systems-views.md)) and the F1 atmos step use it, so everything on the channel steps together. Each fire runs inside an `SS3D.Clock.<name>` Profiler marker, which is where to read its per-tick GC; `FireMs` keeps its wall-clock total for release builds (the `Server hitch` line, [logging](logging.md)).
- Finding live instances: register in `SceneRegistry<T>` from `OnEnabled`/`OnDisabled` (or server start/stop when only spawned ones count), never `FindObjectsByType` in gameplay code. Edit mode runs no `OnEnable`, so EditMode tests register by hand.
- Consumers: `IsReady` / `WhenReady` / `WaitUntilAsync` — not `Get` in Update. A `WhenReady` that every cable or tile waits on keeps them in `ReadyListeners`, which lets each go as it calls it (`ElectricitySubSystem`): in a plain event, thousands unsubscribing copied the whole list each time.
- **New static state declares a scope.** A static field, static event or static collection filled at run time carries `[SessionScoped]`, `[RoundScoped]` or `[ProcessScoped("reason")]`, and a private static `[SessionReset(scope, expect)]` method that clears it and returns what it found (`SessionScope.Clear(list)`). A static scratch buffer of scene objects counts too, arrays included: left filled, it keeps a round's objects alive. Its reset returns 0, since what a query left behind is no leak. SS3D0013 and SS3D0015 ([analyzer-gate](analyzer-gate.md)) reject undeclared ones. Something kept for each tile is a `CellMap<T>` ([tile](tile.md)); SS3D0017 rejects a static dictionary keyed by a bare cell. An object (a view, a runner) implements `ISessionScoped` and registers with `SessionScope.Register`. A `[ProcessScoped]` reason is settings, an immutable cache, a log sink or a process service; review checks it.
- **Keep an object across scenes** with `SessionScope.KeepAcrossScenes(gameObject, typeof(Owner))`, never a raw `DontDestroyOnLoad` (an EditMode audit enforces it). The owner declares a lifetime (`[ProcessScoped]`, `ISessionScoped` or a `[SessionReset]` method), or dev builds log an error. A process-wide host that binds to session objects lets go of them in its Session reset (`MainHudSubSystem`, `StoragePanelHost`; `SessionModalWatch` follows the machine UI and map editor for both).
- **A subsystem initializes what its public API reads in `OnAwake`**, before it registers (E-27): a caller that finds it can call it before its `Start`. SS3D0016 flags state assigned in `OnStart` (or a private method it calls) and read by a public member.
- **Per-frame work that is seldom needed sleeps.** `SleepingUpdate.On(gameObject, step)` runs a step each frame until it returns false, and again after `Wake()`; wake it from what changes (a SyncVar's `OnChange`, an event). A component nothing looks up may turn its own `enabled` off instead, but not an interaction target: a disabled one can't be clicked. `StationUpdateBudgetTests` fails for a component with an `Update` that Firststation holds more than 30 of.
- **Waiting for a subsystem:** `await SubSystems.WaitForRegistered<T>(token)` or `SubSystems.WhenRegistered<T>(this, callback)`, never `UniTask.WaitUntil(() => SubSystems.TryGet(…))` (an EditMode audit rejects new polls). Each wait answers once, inside `Register`, so a callback runs before the rest of the registrant's `OnAwake`: read only what it set before registering. The token, the owner's destruction or the session reset cancels it, and one still pending after 30 s warns once per type in dev builds. Registration only: world phases stay on `WorldReadinessSubSystem.WaitUntilAsync`.

## Pitfalls

- **The first time anything happens, the game stutters:** players run on Mono, which compiles each method when it first runs (the Profiler's `Mono.JIT`). `CodeWarmup` does that for `SS3D.Systems` and URP's decals at the start. Left out: our other assemblies, and generic code over our own structs (`Dictionary<TileCoord, …>`), which can't be listed beforehand. Where that matters, play the effect once out of sight at the start (`GibRunner.Start`). The warm-up also runs the static field initializers of the types it compiles, on its own thread: one that asks Unity something main-thread-only (`LayerMask.NameToLayer`) fails in a development player, and the type stays broken there (`EmitterBeam`, found 2026-12-24). In a Profiler capture of something's first time, look at which samples hold `Mono.JIT` before optimizing the code itself.
- **Registration ≠ readiness.** Await `WorldReadyPhase` before round start / sim ticks that need flooded areas.
- **A reset that runs too early reports live objects as leaks.** `Destroy` finishes at the end of the frame, so `EndSession` waits for the session's scene to unload plus one frame, and the server's `EndRound` waits for the 500 ms settle after the unload. A reset hook belongs on those points, not on `sceneUnloaded` or `OnStopClient`.
- **`== null` keeps a destroyed reference.** Unity's null check is true for a destroyed object, so `if (_source == null) return;` in an unsubscribe skips the drop and the process-wide host holds the dead session object forever. Check `ReferenceEquals(_source, null)`; removing a C# handler from a destroyed object is safe. Hit 2026-12-20 (MainHud, StoragePanelHost, ClientSession).
- **A Domain reset runs only in the editor** (Play Mode entry without a domain reload), never in a build. It only clears: subscribing or building state there leaves builds without it. Setup goes in a `[RuntimeInitializeOnLoadMethod(AfterAssembliesLoaded)]` installer that unsubscribes before it subscribes (`PourSlosh`, `BloodSplats.Install`). `DomainResets_OnlyClear` reads each one's IL (and its same-type helpers) and fails on a subscription, a delegate, a fill, a registration or a new Unity object. Hit 2026-12-20 in review: blood splats stopped following removed walls and mops in builds.
- **A Session or Round reset runs when a session begins, too**, so one that clears what lives for the process (an installer's handler, a process-wide service's subscription from its `OnAwake`) leaves every session without it, the first included, and no leak check notices. Declare such state `[ProcessScoped]`. `SessionAndRoundResets_LeaveProcessSetupAlone` matches what each Session and Round reset clears against what installers, static constructors and process-wide services' lifecycle methods set up (services read from `SystemsBootstrap.EnsureProcessWideServices` and `KeepAcrossScenes` calls). Hit 2026-12-20 in review: `PipeFaultSync.PipeRuptured`.
- **Unparenting an object under a `DontDestroyOnLoad` host keeps it in that scene**, as its own root: it outlives the session. Pooled children stay under the pool root (`AudioSubSystem` plays a parentless sound from there). Hit 2026-12-20 (`SFXAudioSource(Clone)` after Leave).
- **A wait made before a session begins is cancelled when it begins:** `BeginSession` runs the Session resets too. Process-wide code that waits across a session start polls instead (`QuickplaySubSystem`) or follows per session (`SessionModalWatch`).
- **Missing Get during Disconnecting / WaitingForServer is silent** — use `TryGet`.
- **Expecting a miss? Use `TryGet` or `GetOrNull<T>()?.`, never `Get<T>()?.`:** `Get` logs an error and scans the scene on a miss. The registry drops destroyed instances, `Unregister` only removes the instance that is registered (a destroyed duplicate can't evict the live one), and quit flag and registry reset with the Domain resets for Play Mode without a domain reload (tech-debt P2.3).
- **Bootstrap order and Test Runner cold start** are silent failures too — see [application](application.md) Pitfalls.
- **Game content prefabs may still host SubSystems** (`PlayerCameraSubSystem`, Radial/Armed interaction overlays, `MapEditorSubSystem`) that register before hub Online — Phase 3 only stripped Boot/Game systems roots. Consumers must `TryGet` / lazy-resolve; relocating those components onto bootstrap/hub is residual cleanup ([session-world-lifecycle](../../archive/architecture/2026-07_session-world-lifecycle.md) post-ship note).
- **A struct `[SyncVar]` set every tick needs `IEquatable<T>`.** FishNet compares old and new with `EqualityComparer<T>.Default`; without it Mono boxes both and reflects over every field, ~1 KB per set. Implement it with `BlittableEquality` (plain-data structs only). Hit 2026-11-11 (`HealthSnapshot`).
- **`GC.GetAllocatedBytesForCurrentThread` always returns 0 in Unity's Mono**, and `GC.GetTotalMemory` deltas don't move for small allocations. Measure per-call GC with a Profiler marker and a capture instead. Hit 2026-11-11.
- **Do not AddComponent NetworkSubSystems at runtime** — edit-time on hub prefab only (FishNet behaviour list).
- Hub despawn on disconnect unregisters via `OnDestroyed` — no extra teardown required.
- **Coimbra `GetChecked` / `EventSystem` Editor GC:** PackageCache `ServiceLocator.GetChecked` interpolates assert strings every call; deep profiles also show `String.Format` paired with every `EventSystem.Invoke`. Prefer caching `IEventService` and `SubSystems` refs on hot loops we own; do not edit PackageCache. Tracked in [TECH_DEBT.md](../TECH_DEBT.md) §2.

## Tests

- EditMode: `PlayModePrerequisiteTests`, `DebugToolsTests`, `SimulationClockTests`, `SceneRegistryTests`, `BlittableEqualityTests`, `SessionScopeTests` (discovery, idempotence, the hook, `DontDestroyOnLoad` and poll audits; Domain resets only clear; Session and Round resets leave process setup alone; scoped members have a reset; a round reset empties every declared buffer of scene objects), `SubSystemsWaitTests`. PlayMode: `GeneralTests/PlayModePrerequisites.cs` (host session reaches lobby through the real bootstrap); `SessionScopeScenarios` (leak checks after Leave and a round restart, see [networking-session-testing](networking-session-testing.md)).

## Depends on / Used by

- **Used by:** every domain SubSystem (`SubSystems.Get<T>()`); bootstrap order is consumed by [application](application.md), [networking-session](networking-session.md) and [scene-management](scene-management.md)

## Related docs

- [2026-07_session-world-lifecycle](../../archive/architecture/2026-07_session-world-lifecycle.md)
- [2026-07_agent-first-composition](../2026-07_agent-first-composition.md)
- [INDEX.md](../INDEX.md)
