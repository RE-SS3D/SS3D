#ifndef SS3D_ATMOS_COMMON_INCLUDED
#define SS3D_ATMOS_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Assets/Content/Resources/Simple Toon/Shaders/TileChart.hlsl"

TEXTURE2D(_AtmosPressure);
SAMPLER(sampler_AtmosPressure);
TEXTURE2D(_AtmosTemperature);
SAMPLER(sampler_AtmosTemperature);
TEXTURE2D(_AtmosComposition);
SAMPLER(sampler_AtmosComposition);
TEXTURE2D(_AtmosFire);
SAMPLER(sampler_AtmosFire);
TEXTURE2D(_AtmosFlow);
SAMPLER(sampler_AtmosFlow);
TEXTURE2D(_AtmosMask);
SAMPLER(sampler_AtmosMask);
TEXTURE2D(_AtmosHaze);
SAMPLER(sampler_AtmosHaze);
// AtmosScatter.shader's map of the light on the floor: brightness, and how much of each texel is floor.
TEXTURE2D_X(_AtmosFloorLight);

float4 _AtmosAtlasBounds;
float _AtmosVolumeHeight;
float _AtmosReferencePressure;
float _AtmosFogPressureScale;
float _AtmosScatterStrength;
float4 _AtmosScatterColor;
int _AtmosSlabSteps;
int _AtmosDebugView;
float4x4 _AtmosInvViewProj;
float _AtmosGlowStrength;
float _AtmosIgnitionTemperature;
float _AtmosDistortionStrength;
float _AtmosDistortionNoiseScale;
float _AtmosDistortionNoiseSpeed;
float _AtmosTurbulenceStrength;
float _AtmosFlowNoiseScale;
float _AtmosFlowSpeed;
// Packed flow times this saturates at the wind the visuals were tuned for (AtmosCellVisualEncoding.VisualFlowGain).
float _AtmosFlowVisualGain;
float4 _AtmosFireCoreColor;
float _AtmosFlickerAmount;
float _AtmosFlickerSpeed;
float _AtmosFireHeightBoost;
float _AtmosFireRiseStrength;
float _AtmosFireDistortionBoost;
float _AtmosCeilingHeight;
float _AtmosEdgeWarp;
float _AtmosEdgeWarpScale;
float _AtmosScatterAmountStart;
float _AtmosScatterAmountFull;
float _AtmosHotSmokeGlow;
float _AtmosGlowMax;
// Tobacco smoke: moles in a tile from which it shows, moles at full, thickness at full, how unevenly it hangs.
float4 _AtmosTobacco;
float4 _AtmosTobaccoColor;

#define ATMOS_COMPOSITION_GAS_CHANNELS 4
float4 _AtmosGasScatter[ATMOS_COMPOSITION_GAS_CHANNELS];
float4 _AtmosGasEmission[ATMOS_COMPOSITION_GAS_CHANNELS];
float4 _AtmosGasMisc[ATMOS_COMPOSITION_GAS_CHANNELS];

float2 AtmosWorldToAtlasUV(float2 worldXZ)
{
    float2 local = worldXZ - _AtmosAtlasBounds.xy;
    return (local + 0.5) / max(_AtmosAtlasBounds.zw, float2(1.0, 1.0));
}

bool AtmosIsAtlasUVValid(float2 atlasUV)
{
    return all(atlasUV >= 0.0) && all(atlasUV <= 1.0);
}

int AtmosSampleMask(float2 worldXZ)
{
    // Mask is categorical data (empty/simulated/vacuum/blocked), so sample it
    // from a snapped tile center instead of continuous world coordinates.
    // This avoids per-frame camera jitter (TAA) causing edge pixels to flicker
    // between neighboring mask classes.
    float2 local = worldXZ - _AtmosAtlasBounds.xy;
    int2 tile = int2(round(local));
    int2 atlasSize = int2(max(_AtmosAtlasBounds.zw, float2(1.0, 1.0)));
    if (tile.x < 0 || tile.y < 0 || tile.x >= atlasSize.x || tile.y >= atlasSize.y)
        return 0;

    float2 atlasUV = (float2(tile) + 0.5) / float2(atlasSize);
    float encoded = SAMPLE_TEXTURE2D_LOD(_AtmosMask, sampler_AtmosMask, atlasUV, 0).r;
    return (int)round(encoded * 255.0);
}

float AtmosSamplePressure(float2 worldXZ)
{
    float2 atlasUV = AtmosWorldToAtlasUV(worldXZ);
    if (!AtmosIsAtlasUVValid(atlasUV))
        return 0.0;

    return SAMPLE_TEXTURE2D_LOD(_AtmosPressure, sampler_AtmosPressure, atlasUV, 0).r;
}

float AtmosSampleTemperature(float2 worldXZ)
{
    float2 atlasUV = AtmosWorldToAtlasUV(worldXZ);
    if (!AtmosIsAtlasUVValid(atlasUV))
        return 0.0;

    return SAMPLE_TEXTURE2D_LOD(_AtmosTemperature, sampler_AtmosTemperature, atlasUV, 0).r;
}

float AtmosSampleFire(float2 worldXZ)
{
    float2 atlasUV = AtmosWorldToAtlasUV(worldXZ);
    if (!AtmosIsAtlasUVValid(atlasUV))
        return 0.0;

    return SAMPLE_TEXTURE2D_LOD(_AtmosFire, sampler_AtmosFire, atlasUV, 0).r;
}

float4 AtmosSampleComposition(float2 worldXZ)
{
    float2 atlasUV = AtmosWorldToAtlasUV(worldXZ);
    if (!AtmosIsAtlasUVValid(atlasUV))
        return 0.0;

    return SAMPLE_TEXTURE2D_LOD(_AtmosComposition, sampler_AtmosComposition, atlasUV, 0);
}

