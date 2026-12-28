> Implements: Documents/design/atmospherics.md §9 (what you see — client visibility)
> Touches systems: atmospherics, rendering, networking-session
> Status: in-progress

**Progress:** Phase 1 shipped. Phase 3 (wire format) merged as #1919. Next: Phase 2 (AOI and late-join bootstrap), then the optional Phase 4.

# Atmospherics Client Visualization Sync

## Goal

Make gas scatter, plasma glow, heat distortion, and fire visuals visible to **pure clients**, not only the host/server process. Simulation stays server-authoritative; clients receive enough grid visualization data to feed the existing GPU renderer.

## Current state (post Phase 1)

| Piece | Server / host | Pure client |
|---|---|---|
| `AtmosSimulation` tick | yes | no |
| `AtmosVisualizationBridge.PublishSnapshot` | yes (after each tick) | no |
| `AtmosGpuUploader` atlas build | yes | no |
| `AtmosDirtyChunkTracker` + `AtmosChunkPatchBuilder` | yes (after each tick) | no |
| `AtmosChunkPatch` `ObserversRpc` | sends dirty chunks | receives dirty chunks |
| `AtmosClientVisualizationBridge` / `AtmosClientAtlas` | n/a | yes (builds atlas from patches) |
| `AtmosCamera` render request | yes | yes (on `PlayerCamera.prefab`) |
| `AtmosRendererFeature` draw | yes (when snapshot present) | yes (once at least one chunk patch has arrived) |

The render path was already client-ready: `AtmosCamera` → `AtmosRenderContext` → `AtmosRendererFeature`. Phase 1 adds the missing **network transport** layer: `AtmosSubSystem` now tracks which 16×16 chunks changed meaningfully each tick (`AtmosDirtyChunkTracker`), builds a small per-chunk payload (`AtmosChunkPatchBuilder`), and broadcasts it to observers (`ObserversRpc`). Pure clients apply patches into their own `AtmosClientAtlas` (via `AtmosClientVisualizationBridge`) and feed the same `AtmosRenderContext.SetSnapshot` path the host already used.

Known Phase-1 limitation: a client that joins after gas state has stabilized only sees chunks that change again after it connects (no AOI or late-join bootstrap yet — see Phase 2).

## Why a quick fix is not enough

- **No sync exists today** — zero RPCs or sync vars on the visualization path.
- **Full-atlas broadcast is too heavy** — `AtmosGpuUploader` can cover the whole loaded map (six textures, power-of-two atlas). A 512×512 station slice is multiple MB per tick at 5 Hz.
- **Uploader bounds all created chunks** — not just active or player-visible cells, which inflates payload if sent naively.

Do **not** block on a generic VFX/particle system. Atmos visuals are simulation-backed grid rendering (design §9), not ephemeral one-shot effects.

## Traffic before Phase 3

