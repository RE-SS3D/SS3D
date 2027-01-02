> Code paths: Assets/Scripts/SS3D/Systems/PlayerControl/
> Entry points: PlayerSubSystem
> Status: partial
> Verified: e2f86cf20 — 2026-11-05

# Player control

## Overview

Player subsystem — connect/authorize/disconnect flow for `Player` (the persistent
per-ckey identity object, distinct from the `Entity` body it controls), input routing,
round join ordering.

Connect/disconnect lifecycle, server-side:

1. `ServerManager.OnRemoteConnectionState` fires nothing on connect; `SceneManager.OnClientLoadedStartScenes` → `HandleClientLoadedStartScenes` → `ProcessPlayerJoin` spawns a temporary `UnauthorizedPlayer` for the new connection, once that connection is in the Game scene. One that got in before the server had Game waits for `SceneManager.OnClientPresenceChangeEnd` (`HandleClientPresenceChanged`).
2. The client's `UnauthorizedPlayer.Setup()` immediately broadcasts `UserAuthorizationMessage` with its ckey (no real login — see TODO in `ProcessAuthorizePlayer`).
3. `ProcessAuthorizePlayer` rejects a remote login with a blank name (`BanRules.IsBlank`), a new online identity when the configured Server Settings player cap is reached, and a remote login under an Administrator+ name without a matching admin token (`AdminTokens`, see [permissions](permissions.md); the host is never checked). Next is the ban list (`RefuseBanned`, before there is any player object or body). It then finds-or-creates the `_serverPlayers[ckey]` `Player` object, gives the connection ownership of it, adds it to `_onlinePlayers`, **reconnects it to any existing body** via `EntitySubSystem.TryReclaimEntity` if `IsPlayerSpawned(player)` is true (i.e. they disconnected mid-round and are rejoining), then despawns the `UnauthorizedPlayer`.
4. `ServerManager.OnRemoteConnectionState` → `Stopped` → `ProcessPlayerDisconnect` despawns a leftover `UnauthorizedPlayer` (a login that never passed) and calls `RemoveOwnership()` on every other `NetworkObject` the connection owns (the `Player`, and separately the controlled `Entity`/body if one was spawned) and removes the ckey from `_onlinePlayers`. The body itself is **not** despawned here — it's left ownerless in the world until either the owning player reconnects (step 3) or the round ends (`EntitySubSystem.DestroySpawnedPlayers`).

## Start here

- `Assets/Scripts/SS3D/Systems/PlayerControl/PlayerSubSystem.cs` — player subsystem; `ProcessPlayerJoin`/`ProcessAuthorizePlayer`/`ProcessPlayerDisconnect` own the connect/disconnect lifecycle above.
- `Assets/Scripts/SS3D/Systems/PlayerControl/PlayerSubSystem.Bans.cs` — owns the server's `BanList` ([permissions](permissions.md)): loads it at server start, remembers each login's address and turns a banned one away with `DisconnectCode.Banned`. `Systems/Admin/Moderation.cs` is kick, ban and unban, for the console commands
- `Assets/Scripts/SS3D/Systems/PlayerControl/UnauthorizedPlayer.cs` — temporary NOB that broadcasts `UserAuthorizationMessage`
- `Assets/Scripts/SS3D/Systems/PlayerControl/PlayerSubSystem.ClientHealth.cs` and `PlayerSubSystem.ClientHeap.cs` — client telemetry: a remote client sends a `ClientHealthReport` each minute; when `HeapTripwire` trips it sends two `ClientHeapReport`s with a `HeapCensus` (see [logging](logging.md) `ClientHeap`).
- `Assets/Scripts/SS3D/Systems/Entities/EntitySubSystem.cs` — `TryReclaimEntity` re-links a reconnecting player's `Player` to the body they left behind.

## Extension points

- **Diverges from `networking.md`** (design doc landed after this reconnect flow was built — not yet reconciled):
  - §3 ("reconnecting hands control straight back, no prompt") is what `TryReclaimEntity` does — this part matches.
  - §2's diegetic tell (idle animation slackens/stops while disconnected) is **not implemented** — a disconnected body currently looks identical to an idle player-controlled one; nothing currently signals "unpiloted" on the model itself.
  - §5's capacity check is **partially implemented**: `ProcessAuthorizePlayer` rejects a new online ckey when `_onlinePlayers.Count >= RoundSubSystem.PlayerCap`; already-online keys bypass that check. A full-server reason is not sent to the client.
  - The `cryogenics.md` §4 grace-period handoff this doc's §3 window is supposed to expire into does not exist yet (`cryogenics` has no architecture/system map — see INDEX.md coverage table) — so today a reconnect window never actually closes; a body left unclaimed sits ownerless until round end, not until some grace period elapses.