// Moles of water vapour (2026-12_matter-model.md Decision 74) and of tobacco smoke (smoking.md, section 6a): a byte each, in steps
// of 0.1 and 0.01 mol (AtmosCellVisualEncoding).
float2 AtmosSampleHaze(float2 worldXZ)
{
    float2 atlasUV = AtmosWorldToAtlasUV(worldXZ);
    if (!AtmosIsAtlasUVValid(atlasUV))
        return 0.0;

    return SAMPLE_TEXTURE2D_LOD(_AtmosHaze, sampler_AtmosHaze, atlasUV, 0).rg * float2(25.5, 2.55);
}

// Vapour shows as a pale haze from a quarter mole in a tile (/tg/'s steam), full at five.
#define ATMOS_VAPOUR_HAZE_MOLES 0.25
#define ATMOS_VAPOUR_FULL_MOLES 5.0
#define ATMOS_VAPOUR_STRENGTH 0.6
static const float3 AtmosVapourColor = float3(0.69, 0.77, 0.87);

float AtmosDistortionHash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float AtmosDistortionNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = AtmosDistortionHash(i);
    float b = AtmosDistortionHash(i + float2(1.0, 0.0));
    float c = AtmosDistortionHash(i + float2(0.0, 1.0));
    float d = AtmosDistortionHash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// Slow wobble of the atlas lookup position. The sim is one value per tile, so the gas edge (wall, machine, vacuum)
// follows tile outlines; nudging where each march sample reads the atlas turns those straight runs and stair steps
// into a wavering edge. Only atlas reads move: depth occlusion still uses the true sample position.
float2 AtmosWarpXZ(float2 worldXZ)
{
    if (_AtmosEdgeWarp <= 0.0)
        return worldXZ;

    float2 p = worldXZ * _AtmosEdgeWarpScale + _Time.y * 0.07;
    float2 n = float2(AtmosDistortionNoise(p), AtmosDistortionNoise(p + float2(31.7, 11.3)));
    return worldXZ + (n * 2.0 - 1.0) * _AtmosEdgeWarp;
}

float2 AtmosSampleFlow(float2 worldXZ)
{
    float2 atlasUV = AtmosWorldToAtlasUV(worldXZ);
    if (!AtmosIsAtlasUVValid(atlasUV))
        return 0.0;

    // Flow atlas stores direction in 0..1; unpack to -1..1, then to visual strength (full at knockdown wind).
    float2 packed = SAMPLE_TEXTURE2D_LOD(_AtmosFlow, sampler_AtmosFlow, atlasUV, 0).rg;
    float2 flow = (packed * 2.0 - 1.0) * _AtmosFlowVisualGain;
    float strength = length(flow);
    return strength > 1.0 ? flow / strength : flow;
}

// Scroll noise with the wind. Two half-cycle-offset layers restart in turn, so a changing flow never
// shifts accumulated scroll: multiplying flow by _Time.y directly would jump the noise on every tick.
float AtmosFlowModulation(float2 worldXZ, float fire)
{
    if (_AtmosTurbulenceStrength <= 0.0)
        return 1.0;

    float2 flow = AtmosSampleFlow(worldXZ);
    float flowMag = length(flow);
    if (flowMag <= 0.001 && fire <= 0.001)
        return 1.0;

    float2 drift = (flow + float2(0.0, fire * _AtmosFireRiseStrength)) * _AtmosFlowSpeed;
    float2 noiseCoord = worldXZ * _AtmosFlowNoiseScale;
    float phaseA = frac(_Time.y);
    float phaseB = frac(_Time.y + 0.5);
    float weightA = 1.0 - abs(phaseA * 2.0 - 1.0);
    float noiseA = AtmosDistortionNoise(noiseCoord - drift * phaseA);
    float noiseB = AtmosDistortionNoise(noiseCoord - drift * phaseB + float2(17.3, 9.1));
    float noise = lerp(noiseB, noiseA, weightA) * 2.0 - 1.0;
    float drive = max(flowMag, fire * 0.5);
    return 1.0 + noise * _AtmosTurbulenceStrength * drive;
}

float AtmosGetLocalVolumeHeight(float2 worldXZ)
{
    float fire = AtmosSampleFire(worldXZ);
    return _AtmosVolumeHeight * (1.0 + fire * _AtmosFireHeightBoost);
}

float AtmosFireFlicker(float2 worldXZ)
{
    if (_AtmosFlickerAmount <= 0.0)
        return 1.0;

    float phase = AtmosDistortionHash(worldXZ) * 6.2831853;
    return 1.0 + _AtmosFlickerAmount * sin(_Time.y * _AtmosFlickerSpeed + phase);
}

// True when geometry at the sample's screen projection is closer than the sample point.
// Prevents volumetric gas/glow from bleeding through walls along diagonal view rays.
bool AtmosIsSampleOccluded(float3 worldPos)
{
    float4 clipPos = TransformWorldToHClip(worldPos);
    if (clipPos.w <= 1e-5)
        return true;

    float2 uv = clipPos.xy / clipPos.w * 0.5 + 0.5;
#if UNITY_UV_STARTS_AT_TOP
    uv.y = 1.0 - uv.y;
#endif

    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
        return true;

    float sampleEyeZ = -mul(UNITY_MATRIX_V, float4(worldPos, 1.0)).z;
    float sceneEyeZ = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
    return sampleEyeZ > sceneEyeZ + 0.02;
}

