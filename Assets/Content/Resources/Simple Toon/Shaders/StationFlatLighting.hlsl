#ifndef SS3D_STATION_FLAT_LIGHTING_INCLUDED
#define SS3D_STATION_FLAT_LIGHTING_INCLUDED

// Station look: flat (unlit) albedo with fixture lighting on top.
//
//     colour = albedo × (ambient × AO + lights) + emission
//
// "ambient" is a flat, direction-free level, so every surface reads as its
// authored colour. "lights" is the sum of URP lights (main + Forward+ additional)
// with soft wrapped diffuse and URP shadows, then rolled off so fixtures add
// pools of light without blowing out. No toon bands, ramps or shadow tints.
//
// Material-independent: callers pass the surface in, so any shader's CBUFFER
// works (STDefault, STTransparent).

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Assets/Content/Resources/Vision/VisionHidden.hlsl"
#include "Assets/Content/Resources/Simple Toon/Shaders/TileChart.hlsl"

// Globals published per camera by StationShadingFeature (StationShading volume).
// CORTAO occlusion; white when AO is off.
TEXTURE2D(_SS3DOcclusionTexture);
// x = ambient level, y = AO on ambient, z = AO on lights, w = 1 once published.
float4 _SS3DStationAmbient;
// x = light strength, y = wrap past the terminator, z = rolloff (0 = linear), w = contrast exponent (>= 1).
float4 _SS3DStationLights;
// x = falloff blend: 0 = URP inverse-square, 1 = range-relative (Built-in pipeline style), y = AO bounce. zw unused.
float4 _SS3DStationFalloff;
// Map editor / authoring views (Shader.SetGlobalFloat from MapEditorLighting).
float _SS3DAuthoringFullbright;
// Eyewear that lifts the dark for its wearer only (rendering-lighting.md §4, fov.md §6a): meson goggles' faint
// green, added to the ambient level. Zero unless the local body wears them; published by the vision system.
float4 _SS3DEyewearAmbient;

// The field of view's mask at the camera's resolution (VisionMaskRenderPass): 0 is painted black after everything
// is drawn. On only for the camera it was made for.
TEXTURE2D(_SS3DSightMask);
float _SS3DSightMaskOn;

// Space light (rendering-lighting.md §9), published by SpaceLightGlobals for the round's sky: the star, the big
// body's reflected light and a nebula-tinted starlight, on whatever is open to space.
// One texel per tile, 0-1: open space 1, spilling a couple of tiles through windows and breaches; walls 0.
TEXTURE2D(_SS3DSpaceExposure);
// xy = world tile of texel (0, 0), zw = 1 / texture size.
float4 _SS3DSpaceExposureRect;
// xyz = toward the star (from above), w = 1 while published.
float4 _SS3DSpaceKey;
float4 _SS3DSpaceKeyColor;
// xyz = toward the sky's big body (from below the deck).
float4 _SS3DSpaceFill;
float4 _SS3DSpaceFillColor;
float4 _SS3DSpaceAmbient;

struct StationSurface
{
    half3 albedo;
    half3 emission;
    float3 normalWS;
    float3 positionWS;
    float3 viewDirWS;
    float4 positionCS;
    // False for transparents: they are not in the depth-normals prepass, so the
    // occlusion texture under them belongs to whatever is behind.
    bool receiveOcclusion;
};

struct StationLightingParams
{
    half ambient;
    half ambientOcclusion;
    half lightOcclusion;
    half lightStrength;
    half lightWrap;
    half lightRolloff;
    half lightContrast;
    half lightFalloff;
    half occlusionBounce;
};

StationLightingParams Station_GetLightingParams()
{
    StationLightingParams p;
    if (_SS3DStationAmbient.w > 0.5)
    {
        p.ambient = _SS3DStationAmbient.x;
        p.ambientOcclusion = _SS3DStationAmbient.y;
        p.lightOcclusion = _SS3DStationAmbient.z;
        p.lightStrength = _SS3DStationLights.x;
        p.lightWrap = _SS3DStationLights.y;
        p.lightRolloff = _SS3DStationLights.z;
        p.lightContrast = max(_SS3DStationLights.w, 1.0);
        p.lightFalloff = saturate(_SS3DStationFalloff.x);
        p.occlusionBounce = saturate(_SS3DStationFalloff.y);
    }
    else
    {
        // Nothing published (a renderer without the feature, material previews):
        // match StationShading's defaults instead of rendering black.
        p.ambient = 0.0;
        p.ambientOcclusion = 1.0;
        p.lightOcclusion = 0.4;
        p.lightStrength = 4.0;
        p.lightWrap = 1.0;
        p.lightRolloff = 1.0;
        p.lightContrast = 2.5;
        p.lightFalloff = 1.0;
        p.occlusionBounce = 0.4;
    }

    return p;
}