- No real authentication: `ProcessAuthorizePlayer` trusts the client-supplied ckey; only admin names need a token, and a ban catches a name or an address, not a person. Flagged in-code as a TODO, out of scope here.

## Pitfalls

- **Reclaiming a collapsed body must reapply ragdoll authority:** the ownership callback runs without a presentation change. `Ragdoll` reapplies the current collapse/death state and preserves animator startup defaults; see [entities](entities.md).

- **Rejoin shows lobby + HUD:** `TryReclaimEntity` restores ownership without mutating `SpawnedPlayers` / Mind SyncVar. HUD binds via `Mind.player.IsLocalConnection`; lobby used to leave only on `SpawnedPlayersUpdated` with Owner match. Fire `LocalPlayerObjectChanged` from `Entity.OnOwnershipClient` (HUD). `GameScreensController` was deleted with the legacy lobby (Phase F); the UITK lobby polls `EntitySubSystem.IsPlayerSpawned(connection)`, which matches a reclaimed body via `Mind.player.Owner`. Hit 2026-07-26.
- **Rejoin as a ghost stuck in the lobby:** `SpawnedPlayers` reaches a client when it connects, before login, and only ghosts see a ghost (`GhostObserverCondition`), so FishNet read the returning player's own entry as null and kept it. `TryReclaimEntity` sends that entry again once the ghost is theirs. On a client, `SpawnedPlayers` can always hold nulls for ghosts it can't see. Covered by `mppm:observer-reconnect`. Hit 2027-01-01.
- **`OnClientLoadedStartScenes` must gate on `asServer`:** host also fires the client-side (`asServer=false`) callback before `LoadedStartScenes(true)` is set. Spawning there warns and can create a duplicate UnauthorizedPlayer that later fails despawn ("already deinitializing"). Match FishNet `PlayerSpawner`.
- **Host stuck on the main menu, never logged in:** a client that connects while the server is still loading Game (usually the host's own) is told there are no start scenes, so `OnClientLoadedStartScenes` fires with Intro, Launcher or Empty still active. Whatever spawns then lands in that scene and is destroyed when it unloads: the `UnauthorizedPlayer` before its client logs in, or the `Player` after. Nothing throws; at most FishNet warns `ObjectId … could not be found in Server spawned`. Join only once `conn.Scenes` has Game. Moving just the `UnauthorizedPlayer` to a scene that survives still loses the `Player`. Covered by `HostLogin_GameStillLoading_HostPerspective`.
- **Despawn UnauthorizedPlayer carefully:** snapshot `conn.Objects.ToArray()` and skip non-spawned objects before `ServerManager.Despawn` (`IsDeinitializing` is FishNet-internal).

- **Late client SyncDictionary values may be null before the Player NetworkObject spawns.** `ServerPlayers` / `OnlinePlayers`, sync callbacks and lookups filter/skip unresolved values. Preserve these guards; dictionary membership alone does not prove the Player exists (`18d28be1e`, `f1221aaae`, PR henkhooft/SS3D#92).

## Depends on / Used by

- **Depends on:** [entities](entities.md), [inputs](inputs.md), [permissions](permissions.md) (`AdminTokens`, `BanList`), [rounds-lobby](rounds-lobby.md) (`RoundSubSystem.PlayerCap`)
- **Used by:** [interactions-runtime](interactions-runtime.md), [rounds-lobby](rounds-lobby.md)

## Related docs

- Design (read-only): [Documents/design/networking.md](../../design/networking.md) — the connection-lifecycle spec this domain now implements (partially — see Extension points)
- Design (read-only): [Documents/design/main-hud.md](../../design/main-hud.md)
- Coming back after death (a different mechanism from network disconnect): ghosts never return to their old body by defib ([observer.md](../../design/observer.md) §6); the ways back are the respawn setting ([death-cloning-respawn.md](../../design/death-cloning-respawn.md) §6) and, later, the revival paths in its §5
- Regression coverage for the disconnect/reconnect ownership flow: `Testing/multiplayer/scenarios/reconnect{,-client}.txt`, see [Multiplayer testing](networking-session-testing.md)