// Renders raw atlas channels for debugging. Returns -1 in alpha when the debug
// view is off so the caller keeps the normal scatter path.
float4 AtmosDebugColor(float3 worldPos)
{
    if (_AtmosDebugView == 0)
        return float4(0, 0, 0, -1);

    float2 worldXZ = TileChart_From(worldPos.xz);
    float2 atlasUV = AtmosWorldToAtlasUV(worldXZ);
    bool inside = AtmosIsAtlasUVValid(atlasUV);

    // 1: mask (grey=empty, green=simulated, blue=vacuum, red=blocked)
    if (_AtmosDebugView == 1)
    {
        int mask = AtmosSampleMask(worldXZ);
        if (mask == 1) return float4(0, 1, 0, 1);
        if (mask == 2) return float4(0, 0, 1, 1);
        if (mask == 3) return float4(1, 0, 0, 1);
        return float4(0.1, 0.1, 0.1, inside ? 1 : 0);
    }

    // 2: pressure (0..~200 kPa mapped to black..white)
    if (_AtmosDebugView == 2)
    {
        float p = AtmosSamplePressure(worldXZ) / 200.0;
        return float4(p.xxx, inside ? 1 : 0);
    }

    // 3: temperature (173 K blue .. 1000 K red)
    if (_AtmosDebugView == 3)
    {
        float t = saturate((AtmosSampleTemperature(worldXZ) - 173.0) / (1000.0 - 173.0));
        return float4(t, 0.2 * (1 - t), 1 - t, inside ? 1 : 0);
    }

    // 4: fire intensity (black..orange)
    if (_AtmosDebugView == 4)
    {
        float f = saturate(AtmosSampleFire(worldXZ));
        return float4(f, f * 0.4, 0, inside ? 1 : 0);
    }

    // 5: composition (RGB = O2, N2, CO2; plasma tints magenta)
    if (_AtmosDebugView == 5)
    {
        float4 c = AtmosSampleComposition(worldXZ);
        return float4(c.r, c.g, c.b + c.a, inside ? 1 : 0);
    }

    // 6: atlas UV (verifies world->uv mapping)
    return float4(atlasUV, 0, inside ? 1 : 0);
}

float3 AtmosUnproject(float2 positionCS, float deviceDepth, float4x4 invViewProj)
{
    float4 positionWS = mul(invViewProj, float4(positionCS, deviceDepth, 1.0));
    return positionWS.xyz / max(positionWS.w, 1e-6);
}

// Non-jittered matrix — stable for debug plane projection. It comes straight from the camera,
// so it has no render-target flip and clip Y has to be flipped here.
float3 AtmosComputeWorldPosition(float2 uv, float deviceDepth)
{
    float2 positionCS = uv * 2.0 - 1.0;
#if UNITY_UV_STARTS_AT_TOP
    positionCS.y = -positionCS.y;
#endif
    return AtmosUnproject(positionCS, deviceDepth, _AtmosInvViewProj);
}

// Depth-buffer matrix — must match SampleSceneDepth for scatter ray clipping. URP bakes the
// render-target flip into it, and uv is this pixel's own clip position remapped to 0..1.
// Flipping here too mirrors every ray across the screen's horizontal centre line.
float3 AtmosComputeWorldPositionFromDepth(float2 uv, float deviceDepth)
{
    return AtmosUnproject(uv * 2.0 - 1.0, deviceDepth, UNITY_MATRIX_I_VP);
}

void AtmosComputeViewRay(float2 uv, out float3 rayOrigin, out float3 rayDir)
{
    rayOrigin = _WorldSpaceCameraPos;
    float3 farPos = AtmosComputeWorldPosition(uv, 0.0);
    rayDir = normalize(farPos - rayOrigin);
}

void AtmosComputeScatterRay(float2 uv, float deviceDepth, bool isSky, out float3 rayOrigin, out float3 rayDir, out float tScene)
{
    rayOrigin = _WorldSpaceCameraPos;
    // Explicit defaults so the compiler can’t warn about potentially uninitialized
    // rayDir/tScene in some branches.
    rayDir = float3(0.0, 1.0, 0.0);
    tScene = 0.0;

    if (isSky)
    {
        float3 farPos = AtmosComputeWorldPositionFromDepth(uv, 0.0);
        rayDir = normalize(farPos - rayOrigin);
        tScene = 1e6;
        return;
    }

    float3 surfacePos = AtmosComputeWorldPositionFromDepth(uv, deviceDepth);
    float3 toSurface = surfacePos - rayOrigin;
    float dist = length(toSurface);
    if (dist > 1e-5)
    {
        rayDir = toSurface / dist;
        tScene = dist;
    }
    else
    {
        AtmosComputeViewRay(uv, rayOrigin, rayDir);
        tScene = 0.0;
    }
}

float2 AtmosComputeWorldXZOnPlane(float2 uv, float planeY)
{
    // Build a camera ray from non-jittered clip-space points and intersect it with a
    // constant Y plane so debug masks are stable and do not follow scene geometry depth.
    float3 rayOrigin, rayDir;
    AtmosComputeViewRay(uv, rayOrigin, rayDir);

    float denom = rayDir.y;
    if (abs(denom) < 1e-5)
        return rayOrigin.xz;

    float t = (planeY - rayOrigin.y) / denom;
    return (rayOrigin + rayDir * t).xz;
}

// Number density is proportional to P/T. Hot over-pressurized cells can have P >> P_ref
// while n is still near ambient — raw pressure alone makes fog/distortion saturate incorrectly.
float AtmosReferenceNumberDensity()
{
    return _AtmosReferencePressure / 293.15;
}

float AtmosNumberDensityRatio(float pressure, float temperature)
{
    float t = max(temperature, 293.15);
    return (pressure / t) / max(AtmosReferenceNumberDensity(), 1e-3);
}

