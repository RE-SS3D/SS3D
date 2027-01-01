#ifndef SS3D_STATION_FLAT_INCLUDED
#define SS3D_STATION_FLAT_INCLUDED

// Inputs and passes for STDefault ("SS3D/Station"), the station's opaque
// shader: flat albedo with fixture lighting (StationFlatLighting.hlsl).
// Property names match the old Simple Toon set so existing materials keep their
// texture, colour, normal map and emission. Every pass includes this file, so
// all passes share one UnityPerMaterial layout (SRP Batcher).
//
// Custom albedo: a shader that defines STATION_CUSTOM_INPUT before including
// this file supplies its own textures, UnityPerMaterial and Station_Albedo, and
// reuses every pass below (StationFloorTile.hlsl does). It must still declare
// the inputs these passes read: _MainTex, _BumpMap, _EmissionMap (textures and
// samplers), _MainTex_ST, _BumpMap_ST, _Color, _EmissionColor, _BumpScale, _Cutoff.
// A shader that also defines STATION_ALBEDO_WS supplies Station_AlbedoWS(uv,
// positionWS), which the forward pass calls instead, for albedo that depends on
// where the surface is in the world (floor paint).
// A custom-input shader that also turns on _DOORWAY_CLIP declares
// _DoorwayClipRow0..2 in its Properties and UnityPerMaterial (and _SWEEP_REVEAL,
// _SweepPivot, _SweepAxis, _SweepBack and _SweepGlow). A shader that
// writes its own forward fragment needs only Station_Albedo and those rows to
// reuse the vertex and depth passes (StationUnlit.shader).

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
// Blood on body parts: the forward vertex picks where it is laid out.
#include "StationBlood.hlsl"

#if !defined(STATION_CUSTOM_INPUT)

TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);
TEXTURE2D(_BumpMap);
SAMPLER(sampler_BumpMap);
TEXTURE2D(_EmissionMap);
SAMPLER(sampler_EmissionMap);

CBUFFER_START(UnityPerMaterial)
    float4 _MainTex_ST;
    float4 _BumpMap_ST;
    half4 _Color;
    half4 _EmissionColor;
    half _BumpScale;
    half _Cutoff;
    // Doorway Clip: the rows of world space to the door's box, set per door (DoorwayClip.cs).
    float4 _DoorwayClipRow0;
    float4 _DoorwayClipRow1;
    float4 _DoorwayClipRow2;
    // Sweep Reveal: set per renderer while a suit's helmet deploys or retracts (ClothSweep.cs).
    float4 _SweepPivot;
    float4 _SweepAxis;
    float4 _SweepBack;
    float4 _SweepGlow;
CBUFFER_END

// Albedo (rgb) and alpha before lighting, from the mesh UV.
half4 Station_Albedo(float2 meshUV)
{
    return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, TRANSFORM_TEX(meshUV, _MainTex)) * _Color;
}

#endif

// Alpha Clip: every pass discards the same texels, so depth, normals (CORTAO),
// decal layers and shadows all match the visible cutout.
void Station_AlphaClip(float2 uv)
{
#if defined(_ALPHATEST_ON)
    clip(Station_Albedo(uv).a - _Cutoff);
#endif
}

// Doorway Clip (_DOORWAY_CLIP): a sliding door leaf is drawn only inside its
// doorway, so the part that slides into the wall is never seen, whatever the
// wall beside it is. _DoorwayClipRow0..2 are the rows of the matrix that takes
// a world position into the box's unit cube (-0.5..0.5 on each axis). Every
// pass clips the same way, so depth, normals, decals and shadows lose the
// hidden part too. The rows are material properties that start at zero, which
// keeps everything, so a leaf whose door hasn't set its box yet (Scene view,
// the first frame after a spawn) is drawn whole. (Not a float4x4: Unity starts
// an unset matrix at identity, which would cut away every leaf off the origin.)
void Station_DoorwayClip(float3 positionWS)
{
#if defined(_DOORWAY_CLIP)
    float4 p = float4(positionWS, 1.0);
    float3 inBox = abs(float3(dot(_DoorwayClipRow0, p), dot(_DoorwayClipRow1, p), dot(_DoorwayClipRow2, p)));
    clip(0.5 - max(inBox.x, max(inBox.y, inBox.z)));
#endif
}

