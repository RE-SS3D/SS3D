> Code paths: Assets/Scripts/SS3D/Systems/Vision/, Assets/Scripts/SS3D/Systems/Tile/PlacedObjects/ClientSightTiles.cs, Assets/Scripts/SS3D/Rendering/URP/Vision*, Assets/Content/Resources/Vision/, Assets/Scripts/SS3D/Systems/Tile/Connections/VisionOccluder.cs
> Entry points: VisionSubSystem, VisionRooms, ClientSightTiles, VisionLineOfSight, VisionEntityCuller, VisionRendererFeature, VisionOccluderRecipe
> Status: partial
> Verified: 4cbf796dc - 2026-12-17

# Field of view

## Overview

Client fog of war per [fov.md](../../design/fov.md): what the local living body can see right now; everything else is solid black, nothing remembered. Built by [2026-11_fov-rework](../../archive/architecture/2026-11_fov-rework.md); the camera never goes under 30° (`CameraFollow.MinVerticalAngle`, raised from 10° after the rework, where low views read as a wall of black), and in play it stays at about 52° or more, since the player cannot tilt it ([chat-audio-screens](chat-audio-screens.md)).

- **Sight blockers** are boxes on the `VisionOccluder` physics layer (14), which collides with nothing; only queries use it. Every wall-type tile that blocks sight (steel, reinforced, plated girder; not windows or bare girders) carries a `VisionOccluder`: a centre block and one arm per connected cardinal neighbour, as thick as its mesh at eye height (1.5 m). `TileAdjacencyView` switches the arms when it swaps the mesh. Each leaf of a solid airlock carries a box the size of its mesh, so an opening door reveals the room as it opens; the external airlock's skinned leaf has its box under the `Blocker` that rides the sinking door's bone. Glass airlock skins (`blocksVision` off) carry none, like windows. Furniture, machines and people never block sight (fov.md §2).
- **Cast.** `VisionSubSystem` schedules one batch of 1080 level rays (3 per degree) in `LateUpdate`. The origin takes its horizontal position from `Entity.ViewPoint` and its height from `StationBounds.DeckHeight + VisionOccluder.EyeHeight`. Burst jobs (`VisionCastJobs.cs`) fill and process the batch, which completes at `RenderPipelineManager.beginContextRendering`. It writes `_VisionMap` (R16, per angular bin the distance to the first blocker) and `_VisionTiles` (R8, one texel per tile around the eye, set where a ray hit a blocker). The subsystem publishes the shared CPU and shader constants `_VisionDepthEpsilon` and `_VisionNearBubble`.
- **Rule** (shader `VisionIsVisibleWorld`, CPU `IsVisible`). A point shows when the ray at its angle went at least that far, or when it is inside a wall tile a ray hit and more than 0.08 m above the deck. Walls in view draw whole, and the black starts at their outline (fov.md §3). The floor of a door tile keeps the depth test, so a closed leaf still hides what is behind it.
- **People, items, wall mounts** (fov.md §4): `VisionEntityCuller` shows each whole or hides it whole (`forceRenderingOff`, so no shadow). Bodies and loose items show when the middle or either side across the line of sight is visible; held and worn items follow their holder; wall mounts follow the floor tile they face. Loose items are tested in turns, half of them each frame (`ItemTurns`), so one can show or hide a frame late. Every renderer it tracks carries rendering layer `VisionEntity` (bit 2), and the mask pass shows those pixels, so a shown person is never cut by the edge. Lights they carry are untouched.
- **Render.** `VisionRendererFeature`: an R8 mask at full resolution (`VisionMaskRenderPass`), a separable blur at half resolution, and a composite of colour × min(mask, blur) into a new camera colour target (`VisionCompositeRenderPass`). The edge fades inward only, over 0.5 % of screen height; hidden stays black (fov.md §3). The composite runs at `BeforeRenderingPostProcessing + 1`, before post so bloom from hidden lights can't leak into view. Anything drawn into the scene colour has to come before it: the atmos scatter, glow and distortion passes run at `BeforeRenderingPostProcessing`. Until 2026-12-01 they ran after post, and gas showed through the darkness.
- **State.** `VisionSubSystem.State` is `Off` (no living body: lobby, ghost, server), `Suppressed` (map editor, via `SetSuppressed`) or `Active`. It alone publishes `VisionRenderContext.Enabled`. `IsVisible` answers true unless `Active`. Ghosts: `Entity.HasFieldOfView`.
- **Gameplay** asks `IsVisible` (examine, public action lines) for what is on screen, `IsShown` for whether a whole person or item is drawn (typing dots), or `VisionLineOfSight.HasSight(from, to)` (one linecast on the layer, works without rendering) for the rule itself. No server consumer yet.