float AtmosPressureFogDensity(float pressure, float temperature)
{
    float excess = max(0.0, AtmosNumberDensityRatio(pressure, temperature) - 1.0);
    float scale = _AtmosFogPressureScale / max(_AtmosReferencePressure, 1e-3);
    return saturate(excess / max(scale, 1e-3));
}

// O₂/N₂ have zero scatter/emission profiles; suppress pressure fog unless the mix includes
// a gas with an authored visual response (CO₂ smoke, plasma glow, etc.).
float AtmosCompositionVisualDrive(float4 composition)
{
    float drive = 0.0;
    [unroll]
    for (int i = 0; i < ATMOS_COMPOSITION_GAS_CHANNELS; i++)
    {
        float frac = composition[i];
        if (frac <= 0.001)
            continue;

        float scatterStrength = _AtmosGasScatter[i].a;
        float emissionIntensity = _AtmosGasEmission[i].a;
        float distortionScale = _AtmosGasMisc[i].x;
        drive = max(drive, frac * max(scatterStrength, max(emissionIntensity, distortionScale)));
    }

    return drive;
}

float AtmosSampleGasDensity(float2 worldXZ, float sampleY)
{
    int mask = AtmosSampleMask(worldXZ);
    if (mask == 0 || mask == 2 || mask == 3)
        return 0.0;

    float2 local = worldXZ - _AtmosAtlasBounds.xy;
    float2 size = max(_AtmosAtlasBounds.zw, float2(1.0, 1.0));
    float2 distToSides = min(local + 0.5, (size - 0.5) - local);
    float edgeMin = min(distToSides.x, distToSides.y);
    float edgeFade = smoothstep(0.0, 1.25, edgeMin);

    float fire = AtmosSampleFire(worldXZ);
    float localHeight = AtmosGetLocalVolumeHeight(worldXZ);
    float heightFalloff = saturate(1.0 - sampleY / max(localHeight, 1e-3));

    float pressure = AtmosSamplePressure(worldXZ);
    float temperature = AtmosSampleTemperature(worldXZ);
    float4 composition = AtmosSampleComposition(worldXZ);
    float tileDensity = AtmosPressureFogDensity(pressure, temperature) * AtmosCompositionVisualDrive(composition);
    return tileDensity * heightFalloff * edgeFade * AtmosFlowModulation(worldXZ, fire);
}

// A heavy gas (profile GroundPool, _AtmosGasMisc[i].z) lies on the floor: its layer climbs with the square root of the
// amount, from a film at the first visible trace to the ceiling at a standard atmosphere's worth of it (about 0.25 m at
// half a mole in a tile, 0.5 m at 3, 0.85 m at 10). Visible from this amount: half a mole, /tg/'s MOLES_GAS_VISIBLE,
// and the composition atlas's 1/255 step at one atmosphere.
#define ATMOS_POOL_VISIBLE_AMOUNT 0.004
#define ATMOS_POOL_FILM 0.06

// A pooled layer drifts along one axis; its top is a field of long dunes (ridges across the drift) and its body is
// streaked along it, like stage fog rolling over a floor.
static const float2 AtmosPoolDrift = float2(0.94, 0.34);

float2 AtmosPoolFrame(float2 worldXZ)
{
    return float2(dot(worldXZ, AtmosPoolDrift), dot(worldXZ, float2(-AtmosPoolDrift.y, AtmosPoolDrift.x)));
}

// The top's swell, -1..1: broad dunes plus smaller ripples riding on them.
float AtmosPoolSwell(float2 frame)
{
    float t = _Time.y;
    float dunes = AtmosDistortionNoise(float2(frame.x * 0.55 - t * 0.12, frame.y * 0.9));
    float ripples = AtmosDistortionNoise(float2(frame.x * 1.4 - t * 0.27, frame.y * 2.2 + 7.3));
    return (dunes * 0.72 + ripples * 0.28) * 2.0 - 1.0;
}

// Top of a pooled gas layer, metres above the floor, and the top surface's normal for shading its crests.
float AtmosPoolTop(float2 worldXZ, float amount, float ceiling, out float3 surfaceNormal, out float swell)
{
    float fill = sqrt(saturate(amount));
    float baseTop = lerp(ATMOS_POOL_FILM, ceiling, fill);
    float amplitude = min(lerp(0.08, 0.5, fill), baseTop * 0.8);
    float2 frame = AtmosPoolFrame(worldXZ);
    const float eps = 0.2;
    swell = AtmosPoolSwell(frame);
    float along = (AtmosPoolSwell(frame + float2(eps, 0.0)) - swell) * amplitude / eps;
    float across = (AtmosPoolSwell(frame + float2(0.0, eps)) - swell) * amplitude / eps;
    // Back from the drift frame to world XZ.
    // Slopes exaggerated for shading only: true dune slopes are gentle and would light almost evenly.
    float2 slope = (along * AtmosPoolDrift + across * float2(-AtmosPoolDrift.y, AtmosPoolDrift.x)) * 4.0;
    surfaceNormal = normalize(float3(-slope.x, 1.0, -slope.y));
    return max(baseTop + swell * amplitude, 0.02);
}

// Streaks along the drift inside the body: denser and thinner bands, mean near 1.
float AtmosPoolStreaks(float2 worldXZ, float sampleY)
{
    float2 frame = AtmosPoolFrame(worldXZ);
    float n = AtmosDistortionNoise(float2(frame.x * 0.5 - _Time.y * 0.35, frame.y * 6.0 + sampleY * 4.0));
    return lerp(0.55, 1.45, n);
}

