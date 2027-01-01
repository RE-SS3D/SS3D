> Implements: Documents/design/rendering-lighting.md
> Touches systems: rendering, electricity
> Status: in-progress

**Progress:** Half-toon fixture color/intensity response and shadow attenuation corrected. Finite palette normal frames and a first fixture/grade candidate applied. Skin/hair/cut and eight floor materials now use the same half-toon response. Softer spots, lower fixture fills and direct-light contact occlusion are checked in the running ministation. 2026-11-17: the owner redirected the gameplay plate to flat albedo × AO (references: "straight unlit + AO + lower contrast"). URP SSAO is replaced by CORTAO, and `STDefault` is now a flat-with-lighting shader tuned by the `StationShading` volume override. Fixtures and grade were retuned 2026-12-03 to 12-15 (`SS3D_GameplayVolumeProfile`), and real-time shadows went off on every tier 2026-12-08. Owner visual acceptance remains open.

# URP lighting look polish (Jul 2026)

Handoff for whoever owns the **visual plate** after Phase 1 systems land on
`feature/urp-lighting-phase1-v2`. Systems work is largely in; matching the MKII /
PR #857 security-bay reference is **not** finished and should not be chased by
blindly copying Built-in numbers.

## Goal

Restore a moodier fixture-driven station look on URP 17 Forward+ that reads like
upstream [PR #857](https://github.com/RE-SS3D/SS3D/pull/857) / [PR #283](https://github.com/RE-SS3D/SS3D/pull/283)
reference screenshots — without breaking dark rooms, emergency cones, or inventory icons.

## What already shipped (keep)

| Piece | Where |
|-------|--------|
| Zero ambient / no main light | `Game.unity`, `SS3D_URPAsset` |
| Flat albedo + Forward+ fixture lighting (replaced half-toon 2026-11-17) | `StationFlatLighting.hlsl` / `StationFlat.hlsl` (`STDefault`) |
| Floor normals (derivative TBN) | `Station_NormalWS` in `StationFlat.hlsl`, floor mats |
| Fixture spot lights (one spot per fixture; PointFills removed 2026-11-18, shadows off 2026-12-08) | `LightTubeFixture` / `LightBulbFixture`, `LightPower` |
| Emergency: dim short-range spot | `LightPower` |
| Gameplay volume + contact occlusion | `SS3D_GameplayVolumeProfile` (incl. `StationShading`), Forward+ renderer — `CortaoAmbientOcclusionFeature`; ST samples `_SS3DOcclusionTexture` |
| Icon preview lights | `RuntimePreviewGenerator` |

## Critical constraint — do not copy Built-in intensities

Half-toon now multiplies albedo by fixture radiance instead of using the legacy
`_AmbientCol` blend, which discarded light color and intensity on opaque palette
materials. Reassess existing intensities before tuning falloff: the old values
were authored against an intensity-insensitive diffuse response. The near-field
limiter applies to distance attenuation before shadow visibility.

PR #857 PointLight `2 / 10` at `z ≈ 0.36` only looked good because
`UnityDeferredLibrary.cginc` applied a **custom near-field falloff** that capped
wall blowout. URP uses stock `distanceAttenuation`.

**Do not** paste 857 prefab intensities/positions onto URP fixtures and expect the
same plate. Either:

1. Eye-tune for URP (preferred short-term), or
2. Tune `StationShading.LightFalloff`: `Station_AdditionalLightAttenuation` in
   `StationFlatLighting.hlsl` already rebuilds the Built-in range-relative falloff.

## Last eye-tuned snapshot worth revisiting

Before the failed “copy 857 literally” pass, a more acceptable mid-room fill was
roughly:

| | Tube Spot | Tube PointFill |
|---|---|---|
| Intensity | ~1.3 | ~1.4–1.8 |
| Range | ~10–12 | ~12 |
| Position | wall, pitched ~30° | `y ≈ 1.9–2.3`, `z ≈ 1.25–2.0` (into room) |

Commit landmarks on this branch:

- `e6a5fc50e` — fill lights + floor normals
- `acb7c731f` / `8928399c4` — grade + deeper fill experiments
- `4c9ba60cd` — emergency short-range spot-only
- `f18e7ef39` — icon preview lighting

Prefer those over the brief 857-literal prefab numbers (wall-hug point + intensity 2).

## Open tuning checklist

- [x] Constant palette UVs retain finite normals (carpet/vendor lighting streaks)
- [x] Half-toon preserves fixture radiance (color and intensity); no double light-color multiplication in specular
- [x] Near-field limiter preserves partial shadow visibility
- [ ] Visually accept the fixtures: one unshadowed spot each; tube intensity 5, range 6.2 m, 132° cone; bulb intensity 3.4, range 6.12 m, 179° cone
- [ ] Spot angle/range without washing walls or leaking far into the next room
- [ ] Visually accept the grade: no tonemapping, contrast −33, faint violet filter, split toning, bloom 1 / threshold 1 / scatter 0.62, emission boost 1.65, vignette 0.122
- [ ] Visually accept contact occlusion: CORTAO, per-tier settings in [rendering-quality-tiers](systems/rendering-quality-tiers.md); gameplay `LightOcclusion` 1
- [ ] Floor specular vs prop `Palette` specular (keep characters `_SpecIntensity: 0`)
- [ ] Give Emergency its reduced set (design §4): today both fixture prefabs are `EmergencyCapable`, so every fixture turns dim red
- [x] Optional: 857-style attenuation curve (`StationShading.LightFalloff`; the gameplay profile now runs 0, URP's own)

## Divergence from design

None in shading or grade: [rendering-lighting.md](../design/rendering-lighting.md) §1, §2 and §8 now describe the flat look, no tonemapping and AO as contact shading. Light still leaks through walls (§5) and Emergency uses every fixture (§4). Keep DepthNormals for Decal Layers regardless of AO state.

**2026-11-17 redirect (owner request):** the gameplay plate moved away from half-toon. `STDefault` was rewritten from scratch as flat albedo with lighting (`StationFlatLighting.hlsl`): albedo × (ambient × CORTAO occlusion + soft fixture light) + emission; the half-toon model is gone from station materials. The `StationShading` override tunes it with Built-in-style range-relative attenuation and lit surfaces near the rolloff plateau, matching the old SS3D overview reference; the gameplay and default values are in [rendering](systems/rendering.md). Fixtures are one spot each, with no fill light. Everything was tuned from live overview screenshots. Tonemapping is off so albedo reads as authored. With `Ambient` at 0 the station is lit only by fixtures again, so unpowered rooms go dark as the design intends; keep Ambient at 0 or tie it to Area lighting states.

## Out of scope for polish pass

- SSRT / blob drop shadows (PR #283)
- Light-budget manager
- Full material migration of every leftover URP Lit surface