## Rooms

**The default** (`VisionSubSystem.Mode`, console `fovmode tiles|rooms|sight`, not saved). Sight from the tiles instead of the occluder boxes; [fov.md](../../design/fov.md) describes this view. The bullets above describe `fovmode sight`, the older cast, kept for comparison.

- **`tiles`** (the default) lights what the eye has a line to; everything else is black. `fovshade 0..1` (default 0) dims the unseen part of your own room instead, still with no people, items or wall mounts in it.
- **`rooms`** lights the whole room you stand in and every room open to it, and what is straight across a window.
- **What blocks** comes from `ClientSightTiles`, the walls and doors spawned on the client: walls and shut solid doors and firelocks are solid; windows, shut glass doors and bare girders are panes; an open solid airlock is a doorway; an open glass one is a glass doorway, which lines pass through and which also shows its room whole near enough; an open firelock is nothing.
- **Line of sight** (`VisionTileSight`): symmetric shadowcasting over the tiles from all the floor you could walk to within `fovwide` tiles of yours (default 2; 0 is your tile alone). Sight can still slip between two walls that only touch at their corners. It changes only when you step to another tile or a tile changes, and is only worked out then.
- **Open doors** (`fovdoor`, tiles, default 6). Looking through one in a line swept a wedge across the next room on every step, so sight stops at them instead, and the whole room behind each one in sight and within range shows, out to ten tiles from it; beyond range, nothing behind it. A shown one stays for 3 tiles more, so pacing at the edge of range doesn't flicker. `fovdoor 0` looks through them in a line.
- **Glass** (windows, glass doors, bare girders) is looked through in a line at any distance, and shows no room whole.
- **Room** (`VisionRooms`): floor spreads from your tile by its four sides, and the walls around it show, corners included. In `rooms` a window is looked through straight across, once (without that limit, space would show every room on the hull that has a window); in `tiles` the room stops at glass. A wall is cut down the middle: each side shows with the floor it faces, so you don't see the far side.
- **Draw** (`VisionHistory`, `VisionHistory.shader`). `VisionField` writes in sight and in your room, four texels a tile, when a tile's state changes. Every frame one pass over the ground around the player averages that over a disc and cuts it at half, at eight texels a tile, so straight edges stay put and corners come out round (`fovround`, radius in tiles, default 0.45; 0 is square), and moves the last frame's picture toward it: what comes into sight lights in 0.2 s and what goes fades in 0.35 s where it is (`fovfade show hide`, seconds), and no edge travels across the floor. The mask pass samples the result. People, items and wall mounts appear at once and stay until the floor has faded.
- **Gameplay.** `IsVisible` answers from the tiles in both, without the rounding or the fade. A body shows when its middle is in sight.
- **Eye in a wall tile.** Hugging a wall puts the body inside its tile; sight and the room start from the floor on that side.

## Start here

- `Systems/Vision/VisionSubSystem.cs` — state, cast scheduling, globals, `IsVisible`, `IsShown`, `IsWithinDepths`, `IsPartOfSeenWall`, `HitTile`
- `Systems/Tile/PlacedObjects/ClientSightTiles.cs` — what each wall and door does to sight, for the tile view
- `Systems/Vision/VisionRooms.cs`, `VisionTileSight.cs` — what is in sight: shadowcasting, rooms behind open doors, walls cut down the middle
- `Systems/Vision/VisionField.cs`, `VisionHistory.cs`, `Content/Resources/Vision/VisionHistory.shader` — the tile view's picture: rounding and fades
- `Systems/Vision/VisionCastJobs.cs` — `VisionRayCommandsJob`, `VisionHitsJob`
- `Systems/Vision/VisionEntityCuller.cs` — whole-or-nothing culling and the rendering-layer stamp
- `Systems/Vision/VisionLineOfSight.cs` — `HasSight`
- `Systems/Tile/Connections/VisionOccluder.cs` — layer, holder and arms; `TileAdjacencyView` drives it
- `Systems/Tile/Editor/VisionOccluderRecipe.cs` — builds occluders; `Drift()` for the audit
- `Systems/Tile/PlacedObjects/ClientWallMounts.cs` — wall mounts and the floor tile each faces
- `Rendering/URP/VisionRendererFeature.cs`, `VisionMaskRenderPass.cs`, `VisionCompositeRenderPass.cs`, `VisionRenderContext.cs`, `VisionRenderingLayers.cs`, `RendererHiding.cs`
- `Content/Resources/Vision/Vision.hlsl`, `VisionMask.shader`, `VisionComposite.shader`