// The share of one march step, from height stepY.x up to stepY.y, that lies under a layer top. The step's own ends,
// not its jittered sample: the jitter moves the sample per pixel, and a span centred on it reached past the surface
// the ray stops on (a table top, the floor) on some pixels and short of it on others, which read as grain.
float AtmosPoolCoverage(float2 stepY, float top)
{
    float low = stepY.x;
    float high = max(stepY.y, low + 0.05);
    return saturate((top - low) / (high - low));
}

// How lit tobacco smoke is over a spot: as the floor there is. It fills the room, so the light under the pixel won't do: a wall
// has no floor under it, and smoke in front of one would glow in a dark room. Where no floor is in sight, a dim level.
float AtmosTobaccoLight(float2 chartXZ)
{
    float2 worldXZ = TileChart_ToWorld(chartXZ);
    float4 clipPos = TransformWorldToHClip(float3(worldXZ.x, 0.0, worldXZ.y));
    float2 uv = clipPos.xy / clipPos.w * 0.5 + 0.5;
#if UNITY_UV_STARTS_AT_TOP
    uv.y = 1.0 - uv.y;
#endif
    float2 floorLight = SAMPLE_TEXTURE2D_X_LOD(_AtmosFloorLight, sampler_AtmosHaze, uv, 0).rg;
    float lit = clamp(sqrt(floorLight.r / max(floorLight.g, 1e-4)) * 1.6, 0.1, 1.2);
    return lerp(0.25, lit, saturate(floorLight.g * 20.0));
}

// Tobacco smoke hangs in slow banks: broad ones that drift through the room, and shreds in them. Lower down they lie a little
// to one side, so the smoke has a depth to it and doesn't read as a stain on the floor. About 1 on average.
float AtmosTobaccoBanks(float2 worldXZ, float sampleY)
{
    float2 at = worldXZ + sampleY * float2(0.35, -0.2);
    float2 drift = _Time.y * float2(0.05, 0.03);
    float broad = AtmosDistortionNoise(at * 0.55 + drift);
    float shreds = AtmosDistortionNoise(at * float2(1.9, 1.3) - drift * 2.3 + broad * 1.6);
    return lerp(1.0, 2.0 * smoothstep(0.15, 0.85, broad * 0.65 + shreds * 0.35), _AtmosTobacco.w);
}

void AtmosSampleCompositionScatter(
    float2 worldXZ,
    float sampleY,
    float2 stepY,
    float poolLight,
    out float density,
    out float3 tint)
{
    density = 0.0;
    tint = 0.0;

    int mask = AtmosSampleMask(worldXZ);
    if (mask != 1)
        return;

    float4 composition = AtmosSampleComposition(worldXZ);
    float fire = AtmosSampleFire(worldXZ);
    float temperature = AtmosSampleTemperature(worldXZ);
    // Smoke shows by how much of the gas is in the tile, not its share of a mix: a trace of CO2 stays clear,
    // and a near-vacuum of pure CO2 does too. 1 = the molecules of a standard atmosphere.
    float densityRatio = AtmosNumberDensityRatio(AtmosSamplePressure(worldXZ), temperature);
    // Hot smoke glows with the fire's colour instead of going black over a burn.
    float heat = saturate((temperature - _AtmosIgnitionTemperature) / max(_AtmosIgnitionTemperature * 2.0, 1.0))
        * _AtmosHotSmokeGlow;
    float localHeight = AtmosGetLocalVolumeHeight(worldXZ);
    float heightNorm = sampleY / max(localHeight, 1e-3);
    float plumeMask = smoothstep(0.12, 0.38, heightNorm) * (1.0 - smoothstep(0.82, 1.0, heightNorm));
    float coreMask = 1.0 - saturate(fire * 2.5);
    float flowMod = AtmosFlowModulation(worldXZ, fire);

    float weightedDensity = 0.0;
    float3 weightedColor = 0.0;

    [unroll]
    for (int i = 0; i < ATMOS_COMPOSITION_GAS_CHANNELS; i++)
    {
        bool pooled = _AtmosGasMisc[i].z > 0.5;
        float frac = composition[i];
        float scatterStrength = _AtmosGasScatter[i].a;
        if (frac <= 0.001 || scatterStrength <= 0.001)
            continue;

        float amount = frac * densityRatio;
        float channelWeight = 0.0;
        float3 channelColor = _AtmosGasScatter[i].rgb;
        if (pooled)
        {
            float3 surfaceNormal;
            float swell;
            float top = AtmosPoolTop(worldXZ, amount,
                _AtmosCeilingHeight > 0.0 ? min(localHeight, _AtmosCeilingHeight) : localHeight, surfaceNormal, swell);
            float coverage = AtmosPoolCoverage(stepY, top);
            if (coverage <= 0.0)
                continue;

            float height01 = saturate(sampleY / top);
            // A solid body (pooled gas is twice as thick as its profile strength reads for open air), a little
            // thinner toward its top, streaked along the drift.
            channelWeight = scatterStrength * 2.0 * smoothstep(ATMOS_POOL_VISIBLE_AMOUNT, ATMOS_POOL_VISIBLE_AMOUNT * 3.0, amount)
                * coverage * lerp(1.0, 0.7, height01) * lerp(0.6, 1.0, saturate(amount * 3.0))
                * AtmosPoolStreaks(worldXZ, sampleY);
            // Lit by the room like the floor it lies on. Near its top, crests facing the light catch it and troughs
            // sit in shade; deeper down it is darker, in its own shadow.
            float crest = saturate(dot(surfaceNormal, normalize(float3(-0.5, 0.8, 0.3))));
            float surfaceShade = lerp(0.5, 1.15, crest) * lerp(0.6, 1.35, swell * 0.5 + 0.5);
            float depthShade = lerp(0.6, 1.0, smoothstep(0.0, 1.0, height01));
            channelColor *= poolLight * lerp(depthShade, surfaceShade, smoothstep(0.55, 0.95, height01));
        }
        else
        {
            channelWeight = scatterStrength * smoothstep(_AtmosScatterAmountStart, _AtmosScatterAmountFull, amount);
        }

        // CO₂ (channel 2) uses rising plume shaping away from the burn core.
        if (i == 2)
            channelWeight *= plumeMask * coreMask;

        weightedDensity += channelWeight;
        weightedColor += lerp(channelColor, _AtmosFireCoreColor.rgb, heat) * channelWeight;
    }

    // Steam: its own texture, outside the composition's four shares; it rises, so thinner near the floor.
    float2 haze = AtmosSampleHaze(worldXZ);
    float vapour = haze.x;
    if (vapour > ATMOS_VAPOUR_HAZE_MOLES)
    {
        float vapourWeight = ATMOS_VAPOUR_STRENGTH * smoothstep(ATMOS_VAPOUR_HAZE_MOLES, ATMOS_VAPOUR_FULL_MOLES, vapour)
            * lerp(0.6, 1.0, saturate(heightNorm * 1.5));
        weightedDensity += vapourWeight;
        weightedColor += AtmosVapourColor * poolLight * vapourWeight;
    }

    // A room people smoke in: thin enough to see through at its thickest, and lit by the room.
    if (haze.y > _AtmosTobacco.x)
    {
        float tobaccoWeight = _AtmosTobacco.z * smoothstep(_AtmosTobacco.x, _AtmosTobacco.y, haze.y) * AtmosTobaccoBanks(worldXZ, sampleY);
        weightedDensity += tobaccoWeight;
        weightedColor += _AtmosTobaccoColor.rgb * AtmosTobaccoLight(worldXZ) * tobaccoWeight;
    }

    if (weightedDensity <= 0.001)
        return;

    tint = weightedColor / weightedDensity;
    density = weightedDensity * flowMod;
}