// Sweep Reveal (_SWEEP_REVEAL): a suit's helmet sweeps on over the head from the
// back (armor.md §3). A surface point shows once its angle around _SweepAxis (the
// head's left-right axis, through _SweepPivot, the head's centre), counted from
// _SweepBack (down the back of the head) up over the crown to the face, is inside
// the swept angle _SweepAxis.w. The edge is jagged by noise of up to _SweepGlow.a
// radians each way, and glows _SweepGlow.rgb over its last _SweepBack.w radians.
// Every pass clips the same way, so the shadow and depth follow the edge.
// A negative _SweepBack.w turns it round for what the helmet covers, the hair under
// it: that keeps only the part the sweep hasn't reached, so the hair is gone just
// where the helmet is, and does not glow.
// Returns the edge glow (0..1); 0 without the keyword.
#if defined(_SWEEP_REVEAL)
float Station_SweepHash(float3 cell)
{
    return frac(sin(dot(cell, float3(12.9898, 78.233, 37.719))) * 43758.5453);
}

float Station_SweepNoise(float3 p)
{
    float3 cell = floor(p);
    float3 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float x00 = lerp(Station_SweepHash(cell), Station_SweepHash(cell + float3(1, 0, 0)), f.x);
    float x10 = lerp(Station_SweepHash(cell + float3(0, 1, 0)), Station_SweepHash(cell + float3(1, 1, 0)), f.x);
    float x01 = lerp(Station_SweepHash(cell + float3(0, 0, 1)), Station_SweepHash(cell + float3(1, 0, 1)), f.x);
    float x11 = lerp(Station_SweepHash(cell + float3(0, 1, 1)), Station_SweepHash(cell + float3(1, 1, 1)), f.x);
    return lerp(lerp(x00, x10, f.y), lerp(x01, x11, f.y), f.z);
}
#endif

half Station_SweepReveal(float3 positionWS)
{
#if defined(_SWEEP_REVEAL)
    float3 v = positionWS - _SweepPivot.xyz;
    float3 up = cross(_SweepAxis.xyz, _SweepBack.xyz);
    float angle = atan2(dot(v, up), dot(v, _SweepBack.xyz));
    angle += angle < 0.0 ? 6.2831853 : 0.0;
    // Coarse teeth and a finer crackle, in the head's own space so the edge doesn't crawl as the body moves.
    float3 local = float3(dot(v, _SweepAxis.xyz), dot(v, up), dot(v, _SweepBack.xyz));
    float jag = (Station_SweepNoise(local * 22.0) - 0.5) * 2.0 + (Station_SweepNoise(local * 70.0) - 0.5) * 0.9;
    float inside = _SweepAxis.w + jag * _SweepGlow.a - angle;
    if (_SweepBack.w < 0.0)
    {
        clip(-inside);
        return 0;
    }

    clip(inside);
    return (half)saturate(1.0 - inside / max(_SweepBack.w, 1e-4));
#else
    return 0;
#endif
}

struct StationAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    // A baked body part's rest pose (BodyPartBakeRecipe), for its blood; zero on every other mesh.
    float4 restPosition : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

// ---------------------------------------------------------------------------
// ForwardLit

struct StationVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    float3 positionWS : TEXCOORD2;
    float3 bloodPosition : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