// Light bouncing between nearby surfaces fills occlusion back in, more the paler they are: a crease in a white coat
// stays light where one in black cloth goes dark. Without it CORTAO's leftover grain shows most on white. The fit is
// from "Practical Realtime Strategies for Accurate Indirect Occlusion" (Jimenez et al. 2016). One value for all
// channels, so a crease keeps the surface's hue.
half Station_BouncedOcclusion(half occlusion, half3 albedo, half bounce)
{
    half paleness = saturate(Luminance(albedo));
    half a = 2.0404 * paleness - 0.3324;
    half b = -4.7951 * paleness + 0.6417;
    half c = 2.7552 * paleness + 0.6903;
    half filled = max(occlusion, ((occlusion * a + b) * occlusion + c) * occlusion);
    return lerp(occlusion, filled, bounce);
}

// Whether the field of view paints this pixel black, so shading it is wasted.
bool Station_IsOutOfSight(float4 positionCS)
{
    bool hidden = false;
    UNITY_BRANCH
    if (_SS3DSightMaskOn > 0.5)
    {
        hidden = LOAD_TEXTURE2D(_SS3DSightMask, uint2(positionCS.xy)).r < VISION_HIDDEN_BELOW;
    }
    return hidden;
}

// Distance × spot-cone attenuation for additional light i, with the distance
// part blended between URP's physical 1/d² and the Built-in pipeline's
// range-relative 1 / (1 + 25 (d/range)²). Range-relative light keeps its
// strength across most of its range, so fixtures fill rooms with broad pools
// and the gaps between them go dark (old SS3D); 1/d² concentrates everything
// in a hot spot at the fixture. Reads the same per-light data as URP's
// GetAdditionalPerObjectLight; shadows and colour still come from URP's Light.
float Station_AdditionalLightAttenuation(uint i, float3 positionWS, half falloffBlend, out half3 lightDirection)
{
#if USE_CLUSTER_LIGHT_LOOP
    int lightIndex = i;
#else
    int lightIndex = GetPerObjectLightIndex(i);
#endif

#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    float4 lightPositionWS = _AdditionalLightsBuffer[lightIndex].position;
    half4 distanceAndSpotAttenuation = _AdditionalLightsBuffer[lightIndex].attenuation;
    half4 spotDirection = _AdditionalLightsBuffer[lightIndex].spotDirection;
#else
    float4 lightPositionWS = _AdditionalLightsPosition[lightIndex];
    half4 distanceAndSpotAttenuation = _AdditionalLightsAttenuation[lightIndex];
    half4 spotDirection = _AdditionalLightsSpotDir[lightIndex];
#endif

    // Directional lights: w = 0 and attenuation.x = 0, so both falloffs are 1.
    float3 lightVector = lightPositionWS.xyz - positionWS * lightPositionWS.w;
    float distanceSqr = max(dot(lightVector, lightVector), HALF_MIN);
    lightDirection = half3(lightVector * rsqrt(distanceSqr));

    // attenuation.x = 1 / range², so this is (d / range)².
    float rangeFraction = distanceSqr * float(distanceAndSpotAttenuation.x);
    float window = saturate(1.0 - rangeFraction * rangeFraction);
    window *= window;

    float physical = rcp(distanceSqr);
    float rangeRelative = rcp(1.0 + 25.0 * rangeFraction);
    float distanceAttenuation = lerp(physical, rangeRelative, falloffBlend) * window;

    return distanceAttenuation * AngleAttenuation(spotDirection.xyz, lightDirection, distanceAndSpotAttenuation.zw);
}

// Wrapped diffuse: soft, but zero for light arriving from straight behind the surface.
half Station_WrappedDiffuse(float3 normalWS, half3 lightDirection, half wrap)
{
    return saturate((dot(normalWS, lightDirection) + wrap) / (1.0 + wrap));
}