// Shared view-ray march bounds through the atmosphere slab, clipped to scene depth.
bool AtmosComputeSlabMarch(
    float2 uvScreen,
    float deviceDepth,
    bool isSky,
    out float3 rayOrigin,
    out float3 rayDir,
    out float tEnter,
    out float tExit,
    out float segmentLength,
    out int steps)
{
    rayOrigin = 0.0;
    rayDir = float3(0.0, 1.0, 0.0);
    tEnter = 0.0;
    tExit = 0.0;
    segmentLength = 0.0;
    steps = 0;

    float tScene = 0.0;
    AtmosComputeScatterRay(uvScreen, deviceDepth, isSky, rayOrigin, rayDir, tScene);

    float2 planeXZ = AtmosComputeWorldXZOnPlane(uvScreen, 0.0);
    float planeFire = AtmosSampleFire(TileChart_From(planeXZ));
    float volumeHeight = max(_AtmosVolumeHeight, 1e-3) * (1.0 + planeFire * _AtmosFireHeightBoost);
    // Gas stays in the room: above the wall tops a ray would cross wall columns and find nothing there.
    if (_AtmosCeilingHeight > 0.0)
        volumeHeight = min(volumeHeight, _AtmosCeilingHeight);

    if (abs(rayDir.y) < 1e-5)
    {
        if (rayOrigin.y < 0.0 || rayOrigin.y > volumeHeight)
            return false;

        tEnter = 0.0;
        tExit = 1e6;
    }
    else
    {
        float tBottom = (0.0 - rayOrigin.y) / rayDir.y;
        float tTop = (volumeHeight - rayOrigin.y) / rayDir.y;
        tEnter = min(tBottom, tTop);
        tExit = max(tBottom, tTop);
    }

    tEnter = max(tEnter, 0.0);
    tExit = min(tExit, tScene);
    if (tExit <= tEnter)
        return false;

    segmentLength = tExit - tEnter;
    steps = max(_AtmosSlabSteps, 1);
    int dynamicSteps = (int)ceil(segmentLength * 3.0);
    steps = clamp(max(steps, dynamicSteps), 1, 32);
    return true;
}

float3 AtmosSamplePointEmission(float2 worldXZ, float sampleY)
{
    int mask = AtmosSampleMask(worldXZ);
    if (mask != 1)
        return 0.0;

    float4 composition = AtmosSampleComposition(worldXZ);
    float temperature = AtmosSampleTemperature(worldXZ);
    float fire = AtmosSampleFire(worldXZ);
    float tempFactor = saturate((temperature - _AtmosIgnitionTemperature) /
        max(_AtmosIgnitionTemperature, 1e-3));

    if (tempFactor <= 0.001 && fire <= 0.001)
        return 0.0;

    float plasmaFrac = composition[3];
    if (fire <= 0.001 && plasmaFrac <= 0.002)
        return 0.0;

    float localHeight = AtmosGetLocalVolumeHeight(worldXZ);
    float heightFalloff = saturate(1.0 - sampleY / max(localHeight, 1e-3));
    float flicker = AtmosFireFlicker(worldXZ);

    float3 gasEmission = 0.0;
    [unroll]
    for (int i = 0; i < ATMOS_COMPOSITION_GAS_CHANNELS; i++)
    {
        float frac = composition[i];
        float emissionIntensity = _AtmosGasEmission[i].a;
        if (frac <= 0.001 || emissionIntensity <= 0.001)
            continue;

        gasEmission += frac * _AtmosGasEmission[i].rgb * emissionIntensity * tempFactor;
    }

    float3 fireCore = fire * tempFactor * _AtmosFireCoreColor.rgb;
    float3 emission = (fireCore + gasEmission) * flicker * heightFalloff;

    return emission * _AtmosGlowStrength * AtmosFlowModulation(worldXZ, fire);
}