StationVaryings StationForwardVertex(StationAttributes input)
{
    StationVaryings output = (StationVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
    output.positionCS = positionInputs.positionCS;
    output.positionWS = positionInputs.positionWS;
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.uv = input.uv;
    output.bloodPosition = Station_BloodPosition(input.positionOS.xyz, input.restPosition);
    return output;
}

#if defined(STATION_FORWARD_PASS)

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "StationFlatLighting.hlsl"
#include "StationScorch.hlsl"
#include "StationSoles.hlsl"
#include "StationWounds.hlsl"

// Tangent frame from screen-space derivatives: many station meshes (floor tiles)
// ship without usable tangents. Clamped so palette meshes whose UVs are all one
// swatch (zero UV derivatives) keep the geometric normal instead of NaN.
float3 Station_NormalWS(float3 normalWS, float3 positionWS, float2 uv)
{
    normalWS = normalize(normalWS);
    if (_BumpScale <= 0.001)
    {
        return normalWS;
    }

    float2 bumpUV = TRANSFORM_TEX(uv, _BumpMap);
    float3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, bumpUV), _BumpScale);

    float3 dp1 = ddx(positionWS);
    float3 dp2 = ddy(positionWS);
    float2 duv1 = ddx(bumpUV);
    float2 duv2 = ddy(bumpUV);
    float3 dp2perp = cross(dp2, normalWS);
    float3 dp1perp = cross(normalWS, dp1);
    float3 tangentWS = dp2perp * duv1.x + dp1perp * duv2.x;
    float3 bitangentWS = dp2perp * duv1.y + dp1perp * duv2.y;
    float invMax = rsqrt(max(max(dot(tangentWS, tangentWS), dot(bitangentWS, bitangentWS)), 1e-8));
    float3x3 tangentToWorld = float3x3(tangentWS * invMax, bitangentWS * invMax, normalWS);
    return normalize(TransformTangentToWorld(normalTS, tangentToWorld));
}

half4 StationForwardFragment(StationVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    Station_DoorwayClip(input.positionWS);
    half sweepEdge = Station_SweepReveal(input.positionWS);

    float2 uv = TRANSFORM_TEX(input.uv, _MainTex);
#if defined(STATION_ALBEDO_WS)
    half4 albedoAlpha = Station_AlbedoWS(input.uv, input.positionWS);
#else
    half4 albedoAlpha = Station_Albedo(input.uv);
#endif
#if defined(_ALPHATEST_ON)
    clip(albedoAlpha.a - _Cutoff);
#endif
    half3 albedo = albedoAlpha.rgb;

    // DBuffer blood / surface marks tint the albedo, so they are lit like the surface.
#if defined(_DBUFFER)
    ApplyDecalToBaseColor(input.positionCS, albedo);
#endif
    float3 sootNormalWS = normalize(input.normalWS);
    float soot = 0.0;
    UNITY_BRANCH
    if (!Station_IsOutOfSight(input.positionCS))
    {
        soot = Station_Soot(input.positionWS, sootNormalWS);
        float2 blood = max(Station_Blood(input.bloodPosition), Station_Spatter(input.positionWS, sootNormalWS));
        // A sooted, hurt or bloodied person (CharacterSootView): one capsule search for all three. Wounds go under the
        // soot and blood.
        if (_SS3DSootCount > 0.5)
        {
            StationCapsule capsule = Station_NearestCapsule(input.positionWS);
            soot = max(soot, Station_CharacterSoot(capsule, sootNormalWS));
            blood = max(blood, Station_CharacterBlood(capsule, sootNormalWS));
            albedo = Station_WoundAlbedo(albedo, Station_CharacterWound(capsule));
        }

        albedo = Station_ScorchAlbedo(albedo, soot);
        albedo = Station_BloodAlbedo(albedo, blood);
        albedo = Station_SoleAlbedo(albedo, input.positionWS);
        albedo = Station_WetAlbedo(albedo, input.positionWS);
    }

    StationSurface surface;
    surface.albedo = albedo;
    surface.emission = Station_MappedEmission(TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap), uv, _EmissionColor.rgb);
#if defined(_SWEEP_REVEAL)
    // The sweeping edge burns blue-white, brightest right at the edge.
    surface.emission += _SweepGlow.rgb * (sweepEdge * sweepEdge);
#endif
    surface.normalWS = Station_NormalWS(input.normalWS, input.positionWS, input.uv);
    surface.positionWS = input.positionWS;
    surface.viewDirWS = GetWorldSpaceViewDir(input.positionWS);
    surface.positionCS = input.positionCS;
    surface.receiveOcclusion = true;

    return half4(Station_ScorchLight(Station_Shade(surface), soot), 1.0);
}