half3 Station_LightRadiance(Light light, float attenuation, float3 normalWS, half wrap)
{
    half diffuse = Station_WrappedDiffuse(normalWS, light.direction, wrap);
    return light.color * (attenuation * light.shadowAttenuation * diffuse);
}

// Blinn-Phong highlight, zero for light arriving from behind the surface: a tight core plus a soft
// halo a quarter as sharp, so a lamp's reflection glows instead of being a dot. Only glass asks for it
// (specularPower > 0); the opaque station shaders pass 0 and the compiler drops the term.
half Station_Specular(float3 normalWS, half3 lightDirection, float3 viewDirWS, half power)
{
    half facing = saturate(dot(normalWS, lightDirection) * 4.0);
    half3 halfDirection = normalize(lightDirection + half3(viewDirWS));
    half alignment = saturate(dot(normalWS, halfDirection));
    return facing * (pow(alignment, power) + 0.2 * pow(alignment, power * 0.25));
}

// How open to space this surface is. A face samples the tile it faces (half a tile along its normal), so a hull
// wall's outer face reads the space beside it and its inner face the room. The blend between tile centres is
// sharpened so light stays on its own tile and doesn't creep round wall corners.
half Station_SpaceExposure(float3 positionWS, float3 normalWS)
{
    float2 heading;
    float2 at = TileChart_From(positionWS.xz, positionWS.xz - normalWS.xz * 0.1, heading);
    float2 tile = at + TileChart_Turn(normalWS.xz, heading) * 0.5 - _SS3DSpaceExposureRect.xy;
    float2 cell = floor(tile);
    float2 blend = smoothstep(0.2, 0.8, tile - cell);
    float2 uv = (cell + blend + 0.5) * _SS3DSpaceExposureRect.zw;
    return SAMPLE_TEXTURE2D_LOD(_SS3DSpaceExposure, sampler_LinearClamp, uv, 0).r;
}

// Starlight on what is open to space: the star from above, the body's reflected light from its side, and a
// direction-free ambient, all scaled by the exposure. Zero while nothing is published (no station loaded).
half3 Station_SpaceLight(float3 positionWS, float3 normalWS, half wrap)
{
    half3 light = 0.0;
    UNITY_BRANCH
    if (_SS3DSpaceKey.w > 0.5)
    {
        half exposure = Station_SpaceExposure(positionWS, normalWS);
        half key = Station_WrappedDiffuse(normalWS, half3(_SS3DSpaceKey.xyz), wrap);
        half fill = Station_WrappedDiffuse(normalWS, half3(_SS3DSpaceFill.xyz), wrap);
        light = exposure * (_SS3DSpaceKeyColor.rgb * key + _SS3DSpaceFillColor.rgb * fill + _SS3DSpaceAmbient.rgb);
    }
    return light;
}

// One additional light, by the loop's index (cluster or per-object). Forward+ walks every
// light whose range reaches the pixel's cluster, most of which miss it: outside a spot's
// cone, past the range window, or arriving from behind. Those return before URP's
// GetAdditionalLight, which samples (and filters) the light's shadow map.
half3 Station_AdditionalLightRadiance(uint lightIndex, InputData inputData, half4 shadowMask,
    AmbientOcclusionFactor aoFactor, float3 normalWS, StationLightingParams p,
    half specularPower, inout half3 specular)
{
    half3 lightDirection;
    float attenuation = Station_AdditionalLightAttenuation(lightIndex, inputData.positionWS, p.lightFalloff, lightDirection);
    float unshadowed = attenuation * Station_WrappedDiffuse(normalWS, lightDirection, p.lightWrap);

    half3 radiance = 0.0;
    UNITY_BRANCH
    if (unshadowed > 0.0)
    {
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
        radiance = light.color * (unshadowed * light.shadowAttenuation);

        if (specularPower > 0.0)
        {
            specular += light.color * (attenuation * light.shadowAttenuation
                * Station_Specular(normalWS, lightDirection, inputData.viewDirectionWS, specularPower));
        }
    }
    return radiance;
}