(Script paths are under `Assets/Scripts/SS3D/`, content under `Assets/`.)

## Extension points

- **A new wall or door type:** give its `TileObjectSo` the `Wall` or `Door` generic type and the right `blocksVision`, then run **SS3D → Rendering → Run Content Prefab Recipes**. The recipe sizes arms from the prefab's straight (`i`) `AdvancedConnector` mesh; a prefab whose sight-blocking mesh is on a child lists it in `VisionOccluderRecipe.SightMeshChild`. `VisionOccluderAuditTests` fails until the recipe has run. `AirlockSkinSetup` and `ExternalAirlockSetup` run it after rebuilding their prefabs.
- **Something else that should block sight** (a future shutter): put a solid box on the `VisionOccluder` layer under a `VisionOccluder` child that moves with it. Never move an existing collider onto the layer: speech reads Default, combat cover Default + `Walls`.
- **Another owner of `forceRenderingOff`** on bodies or items: add a `RendererHiding.Reason` and set it through `RendererHiding.Set`, never the property directly. The enum is a `ushort` (eleven of sixteen bits used). Never hide a NetworkObject's renderer with `enabled`: SS3D0009 flags both writes outside their listed owners ([analyzer gate](analyzer-gate.md)).
- **Server line of sight:** `VisionLineOfSight.HasSight` from eye to eye. Moving action messages and examine to the server is a follow-up.
- **Sight has its own occluder set.** Speech (Default) and combat cover (Default + `Walls`) keep their masks; unifying the three is a follow-up grill (deviation from rendering-lighting.md §5, combat.md §3, comms.md §3). Sight stays the most permissive, so what you can't see you can't hit ([fov.md](../../design/fov.md) §8).

## Pitfalls

- **The tile view's work runs on the main thread every frame.** `ClientSightTiles` keeps one flat entry for each tile of every wall and door, and `VisionField.Write` skips tiles out of sight: following every wall object each frame cost 2.3 ms on MetaStation with all 6,277 registered. Measured there on 2026-12-17 (Editor, batchmode): `Vision.Rooms` 0.4–0.5 ms standing still and 1–2 ms on a tile step, `Vision.History` 0.1 ms CPU and about 0.2 ms GPU, against 0.15 ms for the ray cast. The step is over M13's 0.5 ms; Burst jobs for `VisionRooms.Fill` and `VisionField.Write` are the next lever.
- **Raised viewpoints can miss sight blockers.** A body on furniture can lift its viewpoint above the wall or door boxes. Keep the sight rays and visible-wall height threshold relative to the station deck.

