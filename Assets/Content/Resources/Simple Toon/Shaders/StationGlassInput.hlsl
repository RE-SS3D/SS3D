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
CBUFFER_END

#endif