half3 Station_ShadeInSight(StationSurface surface, half specularPower, out half3 specular)
{
    specular = 0.0;
    float3 normalWS = normalize(surface.normalWS);

    if (_SS3DAuthoringFullbright > 0.5)
    {
        // Authoring: readable forms without depending on scene lights.
        half wrap = saturate(dot(normalWS, normalize(surface.viewDirWS)) * 0.5 + 0.5);
        return surface.albedo * lerp(0.62, 1.0, wrap) + surface.emission;
    }

    StationLightingParams p = Station_GetLightingParams();

    InputData inputData = (InputData)0;
    inputData.positionWS = surface.positionWS;
    inputData.normalWS = normalWS;
    inputData.viewDirectionWS = normalize(surface.viewDirWS);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(surface.positionCS);
#if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
    inputData.shadowCoord = TransformWorldToShadowCoord(surface.positionWS);
#endif

    half occlusion = surface.receiveOcclusion
        ? SAMPLE_TEXTURE2D_LOD(_SS3DOcclusionTexture, sampler_LinearClamp, inputData.normalizedScreenSpaceUV, 0).r
        : 1.0;
    occlusion = Station_BouncedOcclusion(occlusion, surface.albedo, p.occlusionBounce);

    // URP only reads aoFactor under _SCREEN_SPACE_OCCLUSION, which this shader
    // never compiles (URP strips it from builds without its own SSAO feature).
    AmbientOcclusionFactor aoFactor;
    aoFactor.indirectAmbientOcclusion = 1.0;
    aoFactor.directAmbientOcclusion = 1.0;
    half4 shadowMask = CalculateShadowMask(inputData);

    half3 radiance = 0.0;

    Light mainLight = GetMainLight(inputData, shadowMask, aoFactor);
    radiance += Station_LightRadiance(mainLight, mainLight.distanceAttenuation, normalWS, p.lightWrap);
    if (specularPower > 0.0)
    {
        specular += mainLight.color * (mainLight.distanceAttenuation * mainLight.shadowAttenuation
            * Station_Specular(normalWS, mainLight.direction, inputData.viewDirectionWS, specularPower));
    }

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();

    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK

        radiance += Station_AdditionalLightRadiance(lightIndex, inputData, shadowMask, aoFactor, normalWS, p, specularPower, specular);
    }
    #endif

    LIGHT_LOOP_BEGIN(pixelLightCount)
        radiance += Station_AdditionalLightRadiance(lightIndex, inputData, shadowMask, aoFactor, normalWS, p, specularPower, specular);
    LIGHT_LOOP_END
#endif

    specular *= p.lightStrength;

    half3 lights = radiance * p.lightStrength * lerp(1.0, occlusion, p.lightOcclusion);
    // Contrast: light^γ keeps a lit pool (~1) where it is but sinks dim light
    // (fill spill into shadows, falloff between fixtures) toward black.
    lights = pow(max(lights, 0.0), p.lightContrast);
    // Space light joins after the contrast curve (it is a broad, even light, not a pool to deepen) and before the
    // rolloff, so a fixture beside a window still levels off at the albedo. An unlit camera (strength 0, the character
    // booth) gets none either.
    if (p.lightStrength > 0.0)
    {
        lights += Station_SpaceLight(surface.positionWS, normalWS, p.lightWrap) * lerp(1.0, occlusion, p.lightOcclusion);
    }
    // Rolloff: x / (1 + k·x) keeps dim light linear and levels off at 1/k; at k = 1
    // fully lit surfaces flatten to their albedo (the "unlit + lighting" look).
    lights = lights / (1.0 + p.lightRolloff * lights);

    half ambient = p.ambient * lerp(1.0, occlusion, p.ambientOcclusion);
    half3 eyewear = _SS3DEyewearAmbient.rgb * lerp(1.0, occlusion, p.ambientOcclusion);
    return surface.albedo * (ambient + eyewear + lights) + surface.emission;
}

// The station shading: albedo × (ambient × AO + lights) + emission. Also sums the lights'
// Blinn-Phong highlights into `specular` at the same light strength as the diffuse (not rolled
// off); specularPower 0 skips them. Station_Shade below is the version without. Black for what the
// field of view hides.
half3 Station_ShadeSpecular(StationSurface surface, half specularPower, out half3 specular)
{
    half3 colour = 0.0;
    specular = 0.0;
    UNITY_BRANCH
    if (!Station_IsOutOfSight(surface.positionCS))
    {
        colour = Station_ShadeInSight(surface, specularPower, specular);
    }
    return colour;
}

half3 Station_Shade(StationSurface surface)
{
    half3 specular;
    return Station_ShadeSpecular(surface, 0.0, specular);
}

#endif