#endif

// ---------------------------------------------------------------------------
// DepthOnly (also the ShadowCaster varyings)

struct StationDepthVaryings
{
    float4 positionCS : SV_POSITION;
#if defined(_ALPHATEST_ON)
    float2 uv : TEXCOORD0;
#endif
#if defined(_DOORWAY_CLIP) || defined(_SWEEP_REVEAL)
    float3 positionWS : TEXCOORD1;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

StationDepthVaryings StationDepthOnlyVertex(StationAttributes input)
{
    StationDepthVaryings output = (StationDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
#if defined(_ALPHATEST_ON)
    output.uv = input.uv;
#endif
#if defined(_DOORWAY_CLIP) || defined(_SWEEP_REVEAL)
    output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
#endif
    return output;
}

half StationDepthOnlyFragment(StationDepthVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#if defined(_DOORWAY_CLIP) || defined(_SWEEP_REVEAL)
    Station_DoorwayClip(input.positionWS);
    Station_SweepReveal(input.positionWS);
#endif
#if defined(_ALPHATEST_ON)
    Station_AlphaClip(input.uv);
#endif
    return input.positionCS.z;
}

// ---------------------------------------------------------------------------
// ShadowCaster: URP's ShadowCasterPass.hlsl reads Lit's _BaseMap / _BaseColor
// for alpha clipping, so the station shader biases and clips on its own.

#if defined(STATION_SHADOW_CASTER_PASS)

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

// Set per shadow-casting light by URP (ShadowUtils.SetupShadowCasterConstantBuffer).
float3 _LightDirection;
float3 _LightPosition;

StationDepthVaryings StationShadowVertex(StationAttributes input)
{
    StationDepthVaryings output = (StationDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
#if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif

    float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
    output.positionCS = ApplyShadowClamping(positionCS);
#if defined(_ALPHATEST_ON)
    output.uv = input.uv;
#endif
#if defined(_DOORWAY_CLIP) || defined(_SWEEP_REVEAL)
    output.positionWS = positionWS;
#endif
    return output;
}

half4 StationShadowFragment(StationDepthVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
#if defined(_DOORWAY_CLIP) || defined(_SWEEP_REVEAL)
    Station_DoorwayClip(input.positionWS);
    Station_SweepReveal(input.positionWS);
#endif
#if defined(_ALPHATEST_ON)
    Station_AlphaClip(input.uv);
#endif
    return 0;
}

#endif

// ---------------------------------------------------------------------------
// DepthNormals: geometric world normal (CORTAO input) + rendering layers for
// URP Decal Layers (characters vs tiles).

struct StationDepthNormalsVaryings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS : TEXCOORD0;
#if defined(_ALPHATEST_ON)
    float2 uv : TEXCOORD1;
#endif
#if defined(_DOORWAY_CLIP) || defined(_SWEEP_REVEAL)
    float3 positionWS : TEXCOORD2;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

StationDepthNormalsVaryings StationDepthNormalsVertex(StationAttributes input)
{
    StationDepthNormalsVaryings output = (StationDepthNormalsVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
#if defined(_ALPHATEST_ON)
    output.uv = input.uv;
#endif
#if defined(_DOORWAY_CLIP) || defined(_SWEEP_REVEAL)
    output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
#endif
    return output;
}

#if defined(STATION_DEPTH_NORMALS_PASS)

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

void StationDepthNormalsFragment(
    StationDepthNormalsVaryings input,
    out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#if defined(_ALPHATEST_ON)
    Station_AlphaClip(input.uv);
#endif
#if defined(_DOORWAY_CLIP) || defined(_SWEEP_REVEAL)
    Station_DoorwayClip(input.positionWS);
    Station_SweepReveal(input.positionWS);
#endif
    outNormalWS = half4(NormalizeNormalPerPixel(input.normalWS), 0.0);

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif

#endif
