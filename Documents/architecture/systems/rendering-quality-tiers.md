> Parent map: [rendering.md](rendering.md)
> Code paths: Assets/Scripts/SS3D/Rendering/URP/CortaoAmbientOcclusionFeature.cs, Assets/Settings/URP/, Assets/Content/Resources/CORTAO/
> Status: shipped
> Verified: bf1658b82 — 2027-01-01

# Rendering quality tiers

## Overview

The station look is lit only by wall fixtures (one spot each, about 6.2 m range). CORTAO ambient occlusion is the
cost each quality tier trades, set in `CortaoAmbientOcclusionFeature.QualityLevels` (one renderer is shared by all
tiers, so the feature picks its entry by `QualitySettings` level). Fixture spot shadows are **off on every tier**
since 2026-12-08 (`m_AdditionalLightShadowsSupported: 0` in each URP asset): on Firststation zoomed out they cost
about a quarter of the frame on Vulkan (rendering 6.9 → 4.9 ms on the main thread, 95 → 128 fps, RX 6950 XT
1440p Ultra), and side-by-side shots zoomed in and out showed almost no difference; nobody objected on Discord.
The flag covers every additional light, so flashlights cast no shadows either. Of the fixtures only bulbs still ask
for shadows (16 of 156 on Firststation); tubes stopped on 2026-12-03 (d54ea9c5c). Turning a tier's flag back on
brings back bulb and flashlight shadows only. With no light shadowed, nothing stops a fixture's light at a wall
(see [rendering](rendering.md) Pitfalls). Which lights reach a pixel is not traded.
The renderer is Forward+, so on every tier each pixel is lit by every fixture in range
([Lighting path](#lighting-path-forward)). Every tier also turns the GPU Resident Drawer on
(`m_GPUResidentDrawerMode: 1`, 2026-12-08); it is not a tier trade ([rendering](rendering.md)).

| Tier | AO | Fixture shadows (atlas, per light, filter) | AO cost at 2160p |
|---|---|---|---|
| Low | off: binds white | off (pipeline) | 0 |
| Medium | off since 2027-01-01 ([why](#integrated-graphics-2027-01-01)); was 12 samples, 0.46 ms | off (pipeline); atlas kept at 2048, 256 px, soft Low | 0 |
| High | half resolution, 12 samples, 8 px blur (16 until 2026-12-25) | off (pipeline); atlas kept at 4096, 512 px, soft High | 0.50 ms |
| Ultra | half resolution, 16 samples, 8 px blur (full until 2026-12-25) | off (pipeline); atlas kept at 4096, 512 px, soft High | 0.45 ms |

On every tier an unlit camera (the character preview, the lobby before a round) skips AO, since flat shading reads none
(`StationShadingFeature.IsUnlit`).

A weak graphics card starts on Low at first launch, any other on High (`PlayerDisplayPlan.FirstLaunch`,
[player-settings](../2026-10_player-settings.md) Decision 14).

Low also trades outside its URP asset (owner, 2026-12-23: it may look worse):

- **Render scale 67 %, FSR 1 and FXAA.** Picking Low moves those three settings rows there, and picking another tier moves
  them back, unless the player set them (`PlayerDisplayPlan.DefaultsFor`, `ChangeTier`). A settings file saved on Low before
  this keeps its values. GPU per frame at
  1440p on an RX 6950 XT, with bloom off too: 2.6 → 1.7 ms. At 67 %, FSR 1 with FXAA took 1.71 ms, STP 1.85 and Bilinear
  with FXAA 1.49, but Bilinear is clearly softer.
- **No bloom.** `PlayerDisplayApplier.ApplyBloom` adds a global volume that holds it at zero.
- **Half the fire samples.** `FlameBed.Show` sets `_Sampling` to 4.5 steps per metre, 4 to 24 a ray, against 9 and 6 to 48 on
  the other tiers. Fire's edges are rougher up close.

While a tier's flag is on, fixture spots ask for the **Medium** resolution tier and the **pipeline's** soft-shadow
quality, so each URP asset decides both: `AdditionalLightsShadowResolutionTierMedium` and `SoftShadowQuality`. Each atlas holds 64
slices at that tier's size, so the 23–26 shadowed fixtures in view on classic-ministation keep their resolution.
Before 2026-11-18, High's 2048 atlas held only 16 slices at 512 px, so URP halved every fixture shadow to 256 px
whenever more than 16 were in view (logged as "Reduced additional punctual light shadows resolution by 2").

### Integrated graphics (2027-01-01)

On integrated graphics AO and upscaling are a large part of the frame. Whole-frame GPU ms, Intel N100, Linux Vulkan release
build, 1080p, Firststation arrivals hallway, standing still; repeat runs agree within 0.5 ms:

| Setting | GPU ms |
|---|---|
| Ultra / High, 100 % | 58.6 / 57.5 |
| Medium, 100 %: with AO (until 2027-01-01) / without | 57.5 / 45.2 |
| Low, at 100 % / with its own defaults (67 %, FSR 1, FXAA) | 44 / 30.7 |
| High at 77 %: STP / FSR 1 | 55.8 / 46.5 |
| High at 67 %: STP / FSR 1 / Bilinear | 47.6 / 38.7 / 30.7 |

- **Medium runs no AO.** With it, Medium cost the same as High.
- **A card that starts on Low upscales with FSR 1 by default** (`PlayerDisplayPlan.DefaultsFor`): STP at 77 % gave back
  almost all it saved. Settings files from before version 2 that hold STP at
  100 %, where it never ran, get FSR 1 once, on load (`PlayerDisplayPlan.Migrate`); STP the player picks stays.
- Setting a tier without `PlayerDisplayApplier.ApplyQuality` leaves the URP asset's own STP on at 100 %, about 22 ms here.

### Noise tile and blur (2026-12-23)

CORTAO's per-pixel white noise left blotches the blur could not remove, worst at half resolution. The prepass and main
pass now take their noise from a 4×4 tile (`CortaoNoise.hlsl`), and `CortaoBlur` weighs samples with a trapezoid that
gives each tile position the same total, so the noise cancels on open surfaces. Noise is the RMS change of the AO when
the image shifts under the screen-fixed pattern (primitives test scene, 720p); cost is the whole AO at 2160p, the camera
with AO minus without (RTX 3070, D3D11).

| Tier | Noise before → after | AO cost before → after |
|---|---|---|
| Medium | 0.0204 → 0.0125 | 0.77 → 0.52 ms |
| High | 0.0185 → 0.0115 | 0.88 → 0.59 ms |
| Ultra | 0.0105 → 0.0073 | 3.41 → 2.03 ms |

`CortaoBlur` reads each 8×8 group's texels once into group-shared memory instead of per sample, and it and
`CortaoUpsample` skip their depth and normal reads where nothing nearby is occluded. So the cost now follows how much
of the view has AO in it, and a cluttered room saves less than the test scene. To check a change to either pass, render
old and new back to back: images taken across a script reload differ slightly on their own (cause not found).

### Grain on curved cloth (2026-12-25)

The noise tile cancels on flat surfaces, but a lab coat still showed grain (owner), 7 to 10 times the room's. Three
causes, three fixes:

- **Slope compensation was 8.** A surface seen edge-on (a sleeve's rim) counted up to √8 times its share, so one sample
  darkened a pixel by a big step. It is 1 now, which halves the raw noise; intensity 1.5 puts most of the darkness back.
- **The blur's edge test unbalanced the tile.** On a curved surface it rejects some samples, so the four tile positions
  along a line no longer weigh the same. `CortaoBlur` averages each position on its own, then the four averages. The normal
  test is looser (power 4, was 8) and the plane test tighter (100, was 48), so chest shadow does not smear onto a sleeve.
- **AO darkened every colour alike.** `Station_BouncedOcclusion` fills it back in on pale surfaces, as light bouncing
  between them would. `StationShading.OcclusionBounce` sets how much: 0.4; at 1 the contact shadow under a person vanishes
  on a white floor.

Grain is the RMS change of the lit coat as the picture slides under the pattern (person in a test room, 1080p). Cost is
the AO passes at 2160p (RTX 3070, D3D11), each pass dispatched 20 extra times to time it; the tiers differ by less
than the spread between runs.

| Tier | Grain at 6 m | Grain at 11 m (default zoom) | AO cost |
|---|---|---|---|
| High | 0.0097 → 0.0043 | 0.0155 → 0.0052 | 0.58 → 0.50 ms |
| Ultra | 0.0064 → 0.0040 | 0.0094 → 0.0050 | 2.03 → 0.45 ms |

The tables below predate both changes.

### Measured cost

RTX 3070, D3D11, Editor host on classic-ministation, camera distance 15, vision mask off, SMAA, 29 shadowed
fixture spots. Values are median GPU ms per `ProfilingSampler` marker over ~500 frames (`Recorder.gpuElapsedNanoseconds`).
The 1080p runs had the GPU at about 1.2 GHz; 1440p and 2160p had it at 1.9 GHz (see Pitfalls).
All numbers on this page predate the 2026-11-18 fixture retune (spot range 10–12 m → 6.12 m, PointFills removed)
and were not re-measured. Fewer lights now reach each cluster, so expect the Forward+ light loop to cost less
than shown.

CORTAO at full resolution:

| Pass | 1080p | 1440p | 2160p |
|---|---|---|---|
| Prepass | 0.09 | 0.11 | 0.25 |
| Main pass, 16 / 12 / 8 samples | 0.50 / 0.41 / 0.31 | 0.60 / 0.48 / 0.36 | 1.43 / – / 0.85 |
| CORTAO filter (off in SS3D) | 0.09 | 0.10 | – |
| Bilateral blur, two passes, radius 6 / 3 | 0.55 / 0.34 | 0.64 / 0.38 | 1.47 / 0.90 |
| **Total, 16 samples (Ultra)** | **1.15** | **1.36** | **3.14** |

CORTAO at half resolution (blur radius 3 CORTAO pixels = 6 screen pixels):

| Pass | 1080p | 1440p | 2160p |
|---|---|---|---|
| Prepass | 0.04 | 0.04 | 0.08 |
| Main pass, 16 / 12 / 8 samples | 0.15 / 0.12 / 0.10 | 0.17 / 0.14 / 0.11 | 0.34 / 0.27 / – |
| Bilateral blur, two passes | 0.10 | 0.12 | 0.22 |
| Upsample | 0.12 | 0.15 | 0.30 |
| **Total, 12 samples (Medium)** | **0.38** | **0.45** | **0.87** |
| **Total, 16 samples (High)** | **0.41** | **0.48** | **0.94** |

At 2160p the frame is GPU-bound and the sums show up whole: the camera took 13.5 ms with full-resolution AO,
11.3 ms at half resolution and 10.7 ms with AO off. At 1080p and 1440p the Editor frame is CPU-bound and the camera
total did not move.

Fixture shadows at 1440p on High, measured while they were on (before 2026-12-08):

| Configuration | Shadow casters | Opaque pass | Camera |
|---|---|---|---|
| 2048 atlas, 512 px requested, halved to 256 (old High) | 0.88 | 1.71 | 7.0 |
| 4096 atlas, 512 px (new High) | 0.79–0.94 | 1.77–1.79 | 7.0–7.35 |
| 2048 atlas, soft filter Medium / Low instead of High | 0.97 | 1.46 / 1.26 | – |
| Additional-light shadows off | 0 | 0.67 | 5.3 |

Shadow resolution barely changes the cost (the caster pass is bound by draw calls); the 4096 atlas costs 24 MB
more VRAM (16-bit depth). The soft filter is the per-pixel cost: High → Low saves about 0.45 ms. At 512 px the
character's shadow on a wall reads as head and shoulders; at 256 px it is a blob. Full and half-resolution AO
differ by more than 8/255 in 0.08% of pixels; AO's whole contribution darkens the frame by 0.4/255 on average,
mostly wall bases, vents and panel seams.

### What the field of view hides (2026-12-24)

Pixels the field of view paints black are not shaded and get no AO rays ([fov](fov.md)). Whole-frame GPU ms, Firststation,
Linux Vulkan release build on an RX 6950 XT, the skipping turned off and on every half second within one run:

| Place | Black | Low 1080p | High 1080p | High 2160p |
|---|---|---|---|---|
| Science test chamber | 67 % | 1.51 → 1.02 | 1.87 → 1.27 | 3.71 → 2.43 |
| Command hallway | 50 % | 1.54 → 1.24 | 1.92 → 1.55 | 3.68 → 2.76 |
| Engineering | 32 % | 1.68 → 1.45 | 2.09 → 1.80 | 3.85 → 3.16 |
| Engine room | 16 % | 1.27 → 1.20 | 1.68 → 1.59 | 3.40 → 3.10 |

The 1080p runs had the GPU at about 0.8–1.1 GHz, 2160p at 2.3 GHz. The CPU sets the frame rate on that machine at 1080p,
so its frame time did not move there.

### Lighting path: Forward+

`SS3D_ForwardPlusRenderer` is Forward+ (`m_RenderingMode: 2`). On
2026-11-18 the station flat-lighting rewrite switched it to Forward (0) by accident. While it ran
Forward, two faults showed up, and Forward+ was restored the same day. Forward shades each mesh with at most
`m_AdditionalLightsPerObjectLimit` lights, picked by
intensity and distance at the mesh, not by which side of the mesh they light. At the time every fixture was two
lights (shadowed spot, 10–12 m range, plus a 12 m PointFill), so on classic-ministation 13–27 lights reached each
1 m tile and 1046 of the 1189 renderers in view were reached by more than 8. The two faults:

- **Black walls on Low and Medium.** At limits of 2 and 4, a wall often kept only the fixture behind it. Ambient
  is 0, and that fixture adds nothing to the wall's front face: its spot points away, and wrapped diffuse is zero
  for light from straight behind. Across three camera headings, 4.6–7.4% of the frame on Low and 0.9–1.3% on
  Medium was black.
- **Seams on every tier.** Neighbouring wall meshes kept different sets of 8, so lighting jumped at mesh edges. A
  character's shadow was cut off at a wall seam, or was 23/255 on one mesh and 41/255 on the next. Panels in
  fixture-dense rooms also showed brightness steps.

Forward+ has no per-object limit: each pixel loops over every light whose range reaches its screen cluster, which
in the measured setup was most of the 52. `SteelWreckage.shader` needed `_CLUSTER_LIGHT_LOOP` and `LIGHT_LOOP_BEGIN` to keep its
fixture light. Decals (DBuffer + Decal Layers), CORTAO, the vision mask and the selection pick pass behave the
same as on Forward. The per-object limits are 8 on every asset, so a switch back to Forward would not bring back
the black walls.

The cost is the light loop. Most lights in a cluster miss any given pixel: outside the spot cone, past the range
window, or behind the surface. `Station_AdditionalLightRadiance` tests those cases before calling
`GetAdditionalLight`, which samples and filters the shadow map. GPU ms for the opaque / transparent passes, with
the Game view at 7680×4320 so the GPU is the bottleneck (1.71–1.91 GHz):

| Tier | Forward, limits 2/4/8/8 (before) | Forward, 8 per object | Forward+, no early-out | Forward+ (shipped) |
|---|---|---|---|---|
| Low | 1.22 / 0.07 | 4.30 / 0.26 | 10.36 / 0.85 | 8.86 / 0.67 |
| Medium | 3.46 / 0.27 | 7.14 / 0.52 | 17.21 / 1.19 | 13.12 / 0.87 |
| High | 12.0 / 0.89 | 12.38 / 0.81 | 20.04 / 1.45 | 14.01 / 0.93 |
| Ultra | 11.3 / 0.90 | – | – | 15.34 / 0.98 |

The first column comes from an earlier round with the same setup (High agrees within 4%), and the other columns
come from one round. Both passes scale mostly with pixel count, so at 1440p (a ninth of the pixels) expect roughly
a ninth of these figures. Against the old Forward setup, that is about +0.2 ms on High, +0.45 ms on Ultra,
+1.1 ms on Medium and +0.85 ms on Low on an RTX 3070. Without the early-out, Forward+ on High cost 1.6× the old Forward
pass; with it, 1.13×. The early-out also cuts Forward's own cost on High to 8.75. Forward+ saves 0.4–0.6 ms of
CPU in the opaque pass.

The look changes on every tier, because each surface now receives every fixture that reaches it. At High the
overview frame is 2.9/255 brighter on average and 14% of pixels move by more than 8/255. Character shadows are
lighter where several spots overlap, since the spots that the cap dropped now fill them. To restore darker
shadows, retune `StationShading`.

## Start here

- `Assets/Scripts/SS3D/Rendering/URP/CortaoAmbientOcclusionFeature.cs` — `QualityLevelSettings`, `DefaultQualityLevels()`, `ResolveLevel()`; the half-resolution path is `inputScale` in `RecordRenderGraph`
- `Assets/Content/Resources/CORTAO/CortaoCommon.hlsl` — `_CortaoInputScale`: CORTAO pixel p reads screen pixel 2p at half resolution
- `Assets/Content/Resources/CORTAO/CortaoNoise.hlsl` — the 4×4 noise tile; its period and the `CortaoBlur` weights belong together
- `Assets/Content/Resources/CORTAO/CortaoUpsample.compute` — joint bilateral upsample (plane-distance and normal weights, as `CortaoBlur`)
- `Assets/Settings/URP/SS3D_URPAsset_<Tier>.asset` — atlas size, tier pixel sizes, soft-shadow quality
- `Assets/Settings/URP/SS3D_ForwardPlusRenderer.asset` — `m_RenderingMode: 2` (Forward+), shared by every tier
- `Assets/Content/Resources/Simple Toon/Shaders/StationFlatLighting.hlsl` — `Station_AdditionalLightRadiance`: skips lights that miss the pixel before the shadow lookup
- `Assets/Content/WorldObjects/Structures/WallMounts/Lights/LightTubeFixture.prefab`, `LightBulbFixture.prefab` — `SpotLight` uses resolution tier Medium and the pipeline's soft-shadow quality

## Extension points

- New quality level: add the `QualitySettings` level, its URP asset, and a `_qualityLevels` entry on `SS3D_ForwardPlusRenderer` at the same index with `Level` set to the level's name.
- To re-measure: host a round, then accumulate `Recorder.Get("CORTAO Main Pass")` etc. per frame from `script eval`; compare per-pass sums at 2160p or with GPU clocks logged. To keep a light pass GPU-bound, enlarge the Game view (`PlayModeWindow.SetCustomRenderingResolution`) rather than raising render scale (Pitfalls).
- A custom shader must not `UsePass` URP's: `SteelWreckage` did, and was unsupported (magenta) in the v0.24 player build (`GpuResidentDrawerTests.ResourcesShaders_BorrowNoPassFromUrp`).
- A custom lit shader must compile `#pragma multi_compile _ _CLUSTER_LIGHT_LOOP` and walk lights with `LIGHT_LOOP_BEGIN` / `LIGHT_LOOP_END`, with `inputData.positionWS` and `inputData.normalizedScreenSpaceUV` set (see `SteelWreckage.shader`). A shader that only loops to `GetAdditionalLightsCount()` gets no additional lights on Forward+, because that count is 0 there.

## Pitfalls

- **Per-tier AO is matched by `QualitySettings` index:** the `Level` label is not used at runtime. Adding, removing or reordering a quality level silently gives another tier's AO. `CortaoQualityLevelTests` fails when the labels stop matching `QualitySettings.names`.
- **Editor GPU timings move with load:** an Editor round is CPU/submission-bound. Removing a GPU pass lengthens `DrawOpaqueObjects` by the same time instead of shortening the camera, and the driver drops the clock when the GPU idles (RTX 3070: about 1.2 GHz at 1080p, 1.9 GHz at 2160p; switching quality level alone moved it between 0.5 and 1.9 GHz). Per-pass ms scale with the clock, so compare runs at the same clock (`nvidia-smi --query-gpu=pstate,clocks.gr`) or at 2160p. Hit 2026-11-18.
- **GPU pass timings go quiet with no error:** three setups return stale or missing GPU samples. (1) With the Game view tab behind the Scene view, the game camera renders only now and then, and the opaque samples you read are the Scene view's; focus the Game view first. (2) With the GPU at 100 % (7680×4320 on a close-up, about 25 fps), a `ProfilerRecorder` with `GpuRecorder` got 2–4 samples in 12 s, and `Recorder.gpuElapsedNanoseconds` repeated one value for hundreds of frames; 3840×2160 at about 75 % load gave one sample per frame. (3) Recorders created, reset or read inside `RenderPipelineManager` callbacks collected nothing or one frozen value. What works: create the `ProfilerRecorder`s from one `script eval`, let the round run, `CopyTo` from the next eval, and alternate A/B phases with a control pass such as `CORTAO Main Pass` (the floor tile A/B, 2026-11-18). Hit 2026-11-18.
- **Render scale other than 1 drops whole frames while the selection pick runs:** `SelectionPickRendererFeature` binds the render-scaled scene depth together with its screen-sized pick target. RenderGraph rejects the pass ("Mismatch in fragment dimensions") and the camera renders nothing that frame, so profiler recorders see no samples. Players who set render scale hit the same error. For profiling, enlarge the Game view instead. Hit 2026-11-18.
- **Forward+ cost is shadow filtering on lights that miss the pixel:** fixture ranges are long (6.12 m; 10–12 m when this was measured), so a cluster holds many of the station's lights. `GetAdditionalLight` samples and filters each one's shadow map even when the pixel is outside its cone or behind the surface. Test attenuation × wrapped diffuse first, as `Station_AdditionalLightRadiance` does. That cut High's opaque pass from 20.0 to 14.0 ms at 7680×4320. Hit 2026-11-18.
- **Shadows from people only still cost the frame:** turning casting off on everything except people (walls, floors, doors, furniture, items on the floor) and shadowing tubes, bulbs and flashlights gave 61–97 fps zoomed out on Firststation against 127–131 with shadows off (Vulkan, Ultra, 2026-12-08), with no other caster left at runtime. The cost was most likely per-light shadow culling, which every visible light with shadows on pays over the whole scene, rather than drawing shadow maps; switching shadows on only for lights with a person in range gave 104–114 fps. URP's custom shadow layers (per-light rendering-layer filter) don't help: URP decides a light needs a shadow map before that filter applies. From the default camera the player's shadow was hardly visible. Before retrying shadows, plan to limit which lights have shadows on, not which renderers cast.
- **Atlas overflow halves every fixture shadow:** URP's `AdditionalLightsShadowCasterPass` scales all additional-light shadow slices down by 2 until the requests fit, so resolution follows how many shadowed lights are in view. Keep atlas ≥ 8 × the tier's pixel size per side (64 slices) on every asset that has additional-light shadows.

## Tests

- EditMode `CortaoQualityLevelTests`: renderer entries match `QualitySettings.names`; `ResolveLevel` clamps and falls back to full quality.
- EditMode `AdditionalLightShadowTierTests`: no quality tier turns additional-light shadows on.
- EditMode `GpuResidentDrawerTests`: every tier turns the GPU Resident Drawer on, BRG variants are kept, and each station shader pass includes `DOTS.hlsl`.
- EditMode `ForwardPlusLightingTests`: the renderer is Forward+, and every project shader that compiles `_ADDITIONAL_LIGHTS` also compiles `_CLUSTER_LIGHT_LOOP`.
- Visual: no automated image check. Compare `capture game_view --source camera` shots at a fixed resolution within one round; a new round spawns the player a few centimetres off, so pixel diffs across rounds show every edge.

## Depends on / Used by

- **Depends on:** [player-settings](../2026-10_player-settings.md) (the player's Quality setting picks the `QualitySettings` level)

## Related docs

- Parent: [rendering](rendering.md)
- Design: [rendering-lighting §8](../../design/rendering-lighting.md#8-post-processing-stack) (AO is contact shading, and the first thing the lower tiers give up)