The baseline Phases 2 to 4 were planned against, measured on v0.26.3. Phase 3 changed the wire format: a send is now a delta or a compressed chunk, under a byte budget (`MaxPatchBytesPerTick`). See [as built](#phase-3-as-built). Every client still gets every chunk. Numbers come from the server's `ServerNet` / `ClientNet` lines in `LogServer.json`:
`ServerNet.top` names the RPCs, and `ClientNet.out` is the bytes per second each client gets.

- Atmos ticks at 5 Hz (`MatterTick.Seconds`). A chunk goes dirty when **any** of its cells has moved past an `AtmosDirtyChunkTracker` threshold since it last reported (0.5 kPa, 0.5 K, 0.02 fire or composition share, 0.04 flow, any step of the vapour byte).
- **Whole chunk on every send.** A dirty chunk is sent whole: all 256 cells × 13 bytes (`AtmosChunkPatch.WireBytes`, about 3.3 KB). The sender takes up to `MaxPatchesPerTick` = 16 chunks a tick, so the ceiling is about 270 KB/s per client.
- **Every client gets every chunk.** `RpcApplyChunkPatch` is an `ObserversRpc` on the one global `AtmosSubSystem` object, so all clients get all chunks wherever they stand. Server upload is that times the client count.
- **Measured.** A 9-player Firststation round on v0.26.3: `ObserversRpc:AtmosSubSystem#0` was 80% of all server bytes. Per client the median was 27–49 KB/s, the p95 about 160 KB/s and the peak 230 KB/s, which puts peak server upload near 2 MB/s.
  - That is inside the [edge flow](2026-11_atmos-edge-flow.md) Decision 10 per-client budget (300 KB/s).
  - The server's home uplink is the limit that bites first.

## Phases

| Phase | Deliverable | Status |
|---|---|---|
| 0 | Effort doc + system-map gap noted (this doc) | done |
| 1 | Dirty-chunk tracking on server; client bridge applies patches; visuals work in dedicated-server + client | done |
| 2 | Each client gets only the chunks near it, and a chunk's current state when it comes into range (which is also the late-join bootstrap) | planned (partial: host-only skips patch broadcast; dirty scan = active cells only; patch buffer reuse; bandwidth cap and quantized patches shipped in [edge flow](2026-11_atmos-edge-flow.md#phase-3-results)) |
| 3 | Smaller patches: send only the changed cells, and compress full chunks | done (#1919), see [as built](#phase-3-as-built) (host AOI atlas bounds shipped in [2026-07_metastation-scale-perf.md](../archive/architecture/2026-07_metastation-scale-perf.md)) |
| 4 | Optional: trim channels to what clients read; slower sends for far or slow chunks | planned |

**Order: 3, then 2, then 4.** Phase 3 only changes the wire format and keeps the one `ObserversRpc` for everyone, so it ships alone and its gain is easy to measure. Phase 2 changes who receives what. Its "send on entering range" path sends full chunks, which Phase 3 makes cheap.

### Phase 3 — smaller patches (do first)

Goal: same visuals, same recipients, far fewer bytes. Both parts are a wire-format change, so they bump the protocol (`Protocol-Bump: yes`).

1. **Changed cells only.**
   - A patch says whether it is a full chunk or a delta.
   - A delta carries a 256-bit changed-cell mask (32 bytes), followed by only those cells' channel values.
   - Clues:
     - `AtmosDirtyChunkTracker` updates a cell's reported value when it **detects** the move, not when the chunk is sent. Chunks also wait in a queue behind `MaxPatchesPerTick`.
     - So keep a per-chunk changed-cell mask and OR into it at detection, and have the builder read it and clear it when the chunk is consumed.
     - Today the builder reads fresh values from the simulation, and it can keep doing that for the changed cells.
   - **Client:** `AtmosClientAtlas.ApplyChunkPatch` stores whole patches (`_chunks[key] = patch`). A delta merges its cells into the stored chunk.
     - A delta for a chunk the client doesn't have yet starts that chunk with every other cell unknown (`MaskEmpty`).
     - That is no worse than today, where a late joiner has no chunk at all until it changes. The audio map's pitfall still applies: unknown is not vacuum.
   - **Consistency:** this stays correct while one reliable `ObserversRpc` reaches every client: everyone received every earlier patch. Phase 2 must keep that true per client (see there).
2. **Compress full chunks.**
   - Most chunks are uniform: rooms at standard pressure and temperature, vacuum at zero.
   - The serializer already writes each channel as a planar run, so run-length encode each channel (or deflate the whole payload).
   - Full chunks are what Phase 2's range-entry and late-join sends use, so this also pays for Phase 2.
3. **Budget in bytes.** With variable-size patches, `MaxPatchesPerTick` should become a per-tick byte budget, so many small deltas aren't held back by a chunk count meant for 3.3 KB chunks.
4. **Measure before and after.**
   - Optional first step: log patch sizes in a leak + fire scenario, and compute offline what full, delta and RLE would cost, to pick the encoding.
   - After: compare `ClientNet.out` and `ServerNet.top` on a playtest against the baseline above.
   - Tests: extend `AtmosChunkPatchSerializerTests` (round trip of full and delta, and RLE on uniform and noisy chunks), `AtmosDirtyChunkTrackerTests` (mask accumulates while queued, clears on consume) and `AtmosClientAtlasTests` (delta onto a known chunk and onto an unknown one).

#### Phase 3 as built

- **Format** (`AtmosChunkPatchSerializer`): map id, chunk key, a kind byte (whole or delta), for a delta the 256-bit mask (`AtmosChunkPatch.Changed`), then each channel of the carried cells in cell order as PackBits runs (a control byte: up to 128 literals, or one value repeated up to 129 times). A room at rest is about 45 bytes instead of 3.3 KB; pure noise costs 2 bytes a channel more than raw. Flow's x and z go as one 2-byte value, so still air is one run.
- **Changed cells:** `AtmosDirtyChunkTracker` ORs a per-chunk bit mask in its Burst job when a cell reports, and `TakeChangedCells` hands it over and clears it as the chunk is sent. The builder still builds the whole chunk fresh; the mask only says which cells go out.
- **Cells that leave the active list.** The tracker scans only active cells, and a cell that turns Blocked (a door shuts) or Vacuum (a floor taken out to space) drops from that list, so a delta would leave it out and a pure client keep its old gas behind a closed door. `AtmosSimulation.UpdateCell` notes each cell it re-reads, and the tracker reports those too (`TakeReshapedCells`). Found in the #1919 review; `AtmosPatchBroadcasterTests` runs tracker, builder, wire and client atlas over several ticks and checks the client's masks against a whole build.
- **Haze:** two bytes a cell, water vapour and tobacco smoke (smoke since 2026-12-26, which made a whole chunk 14 bytes a cell). The tracker reports any step of the vapour byte, since 0.25 mol of vapour can cross the haze threshold under the 0.5 kPa pressure threshold, and every second step of the smoke byte (0.01 mol each), so a room that fills slowly doesn't send every tick.
- **When a chunk goes whole:** the first time the broadcast sends it, when all 256 cells changed, and again for every chunk after a remote client **starts observing** the atmos object (`AtmosPatchBroadcaster`; observing rather than connecting, since an `ObserversRpc` doesn't reach a client still loading in). So a late joiner gets every cell of each chunk that changes after it arrives, as in Phase 1. Room air's resync sends whole chunks.
- **Fading fire.** The builder decays each cell's visual fire once per patch, which the simulation doesn't see. Sending only changed cells would freeze a dying fire on clients at the value it had when the burn stopped. The builder now lists the fading cells (`FadingCells`), and the sender marks them changed for the next update (`MarkCellsChanged`), so each step of the fade goes out. Below 0.02 the fade snaps to 0 and stops: the tracker's own fire threshold, so a client loses at most what a live fire could already drift by unsent. Decided 2026-12-20 in the #1919 review.
- **Where it lives:** `AtmosPatchBroadcaster` holds the tracker, builder, which chunks went whole and the observing clients; `AtmosSubSystem` lists its remote observers each tick and owns the RPCs. A tick lower than the last (a new session) has every chunk go whole again, as `AtmosSentWind` starts afresh.
- **Budget:** `MaxPatchBytesPerTick` = 16 × `WireBytes` (the old 16-chunk ceiling), counted with `MeasureBytes`; the patch that crosses it still goes. `LastPatchBytes` reports it, and `atmos_budget`'s `[atmos-budget]` traffic is now real bytes.
- **`AtmosSentWind`** applies a delta onto the previous version, so the server still reads the atlas its owner had.
- **Measured offline** (2026-12-20, a throwaway EditMode probe running the tracker, builder and `MeasureBytes` on a sealed 60×30 room, 8 chunks, for 60 s): a plasma fire with a leak went from 97 KB/s mean and 131 KB/s peak per client as whole raw chunks to 5.7 and 14.7 KB/s; a hull breach went from 121 and 131 KB/s to 5.5 and 7.4 KB/s. Not yet measured on a playtest (`ClientNet.out`, `ServerNet.top`) or with `--steps mppm:breach-budget`.

### Phase 2 — send each client the chunks near it

Goal: a client gets dirty chunks only within its area of interest, and an up-to-date chunk whenever one comes into range. That also closes the late-join gap below.

- **Reuse the HashGrid AOI; don't add FishNet observers.**
  - FishNet observer conditions decide visibility per NetworkObject, and atmos is one global object, so a condition on it can't filter chunks.
  - Do the same maths server-side: `HysteresisGridCondition.IsObserved(viewerCell, chunkCell, currentlyObserved)` with `TileObserverConstants.GetHashGridCell(connection.FirstObject.transform.position)`.
  - That is the same 32 m cell and the same show-at-1, keep-at-2 hysteresis the tile objects use, so atmos appears and drops with the tiles. One grid cell is 2×2 atmos chunks.
  - Match the client's render window (`TileAoiVisibility.OverlayChunkPad`) so nothing on screen is left unsent.
- **Send per client.** Replace the `ObserversRpc` with sends to the in-range connections: serialize once, then send to a list of connections (a broadcast or a `TargetRpc` per connection).
- **Track what each client has.**
  - Keep a per-connection set of chunks it is in sync with.
  - When the client's grid cell changes (walking, ghost jump, teleport, respawn) or it joins, queue full patches for chunks newly in range on the existing per-client queue (`_chunkResync`, `SendChunkResync` in `AtmosSubSystem.SystemsView.cs`, built for Room air).
  - Drop chunks that leave the keep radius from the set: a delta never goes to a client that missed earlier changes, and coming back starts with a full chunk.
- **Exceptions:**
  - A client with Room air open in the systems view keeps the whole map (today's resync with every chunk).
  - The host's own client reads the server atlas and needs nothing.
- **Known cost:** after a long ghost jump the new area fills in over a few ticks (about 36 chunks at the cap, around half a second), the same trade-off the tile objects make. Walking stays inside the hysteresis margin.
- **Tests:**
  - EditMode for the range filter and the per-client set: enter, leave, re-enter gets a full chunk, and join gets the in-range chunks.
  - Extend the `observer-sync` multiplayer scenario: a pure client sees an existing settled gas cloud after it joins, and after it ghost-jumps or teleports into a new area.

### Phase 4 — optional trims

- **Channels:** check what `AtmosClientAtlas`, the atmos renderer and client wind prediction (`AtmosSentWind`) actually read. Pressure and temperature may only need one byte each on the client, which would save about 30% of a cell.
- **Rate:** far or slow-changing chunks could go out at about 2 Hz with client-side blending. This trades look for bytes, so do it only if Phases 2–3 aren't enough.

## Out of scope

- Client-side sim replay or prediction
- Full-map texture RPC each tick
- Generic VFX framework (particles, decals unrelated to turf grid)
- Liquid/solid phase rendering (separate future work per design §10)

## Documented design deviation (until Phase 2)

- Pure clients that join **after** gas state has settled won't see already-stable atmos visuals until the next meaningful change ticks a chunk dirty again — there's no late-join bootstrap yet (Phase 2's range-entry send closes it). Newly-changing chunks (fires, breaches, venting) sync immediately.

## Verification

- EditMode: `Assets/Scripts/Tests/EditMode/Atmospherics/Atmos{DirtyChunkTracker,ChunkPatchBuilder,ChunkPatchSerializer,ClientAtlas}Tests.cs`.
- Multiplayer test harness (real headless server + pure-client process, not just EditMode):
  the `observer-sync` smoke scenario (`Testing/multiplayer/scenarios/observer-sync*.txt`, run via
  `./Testing/multiplayer/run_smoketest.sh observer-sync 2`). Client 0 forces a fresh dirty chunk
  with `atmos heat` (headless equivalent of `AtmosDebugController`'s GUI buttons; it also
  changes a held item, health, a door and the area lights), and client 1 asserts its own
  `AtmosRenderContext` snapshot is valid with `observesync atmos assert` — a real regression check
  that a pure client receives and applies chunk patches, not just that the render path compiles.
  Wired into the nightly `multiplayer-smoke-test.yml`. See
  [Multiplayer testing](systems/networking-session-testing.md).

## Related docs

- System map: [atmospherics.md](systems/atmospherics.md)
- Prior effort: [2026-07_atmos-ecs-foundation.md](../archive/architecture/2026-07_atmos-ecs-foundation.md)
- Design (read-only): [atmospherics.md](../design/atmospherics.md) §9
- [rendering.md](systems/rendering.md) — `AtmosRenderContext` / `AtmosRendererFeature`
- [Multiplayer testing](systems/networking-session-testing.md) — headless
  server+client regression coverage (`observer-sync` scenario)
