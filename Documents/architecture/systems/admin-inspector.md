> Code paths: Assets/Scripts/SS3D/Systems/Admin/ (plus Attributes/AdminEditableAttribute.cs, Editor/Bootstrap/AdminInspectorHubRecipe.cs, Systems/IngameConsoleSystem/Commands/InspectCommand.cs)
> Entry points: AdminInspectorSubSystem, InspectorEngine, AdminActionLog, InspectCommand
> Status: partial
> Verified: a1dc82c39 — 2026-12-12

# Admin inspector

## Overview

An Administrator inspects one thing in the world and views and edits its state ([admin-tools.md](../../design/admin-tools.md) §5). Effort: [2026-12_admin-inspector](../2026-12_admin-inspector.md). Phase 1, the server core, is built: sessions, snapshots, edits, the admin log with undo, the Item and Generic kinds, and All fields. The panel (Phase 2) and the Character, Container, Door and Tile kinds (Phases 3–6) come with later PRs. Today it is reached by the `inspect` console command, which prints a snapshot as text.

**Server-described.** The server builds an `InspectSnapshot` for one tab: a header, sections of typed rows, a footer and, on the Log tab, the target's admin log lines. The wire format already carries every row type the later kinds use (toggle, choice, number, text, link, meter, action, search, cell, layer, tag), with icons, tones and the footer, so a client draws any snapshot with one renderer. The **Overview** tab comes from the first `IInspectorKind` in `InspectorKinds.All` that matches. The **All fields** tab comes from `InspectorFieldReader`: it reflects over every component on the target and its children and lists each `SyncVar<T>` (marked synced), each synced collection's count, and each public or `[SerializeField]` field of a simple type (marked server-only). A component shows at most 60 rows, a target 400. Only spawned objects resolve; tile targets are refused until the Tile kind.

**Kinds are found by type.** `InspectorKinds.All` scans the `SS3D.Systems` assembly for public, non-abstract `IInspectorKind`s with a parameterless constructor, and sorts them by `Order`, then by type full name. Today that is Item (500), then Generic (1000), which matches anything spawned.

**Edits name a row key.** An editable row or action carries a stable key (`item.delete`, `f:3:_autoCloseDelay`). `InspectorEngine.TryEdit` rebuilds the target's edit table, finds the key, bounds the value (`InspectEdit.TryTake`: a number is clamped and must be finite, a choice must be in range, text is cut to 128), reads the old value, applies, and logs. A field is editable only with `[AdminEditable(nameof(Setter), Min, Max)]` (`SS3D.Attributes`). The setter is a method on the same type that takes the field's value type and runs the real logic. A setter that is missing or takes the wrong type leaves the field read-only, with a warning. An int field is clamped to ±2,000,000,000 as well, so the default float bounds can't wrap it. `InspectorEngine.Signature` hashes everything drawn (values, footer, options, icons, tones, bounds, header icons), so any change is pushed.

**Delete goes through the owner of the despawn.** Item's Delete is `Item.Delete()`. Generic's Delete (`GenericInspectorKind.Delete`) takes a `PlacedTileObject` off the tile map with `IConstructionService.TryClearTile` at its origin, layer and direction: the cell frees, atmos and the neighbours hear, and its contents and mounts go with it. When the map can't clear it, the delete is refused. Anything else loses its contents first (`ContainerContentsSetup.DeleteAllContents`), then is despawned. Delete is disabled on anything holding an `ISubSystem` (the hub).

**One admin log, with undo.** `AdminActionLog` keeps this round's admin actions, at most 2,000 lines: console commands (`CommandsController` writes through it) and inspector edits and actions. Each also writes the Serilog `AdminAction` line, which is the permanent record. An edit keeps the value it replaced. Undo works as a stack per row: the newest change still in effect is undone first, through the same setter, and the undo is logged as its own line, which can't be undone. There is one shared log, so any admin can undo another admin's change. Most actions (Jump to, Duplicate, Delete) can't be undone; one that returns an undo with its words (`InspectDone`) keeps it on its log line, and undo runs it without needing the row. A row the admin changed carries `UndoId`, the log line its undo reverses. The log clears when a round starts `Preparing`.

**Sessions.** `AdminInspectorSubSystem` (on `NetworkSystemsHub.prefab`) keeps one session per admin connection: target, tab and the last snapshot's hash. Every RPC is `RequireOwnership = false` with `[AuthorityCheck(AuthorityKind.Admin)]`. `CmdOpen`, `CmdSetTab`, `CmdEdit` and `CmdUndo` pass the static gate `Admit(isAdministrator, limiter, clientId, now)`: the role first, so a non-admin never spends budget, then a `RequestLimiter` (`SS3D.Core`) of `MaxRequestsPerSecond` (10) per connection. `CmdClose` only frees the caller's own session, so it isn't limited. The `admin-inspector` clock channel (4 Hz) rebuilds each session's open tab and sends it only when its hash changed. A session ends on close, disconnect, losing the role, or the target despawning (`TargetClosed`, "X is no longer there"). Generic's footer **Jump to** moves the admin's own ghost (`HumanoidGhostController.ServerTeleport`, landing by `GhostJumpRules.Landing`); it is disabled outside a ghost.

## Start here

