> Parent map: [rendering.md](rendering.md)
> Code paths: Assets/Scripts/SS3D/Systems/SpaceSky/, Assets/Content/Resources/SpaceSky/, Assets/Content/Resources/Simple Toon/Shaders/StationFlatLighting.hlsl
> Entry points: SpaceSkySubSystem, SpaceSkyRecipe, SpaceExposureBuilder
> Status: partial
> Verified: bd55a20e0 — 2027-01-01

# Rendering: space sky and starlight

## Overview

The round's procedural sky and the light it puts on whatever is open to space ([design §9](../../design/rendering-lighting.md#9-space-and-starlight)). Client only: `SystemsBootstrap` adds `SpaceSkySubSystem` outside `UNITY_SERVER`, and nothing is sent over the network. Every client rolls the same sky from `SpaceSkyRecipe.RoundSeed(ServerSettingsService.ServerStarted, RoundSubSystem.RoundId)`, which both already sync, so a new round (or a new server) gives a new sky with no protocol change.

`SpaceSkyRecipe.Roll(seed, tuning, forcedBody)` is pure and deterministic. It draws from four PCG streams (body, light, nebula, extras), so adding a draw to one stream leaves the others' results alone. It returns a `SpaceSkyLook`: the nebula colours, the galactic band, one body (`SpaceBodyKind`: none, gas giant, star, rocky) with its direction always below the deck, its frame, palette, storm, ring and moon, and the space light's key, fill and ambient colours. `SpaceSkyMaterial.Apply` writes the look into a runtime material on `SS3D/Space Sky` (`Resources/SpaceSky/SpaceSky.shader` + `SpaceSkyNoise.hlsl`), which the subsystem sets as `RenderSettings.skybox` while the Game scene is active. `Game.unity` has no skybox material of its own (the old static cubemap skyboxes were removed), so in edit mode its Scene view shows no sky.

The shader draws per pixel from the view direction: warped fbm nebula and band, four star layers on a cube-face grid (one star per cell at most: three of tinted dots, one of small and big cross sparkles), drawn in SS13's shapes with smooth anti-aliased edges, sized by screen height and upright on screen at any camera yaw, with a share of them flickering on `_Time`, then the body by exact ray-sphere hits (gas giant bands and storm, rocky height zones with a polar cap and glowing cracks, a star's limb and corona, a ring plane with the planet's shadow, a small moon).

**Space light.** `SpaceExposureBuilder.Fill` classifies every tile of the map (bounds from `TileMap.GetAllChunks()` plus a 2-tile margin) into a `SpaceExposureField`: no turf, or a grating plenum (lattice, catwalk) is Open; a floor, window, girder or glass door is Passable; a wall or door that blocks vision is Opaque. `Propagate` spreads exposure from Open tiles through Passable ones (`SpillRange` tiles, `SpillFalloff` per tile); Opaque tiles stay 0 and stop it. The subsystem rebuilds when `TileMap.StructureVersion` changes, at most every 0.3 s, uploads it as an R8 texture and `SpaceLightGlobals` publishes `_SS3DSpaceExposure`, `_SS3DSpaceExposureRect`, the key (`_SS3DSpaceKey`, w = on), fill and ambient. `StationFlatLighting.hlsl`'s `Station_SpaceLight` adds wrapped key and fill plus the ambient, times the exposure, to the station lights after the contrast curve and before rolloff, only where `lightStrength > 0`. So every shader on `Station_ShadeSpecular` gets it, and the unlit preview booth doesn't.

Tuning (star size, brightness and flicker depth, speed and share, body weights, depression range, radii, chances, palettes, light strengths, spill) is `SpaceSkyTuning` on the `SpaceSkySettings` asset (`Assets/Settings/SpaceSkySettings.asset`, **Project Settings › SS3D › Rendering › Space Sky**, preloaded). Editing it re-rolls the sky and rebuilds the field live.

**Hyperspace.** `ShowHyperspace(amount, heading)` blends the sky into a tunnel of streaks running astern, with a flash halfway; `ShuttleDriveView` ([shuttles](shuttles.md)) calls it for a player aboard a shuttle in hyperspace. At 1 the round's sky isn't computed at all. The light on the station stays the round's.

**Cost.** The sky runs on every pixel nothing covers. Filling a 1080p screen it took about 25 ms on an Intel N100 (2026-12-31, v0.28.2), the same with or without a body. While the world is empty (`EmptyWorldRule`: no body, and the round is stopped or no station chunk has arrived) the shader stops at the plain space colour (`SpaceSkyMaterial.SetPlain`), and `PlayerCameraSubSystem.SetWorldEmpty` makes the camera skip ambient occlusion. In a round it still costs its full price per sky pixel.

Not built: a cheaper sky for weak graphics cards in a round; scenes other than Game have no space sky.

## Start here

