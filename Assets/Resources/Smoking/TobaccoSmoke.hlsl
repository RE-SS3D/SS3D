// What the smoke of a cigar shares between its puffs (TobaccoSmoke.shader) and the trail off its tip (TobaccoTrail.shader):
// its colour, the station's light on it, and how softly it meets what stands behind it.
#ifndef SS3D_TOBACCO_SMOKE_INCLUDED
#define SS3D_TOBACCO_SMOKE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Assets/Content/Resources/Simple Toon/Shaders/StationFlatLighting.hlsl"

CBUFFER_START(UnityPerMaterial)
    float _SoftDistance;
    float _Up;
CBUFFER_END

static const half3 SmokeColour = half3(0.74, 0.76, 0.8);

// As soft as it is wide: a thread off the ember shows right down to it, a billow has no edge against a wall.
float Smoke_SoftnessOf(float width) { return clamp(width, 0.004, _SoftDistance); }

float Smoke_Clear(float4 screen, float softness)
{
    float sceneDepth = LinearEyeDepth(SampleSceneDepth(screen.xy / screen.w), _ZBufferParams);
    return saturate((sceneDepth - screen.w) / softness);
}

half4 Smoke_Shade(half alpha, float3 normalWS, float3 positionWS, float4 positionCS)
{
    StationSurface surface;
    surface.albedo = SmokeColour;
    surface.emission = 0.0;
    surface.normalWS = normalize(lerp(normalWS, float3(0.0, 1.0, 0.0), _Up));
    surface.positionWS = positionWS;
    surface.viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
    surface.positionCS = positionCS;
    surface.receiveOcclusion = false;
    return half4(Station_Shade(surface) * alpha, alpha);
}

#endif