- `Systems/Admin/Inspector/AdminInspectorSubSystem.cs`: the RPCs (`CmdOpen`, `CmdSetTab`, `CmdEdit`, `CmdUndo`, `CmdClose`), `Admit`, replies (`TargetSnapshot`, `TargetRefused`, `TargetClosed`), the tick, `TryResolve` (climbs a nested object to its root), and the client API (`Open`, `Edit`, `Undo`, events, `Current`)
- `Systems/Admin/Inspector/InspectorEngine.cs`: `Snapshot`, `TryEdit`, `TryUndo`, `Signature`; no network, so tests drive it
- `Systems/Admin/Inspector/InspectTypes.cs`: the wire types (`InspectTarget`, `InspectSnapshot`, `InspectSection`, `InspectRow`, `InspectValue`, `InspectRefusal`, `InspectCatalogs`)
- `Systems/Admin/Inspector/InspectBuilder.cs`: `InspectBuilder`, `InspectSectionBuilder` (one method per row type) and `InspectEdit` (a row's server side)
- `Systems/Admin/Inspector/IInspectorKind.cs`: the kind interface, `InspectSubject`, `InspectorKinds` (discovery and order); kinds `ItemInspectorKind.cs`, `GenericInspectorKind.cs`
- `Systems/Admin/Inspector/InspectorFieldReader.cs`: All fields, `FieldPlan` (per-type reflection cache, `[AdminEditable]` binding)
- `Systems/Admin/Inspector/InspectText.cs`, `InspectRefusedException.cs`: a snapshot as text for the console; a refusal with its reason
- `Systems/Admin/AdminActionLog.cs`: the round's admin log and undo
- `Core/RequestLimiter.cs`: the per-client request budget, shared with the ghost jump
- `Systems/IngameConsoleSystem/Commands/InspectCommand.cs`: `inspect <target|#id> [overview|fields|log]`
- `Editor/Bootstrap/AdminInspectorHubRecipe.cs`: adds the subsystem to the hub

## Extension points

- **A new kind of thing:** a public class implementing `IInspectorKind` with a parameterless constructor and an `Order` below Item's 500. Discovery picks it up; no list needs editing. Build sections with `InspectSectionBuilder`; give each editable row a key `<kind>.<what>` and a setter that calls the domain's real server method. End with `GenericInspectorKind.ObjectSection`.
- **Make a field editable:** `[AdminEditable(nameof(SetX), Min = …, Max = …)]` on it, plus a public `SetX(T)` that applies it properly. Supported value types: bool, int, float, an enum, string. Users today: `AirLockOpener._autoCloseDelay` (0.5–60 s), `BasicPowerConsumer._powerConsumption` (0–1,000 kW). An EditMode test checks every `[AdminEditable]` in the game binds to its setter.
- **A footer button:** add it to `builder.Foot` (the same on every tab); `ToFront()` puts it first. Danger buttons go right.

## Pitfalls

- **Domain code must not reference `Systems/Admin`.** The inspector depends on the domains, never the reverse (`SystemsFolderCycleTests`). A domain exposes setters; the kind in `Systems/Admin/Inspector/` calls them. The console commands depend on Admin, so a kind can't call a command's helper either: move it to its domain.
- **A setter or action that the domain refuses throws `InspectRefusedException`.** `InspectEdit.Write` returns nothing, so a refusal is an exception; the engine answers with its message and logs nothing. Any other exception is logged as a warning and answered "X failed". Better still, hide or disable the row when it can't work.
- **A raw despawn skips the owner.** Despawning a tile object leaves its cell occupied on the map and still blocking air, and despawning a container destroys what it holds as children. Delete through the owner, as `GenericInspectorKind.Delete` does.
- **A kind needs a public parameterless constructor.** Discovery skips anything else without a warning, and the thing falls through to Generic.
- **A field key is `f:<component index>:<field>`.** The index is the component's place in `GetComponentsInChildren`. If the target's components change between the snapshot and the edit, the key may name another component. The edit then fails on a missing field or applies to a field with the same name.
- **`nameof(Setter)` is not a reference.** On IL2CPP with stripping a setter used nowhere else could be removed. Windows builds are Mono with default stripping; a stripped player build would need a `link.xml` entry.
- **Actions run inside the edit RPC.** An action that despawns its target (Delete) ends the session on the next push, with "X is no longer there".

## Tests

- EditMode `AdminInspectorTests`: undo order (stack per row, undo of an undo, actions, an action's own undo), the limiter, `Admit` (a non-admin refused without spending budget), value bounds, `[AdminEditable]` binding (a game type, missing setter, wrong type, unsupported type, every attribute in the game, an int with default bounds not wrapping), field listing and caps, edits through the engine (clamp, enum, stale key, a setter that throws), the signature (values, footer, options), kind order, Generic's rows and its refusal on a real `ISubSystem` holder, the builder's search, cell, layer and tag rows, and the text format.
- PlayMode `AdminInspectorDeleteScenarios.Delete_OnAWall_ClearsItsCell`: Generic's Delete on the test room's dividing wall, through the engine; the cell is free, passes air and atmos fills it (a bare despawn leaves it sealed, which fails the test).
- Not yet: the `mppm:admin-inspector` scenario (a remote non-admin's forged edit refused), which needs the Editor open.

## Depends on / Used by

- **Depends on:** [permissions](permissions.md) (Administrator role), `PlayerSubSystem` (ckey of a connection), [inventory](inventory.md) (items, containers), [tile](tile.md) (the construction service for Delete), [furniture](furniture.md) (the airlock's close delay setter), [electricity](electricity.md) (the power consumer's setter), [entities](entities.md) (the observer's ghost for Jump to), the networking hub and `SimulationClock` ([core-subsystems](core-subsystems.md)), [rounds-lobby](rounds-lobby.md) (round start clears the log)
- **Used by:** [ingame-console](ingame-console.md) (`inspect`, and every admin command's log line)

## Related docs

- Design: [admin-tools.md](../../design/admin-tools.md) §1 (logging), §5 (the inspector)
- Drawing: UI bible, gameplay surface "Admin inspector"