- `Assets/Scripts/SS3D/Systems/SpaceSky/SpaceSkySubSystem.cs` — the round's seed, roll, skybox swap, exposure rebuilds; `Preview(seed, body)` / `EndPreview()` for the console
- `Assets/Scripts/SS3D/Systems/SpaceSky/SpaceSkyRecipe.cs` — `RoundSeed`, `Roll`, the PCG streams, planetshine and ambient, `Describe`
- `Assets/Scripts/SS3D/Systems/SpaceSky/SpaceSkyTuning.cs` — every tunable value and the palettes; `SpaceSkySettings.cs` holds it as a Coimbra `ScriptableSettings`
- `Assets/Scripts/SS3D/Systems/SpaceSky/SpaceSkyLook.cs` + `SpaceSkyMaterial.cs` — one rolled sky, and how it maps onto shader properties
- `Assets/Scripts/SS3D/Systems/SpaceSky/SpaceExposureField.cs` + `SpaceExposureBuilder.cs` — tile classes and the spill
- `Assets/Scripts/SS3D/Systems/SpaceSky/SpaceLightGlobals.cs` — the shader globals the station reads
- `Assets/Content/Resources/SpaceSky/SpaceSky.shader` + `SpaceSkyNoise.hlsl` — the sky
- `Assets/Content/Resources/Simple Toon/Shaders/StationFlatLighting.hlsl` — `Station_SpaceExposure`, `Station_SpaceLight`
- `Assets/Scripts/SS3D/Systems/IngameConsoleSystem/Commands/SkyCommand.cs` — `sky info | roll | body <none|gas|star|rocky> | seed <n> | round`, a local preview on this client only

## Extension points

- New body kind: add it to `SpaceBodyKind`, give it a weight in `SpaceSkyTuning`, roll its parameters in `SpaceSkyRecipe` from the extras stream, and a draw function in the shader's `_BodyKind` switch. Keep its direction from `PickBody` so the existing kinds keep their seeds' skies.
- Anything that should stop or pass starlight: `SpaceExposureBuilder.BlocksStarlight` (turfs) and the plenum check. A tile object type counts only through its turf or plenum today.
- Shader code inside a body branch must not call `ddx`/`ddy`/`fwidth`: pass `pixelAngle` down and widen edges by it (`SpaceSky_Ring`).

## Pitfalls

- **Starlight reaches one tile in, not two (deviation from design §9):** the settings asset has `SpillRange: 1`, while the code default and /tg/'s range are 2.
- **A scalar inside a `float3` built from a `float2` can fail on Vulkan only:** `float3(u * w, _SkySeed, c)` compiled on D3D11, but HLSLcc's output was rejected for Vulkan, so the sky was missing there. The ring adds the seed as its own vector. Hit 2026-12-15.
- **Stars hashed on a 3D grid of directions draw rings:** looking along an axis (straight down from the station camera) the grid's cells line up into concentric circles of stars. Stars sit on a cube-face grid instead, one jittered star per cell, kept a quarter-cell from the cell edge so none is cut off, with the chance scaled by the face's solid-angle stretch so the corners don't crowd. Hit 2026-12-14.
- **A sparkle must fit its grid cell's margin:** a star is drawn only by its own cell, so one wider than the quarter-cell margin is cut off, first in a cube face's corners where cells are smallest. The big sparkles, ten dots wide, sit on the coarse 7-cell layer for this; check a face corner before raising that layer's cell count or `StarSize`.
- **The asset's `SkyExposure` is 0.1:** it also scales the stars, so their layer brightnesses in the shader sit above 1 on purpose. Raising the exposure toward 1 makes them pass the bloom threshold; lower `StarBrightness` with it.
- **Forcing a body must not skip its draw:** `Roll(seed, tuning, forced)` still runs `PickBody` and then overrides the kind. Skipping the draw shifted the body's direction, so `sky body gas` moved the body to another side than the round's. `ForcingTheBodyKeepsTheRoundsNebulaAndSide` guards it.
- **Off the field counts as open space:** `SpaceExposureField.LightAt` returns 1 outside the field, which is right past the station's edge but wrong in a test field: a one-row test corridor took starlight from the rows above and below it. The tests wall their corridor in.
- **Wall tops take no starlight:** the shader samples the field half a tile out along the surface normal, so a hull wall's outer face reads the space tile beside it and its inner face the room. An upward face samples its own tile, which is Opaque for a wall, so the hull's top stays dark and its outline comes from the side faces.
- **The tuning asset must stay preloaded:** `SpaceSkySettings.Current` falls back to the code defaults when no asset is loaded, with no warning, so a build without it in Player Settings' preloaded assets ignores every value tuned in the asset.
- **`PurpleLeft.png` is the splash screen, not a skybox:** the last texture left in `Assets/Art/Textures/World/Skybox/Purple/` is Player Settings' splash background (`splashScreenBackgroundSourceLandscape`). Deleting it removes the splash background with no error; move or replace it in Player Settings first.
- **`line` is a reserved word in HLSL:** a variable named `line` fails the sky shader's compile with "unexpected token 'line'" far from the cause.

## Tests

- `Assets/Scripts/Tests/EditMode/SpaceSkyTests.cs` — determinism, a seed per round and server, the body always below the deck and the key light above it, every kind comes up with gas giants the most common, forcing a body, a star body lighting from its side, open space and the spill, walls stopping it, windows passing it, only sight-blocking walls and doors blocking.
- Visual: a look-dev round (**SS3D/Testing/Start Station Look-Dev Round**) shows the rolled sky and the light; set `_SS3DSpaceKey` to zero from an eval for an off/on capture, and `EndPreview()` publishes it again. `sky body <kind>` and `sky seed <n>` preview other skies.

## Depends on / Used by

- **Depends on:** [tile](tile.md) (`TileMap`, `StructureVersion`, turf and plenum assets, `BuildChecker.IsGrating`), [rounds-lobby](rounds-lobby.md) (`RoundId`), `ServerSettingsService.ServerStarted`, [rendering](rendering.md) (the station lighting model)
- **Used by:** every shader that lights through `StationFlatLighting.hlsl`; [ingame-console](ingame-console.md) (`sky`)

## Related docs

- Design: [rendering-lighting §9](../../design/rendering-lighting.md#9-space-and-starlight)