float AtmosMarchJitter(float2 uvScreen)
{
    return frac(sin(dot(uvScreen, float2(12.9898, 78.233))) * 43758.5453);
}

// poolLight: how lit the surface under this pixel is (1 = a well-lit floor); ground-pooled gas takes its brightness
// from it, since it lies right on that surface.
void AtmosEvaluateScatter(
    float2 uvScreen,
    float deviceDepth,
    bool isSky,
    float poolLight,
    out float gasFog,
    out float compFog,
    out float3 compTint)
{
    gasFog = 0.0;
    compFog = 0.0;
    compTint = 0.0;

    float3 rayOrigin;
    float3 rayDir;
    float tEnter;
    float tExit;
    float segmentLength;
    int steps;
    if (!AtmosComputeSlabMarch(uvScreen, deviceDepth, isSky, rayOrigin, rayDir, tEnter, tExit, segmentLength, steps))
        return;

    float stepLength = segmentLength / steps;
    float gasOpticalDepth = 0.0;
    float compOpticalDepth = 0.0;
    float3 compTintAccum = 0.0;
    float compWeightAccum = 0.0;
    float maxFire = 0.0;
    float jitterPos = AtmosMarchJitter(uvScreen) - 0.5;

    UNITY_LOOP
    for (int i = 0; i < steps; i++)
    {
        float t = tEnter + stepLength * (i + 0.5 + jitterPos);
        float3 samplePos = rayOrigin + rayDir * t;
        // A wall column holds no gas, but it doesn't end the ray: walls themselves stop it through scene depth,
        // and breaking here left the floor just past a wall's top edge unlit. Tested at the step's middle, not the
        // jittered sample: near a wall the jitter put neighbouring pixels on either side of it, which read as grain.
        if (AtmosIsSampleOccluded(rayOrigin + rayDir * (tEnter + stepLength * (i + 0.5))))
            continue;

        // The atlas is read at the step's middle; only the height keeps the jitter. At the edge of a gas (a
        // doorway, a spreading leak, a wall) a jittered read put neighbouring pixels on either side of it, which
        // read as speckle; the height jitter still hides the steps of the march.
        float2 sampleXZ = AtmosWarpXZ(TileChart_From((rayOrigin + rayDir * (tEnter + stepLength * (i + 0.5))).xz));

        float2 atlasUV = AtmosWorldToAtlasUV(sampleXZ);
        if (!AtmosIsAtlasUVValid(atlasUV))
            continue;

        maxFire = max(maxFire, AtmosSampleFire(sampleXZ));
        gasOpticalDepth += AtmosSampleGasDensity(sampleXZ, samplePos.y) * stepLength;

        float sampleDensity;
        float3 sampleTint;
        // The step's true ends, clipped to the ray's segment.
        float yA = rayOrigin.y + rayDir.y * (tEnter + stepLength * i);
        float yB = rayOrigin.y + rayDir.y * (tEnter + stepLength * (i + 1));
        AtmosSampleCompositionScatter(sampleXZ, samplePos.y, float2(min(yA, yB), max(yA, yB)), poolLight, sampleDensity, sampleTint);
        // Front to back: a sample counts by how much of it the camera still sees past the gas before it, so the
        // top of a pooled layer (its lit crests) is what shows from above, not an average of the whole column.
        float sampleContribution = sampleDensity * stepLength * exp(-compOpticalDepth);
        compOpticalDepth += sampleDensity * stepLength;
        compTintAccum += sampleTint * sampleContribution;
        compWeightAccum += sampleContribution;
    }

    gasFog = saturate((1.0 - exp(-gasOpticalDepth)) * _AtmosScatterStrength * _AtmosScatterColor.a);
    compFog = saturate(1.0 - exp(-compOpticalDepth));
    compTint = compTintAccum / max(compWeightAccum, 1e-4);

    // A burning cloud stays a cloud: lit orange from inside, a little thinner so the flames in it show through.
    float firePresence = saturate(maxFire * 1.25);
    gasFog *= 1.0 - firePresence * 0.5;
    compFog *= 1.0 - firePresence * 0.25;
    compTint = lerp(compTint, _AtmosFireCoreColor.rgb * 0.7, firePresence * 0.25);
}

float3 AtmosEvaluateGlow(float2 uvScreen, float deviceDepth, bool isSky)
{
    float3 rayOrigin;
    float3 rayDir;
    float tEnter;
    float tExit;
    float segmentLength;
    int steps;
    if (!AtmosComputeSlabMarch(uvScreen, deviceDepth, isSky, rayOrigin, rayDir, tEnter, tExit, segmentLength, steps))
        return 0.0;

    float stepLength = segmentLength / steps;
    float3 emission = 0.0;
    float jitterPos = AtmosMarchJitter(uvScreen) - 0.5;

    UNITY_LOOP
    for (int i = 0; i < steps; i++)
    {
        float t = tEnter + stepLength * (i + 0.5 + jitterPos);
        float3 samplePos = rayOrigin + rayDir * t;
        // A wall column holds no gas, but it doesn't end the ray: walls themselves stop it through scene depth,
        // and breaking here left the floor just past a wall's top edge unlit.
        if (AtmosIsSampleOccluded(samplePos))
            continue;

        // Atlas read at the step's middle, as in the scatter march: no speckle at the edge of the burning gas.
        float2 sampleXZ = AtmosWarpXZ(TileChart_From((rayOrigin + rayDir * (tEnter + stepLength * (i + 0.5))).xz));

        float2 atlasUV = AtmosWorldToAtlasUV(sampleXZ);
        if (!AtmosIsAtlasUVValid(atlasUV))
            continue;

        emission += AtmosSamplePointEmission(sampleXZ, samplePos.y) * stepLength;
    }

    // Roll off toward _AtmosGlowMax instead of climbing without bound: a deep burn kept its structure
    // instead of blowing out to flat white, and post (TAA, bloom) doesn't get extreme HDR values.
    if (_AtmosGlowMax > 0.0)
        emission = _AtmosGlowMax * (1.0 - exp(-emission / _AtmosGlowMax));

    return emission;
}

