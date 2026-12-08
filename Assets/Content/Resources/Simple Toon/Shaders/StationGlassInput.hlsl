#ifndef SS3D_STATION_GLASS_INPUT_INCLUDED
#define SS3D_STATION_GLASS_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);

TEXTURE2D(_EmissionMap);
SAMPLER(sampler_EmissionMap);

// Every pass includes this, so the SRP Batcher sees one layout.
CBUFFER_START(UnityPerMaterial)
    float4 _MainTex_ST;
    float4 _Color;
    float _TintStrength;
    float _Dim;

    float _EdgePower;
    float _EdgeFilm;
    float _EdgeGlow;

    float _GlintStrength;
    float _GlintPower;
    float _ContactWidth;
    float _ContactGlow;
    float _Wobble;
    float _WobbleScale;
    float _Smudge;
    float _Streaks;
    float _Pebbles;
    float _PebbleScale;
    float _Reflect;
    float _Slab;
    float _RimGlow;
    float _Iridescence;
    float _EdgeLine;
    float _EdgeLineWidth;
    float _EdgeLit;

    float4 _EmissionColor;
    // Doorway Clip: the rows of world space to the door's box, set per door (DoorwayClip.cs).
    float4 _DoorwayClipRow0;
    float4 _DoorwayClipRow1;
    float4 _DoorwayClipRow2;
CBUFFER_END

// Doorway Clip (_DOORWAY_CLIP): a door leaf's pane is kept only inside its doorway box, like the
// leaf around it (Station_DoorwayClip in StationFlat.hlsl, which explains the box). Every pass clips.
void Glass_DoorwayClip(float3 positionWS)
{
#if defined(_DOORWAY_CLIP)
    float4 p = float4(positionWS, 1.0);
    float3 inBox = abs(float3(dot(_DoorwayClipRow0, p), dot(_DoorwayClipRow1, p), dot(_DoorwayClipRow2, p)));
    clip(0.5 - max(inBox.x, max(inBox.y, inBox.z)));
#endif
}

#endif