- **Raycasts that hit the occluder boxes:** every query using all layers but the ceiling (`StationBounds.WithoutCeiling(~0)`) can hit a `VisionOccluder` box. Each sits inside the Default collider of the same wall or leaf, so from outside the outer collider is hit first, and the hit's parent is the same object; a `RaycastAll` just gets an extra hit. Keep new boxes inside their object's own collider. The solid and glass dual-grid walls break that: their Default collider is now the drawn mesh (about 0.33 m thick), thinner than the old 1 m box, so an occluder box can stand out past it and a ray from outside may meet the box first (still the same wall object; its hit point is not on the drawn face).
- **`GirderStageRecipe.KeepOnly` strips unknown children** of the plated girder; it keeps the `VisionOccluder` holder by name. Another recipe that rebuilds wall prefabs must do the same, or the audit fails.
- **The entity bit must be a named rendering layer under 8.** URP sizes the rendering-layers texture by the number of *named* layers (R8_UInt with three) and masks every renderer's bits with the named ones, so an unnamed bit such as 31 never reaches the texture. Found in the P0 spike.
- **`forceRenderingOff` has several owners:** `ClothesDisplayer` hides body parts under clothes, the culler hides whole people and items, `ItemPlacementApplier` hides stored items, `TileUnderfloorVisibility` hides covered underfloor objects, `FirearmParts` hides a pistol's magazine while a reload has it out, `AnatomyNode` hides a severed limb, `GibRemains` a gibbed body and `HumanoidStyleApplier` a baked hair mesh a style replaces. Setting the property directly from one undoes the others: showing a culled item in sight would lay a locker's medkit out loose (hit in the 2026-11-24 develop merge). All eight go through `RendererHiding`.
- **FishNet shows a whole body again on a host:** on a client-host, FishNet writes `enabled = true` on every renderer it cached for a NetworkObject when the object comes back into the host's view range (`SetRenderersVisible`). A severed arm or a replaced hair mesh hidden with `enabled = false` drew again, so those hides are reasons too (contributor-scale debt D-16, D-18). Blood and soot (`BloodFall`, `GibSpatter`) skip renderers hidden for `RendererHiding.Gone`.
- **Inventory icon previews instantiate item prefabs** that register in `SceneRegistry<Item>`. The culler only touches spawned items (`IsSpawned`); otherwise a preview staged far off-station would be hidden as out of sight and its icon would render empty. Preview dummies never register as entities because registration is in `OnStartClient`.
- **`foreach` over an `IReadOnlyList` in a per-frame loop boxes its enumerator.** The culler's first version did that over three registries and showed a 36 ms GC spike under `Vision.Cull`; it uses index loops.
- **Point sampling, not bilinear:** `_VisionMap` is read with `LOAD` of the bin a pixel's angle falls in, which is what `IsWithinDepths` does. Bilinear interpolation across a depth jump would draw a smear past wall edges and disagree with gameplay. The inward blur hides the 1/3° steps.
- **Ghost and map editor:** a ghost body has no field of view (`Entity.HasFieldOfView`), so `State` is `Off` whatever the map editor does; closing the editor must not bring the mask back for a ghost, and respawning into a living body does. `LobbyLifecyclePilot.Sandbox` checks both.
- **Map uploads on the per-frame path:** no `new Color[]` / `SetPixels`; the jobs write native arrays and `SetPixelData` uploads them (an earlier `Color[]` path was a multi-MB-per-frame GC hotspot).
- **No hole filling:** the old CPU dilate and the shader's neighbour fill are gone; they made CPU and GPU disagree. If angular stripes show on floors, add one fill in the shader only and mirror it in `IsWithinDepths`.
- **Ray hits are a frame old for moving doors:** colliders follow the leaf animation on the physics step (`Physics.autoSyncTransforms` is off), so an opening door reveals the room a fixed step late. Scenarios wait for a `WaitForFixedUpdate`.

## Tests

- EditMode `VisionRoomsTests` — the tile view: rooms, lines of sight, doors, glass, firelocks, the half wall; `VisionFovTests` — `IsWithinDepths`, `HitTile`, `IsPartOfSeenWall`; AssetAudit `VisionOccluderAuditTests` — occluders match tiles and meshes, layer collides with nothing.
- PlayMode `VisionScenarios` (`scenarios:Vision`) - hugging a wall at normal and raised viewpoints, a point behind a wall, an airlock opening, a person half behind a jamb (these pin `fovmode sight`), and in the default tile view an airlock showing the whole room behind it and hiding it again.
- `VisionShots` (explicit, `scenarios:VisionShots`) — doorway, corner and person pictures with the camera's angle set to 30°/45°/80° (less the zoom's drop) with and without the FOV, plus `Vision.*` marker timings standing still and stepping a tile every frame (`Vision.Rooms` is the grid, `Vision.History` the picture pass's CPU side), into `artifacts/ui/vision-shots-<UTC>/`. It needs a windowed Editor: it waits on `WaitForEndOfFrame`, which never fires in batchmode, so `Tools/run_playmode_tests.sh` hangs on the first picture.

## Depends on / Used by

- **Depends on:** [tile](tile.md) (wall/door prefabs, `TileAdjacencyView`, `TileObjectSo.blocksVision`), [entities](entities.md) (`Entity.ViewPoint`, `LocalPlayerObjectChanged`, `HasFieldOfView`), [inventory](inventory.md) (`SceneRegistry<Item>`, `ClothesDisplayer`), [rendering](rendering.md) (URP renderer, Decal feature's rendering-layers prepass)
- **Used by:** [examine](examine.md) (`ExamineOverlaySubSystem` hides targets under the black), [action-messages](action-messages.md) (public lines need sight), [chat-audio-screens](chat-audio-screens.md) (typing dots need sight, `VisionSubSystem.IsShown`), map editor (`MapEditorLighting` → `SetSuppressed`)

## Related docs

- Design: [fov.md](../../design/fov.md)
- Effort (archived): [2026-11_fov-rework.md](../../archive/architecture/2026-11_fov-rework.md)
- Milestone: [mvp1-nuke-ops.md](../../milestones/mvp1-nuke-ops.md) M13