// Distortion drive at a single tile column; returns false when below the effect threshold.
bool AtmosTrySampleDistortion(float2 worldXZ, float sampleY, out float weight, out float2 offset)
{
    weight = 0.0;
    offset = 0.0;

    if (AtmosSampleMask(worldXZ) != 1)
        return false;

    float pressure = AtmosSamplePressure(worldXZ);
    float temperature = AtmosSampleTemperature(worldXZ);
    float4 composition = AtmosSampleComposition(worldXZ);
    float density = AtmosPressureFogDensity(pressure, temperature) * AtmosCompositionVisualDrive(composition);
    if (density <= 0.001 && temperature < 293.15 + 1.0)
        return false;

    float fire = AtmosSampleFire(worldXZ);
    float tempFactor = saturate((temperature - 293.15) / max(_AtmosIgnitionTemperature - 293.15, 1.0));
    if (tempFactor <= 0.001 && fire <= 0.001)
        return false;

    float localHeight = AtmosGetLocalVolumeHeight(worldXZ);
    float heightFalloff = saturate(1.0 - sampleY / max(localHeight, 1e-3));

    float txp = AtmosSampleTemperature(worldXZ + float2(1.0, 0.0));
    float txm = AtmosSampleTemperature(worldXZ - float2(1.0, 0.0));
    float tzp = AtmosSampleTemperature(worldXZ + float2(0.0, 1.0));
    float tzm = AtmosSampleTemperature(worldXZ - float2(0.0, 1.0));
    float2 grad = float2(txp - txm, tzp - tzm) * 0.5;

    float gradMag = length(grad);
    float gradNorm = gradMag / max(_AtmosIgnitionTemperature, 1.0);
    float2 noiseCoord = worldXZ * _AtmosDistortionNoiseScale + _Time.y * _AtmosDistortionNoiseSpeed;
    float2 noise = float2(AtmosDistortionNoise(noiseCoord), AtmosDistortionNoise(noiseCoord + float2(23.1, 7.7)));
    // Shimmer follows how hot the air is, not only the edge of a hot patch: an evenly hot room after the burn
    // has no gradient, and used to show nothing. Log scale, full at ~1500 K.
    float heat = saturate(log2(max(temperature, 293.15) / 293.15) / log2(5.0));
    float2 shimmer = (noise * 2.0 - 1.0) * max(gradNorm, heat);

    weight = (density + tempFactor * 0.35) * (tempFactor + fire) * (1.0 + fire * _AtmosFireDistortionBoost);
    weight *= heightFalloff;
    if (weight <= 0.001)
        return false;

    float2 direction = gradMag > 1e-4 ? grad / gradMag : float2(0.0, 0.0);
    offset = (direction * gradNorm + shimmer * 0.35) * _AtmosDistortionStrength * weight;
    return true;
}

// Returns a screen-space UV offset driven by tile temperature gradients, gas density, and fire.
float2 AtmosEvaluateDistortionOffset(float2 uvScreen, float deviceDepth, bool isSky)
{
    float3 rayOrigin;
    float3 rayDir;
    float tEnter;
    float tExit;
    float segmentLength;
    int steps;
    if (!AtmosComputeSlabMarch(uvScreen, deviceDepth, isSky, rayOrigin, rayDir, tEnter, tExit, segmentLength, steps))
        return 0.0;

    float stepLength = segmentLength / steps;
    float2 bestOffset = 0.0;
    float bestWeight = 0.0;
    float jitterPos = AtmosMarchJitter(uvScreen) - 0.5;

    UNITY_LOOP
    for (int i = 0; i < steps; i++)
    {
        float t = tEnter + stepLength * (i + 0.5 + jitterPos);
        float3 samplePos = rayOrigin + rayDir * t;
        // A wall column holds no gas, but it doesn't end the ray: walls themselves stop it through scene depth,
        // and breaking here left the floor just past a wall's top edge unlit.
        if (AtmosIsSampleOccluded(samplePos))
            continue;

        float2 sampleXZ = AtmosWarpXZ(TileChart_From(samplePos.xz));

        float weight;
        float2 offset;
        if (!AtmosTrySampleDistortion(sampleXZ, samplePos.y, weight, offset))
            continue;

        if (weight > bestWeight)
        {
            bestWeight = weight;
            bestOffset = offset;
        }
    }

    float maxUvOffset = 0.035;
    float offsetMag = length(bestOffset);
    if (offsetMag > maxUvOffset)
        bestOffset *= maxUvOffset / offsetMag;

    return bestOffset;
}

// Fullscreen triangle vertex shader shared by scatter, glow, and distortion passes.
struct AtmosAttributes
{
    uint vertexID : SV_VertexID;
};

struct AtmosVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
};

AtmosVaryings AtmosVert(AtmosAttributes input)
{
    AtmosVaryings output;
    float2 uv = float2((input.vertexID << 1) & 2, input.vertexID & 2);
    output.uv = uv;
    output.positionCS = float4(uv * 2.0 - 1.0, 0.0, 1.0);
    return output;
}

#endif
