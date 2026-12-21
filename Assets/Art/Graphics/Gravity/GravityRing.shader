// One of the gravity generator's core rings (design gravity.md §5): a filament of charge on a circle, drawn as a ribbon
// that always faces the camera, so it reads as a line of light from any angle, even edge-on. The mesh is the unit
// circle in the XZ plane, two vertices per step (uv.y 0 and 1 across, uv.x 0..1 round); the object's scale is the
// ring's radius and _Width the ribbon's half width in metres. The arc draws itself in from uv.x = 0 as _Fill rises,
// with a hot leading edge, and packets of charge run round it. Additive and HDR, so bloom gives it its halo.
Shader "SS3D/Gravity/GravityRing"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (0.45, 1, 0.55, 1)
        _Intensity ("Intensity", Float) = 3
        _Width ("Half width (m)", Float) = 0.02
        _Fill ("Arc drawn", Range(0, 1)) = 1
        _Flow ("Packet speed (laps a second)", Float) = 0.5
        _Packets ("Packets", Float) = 3
        _Flicker ("Flicker", Range(0, 1)) = 0
        _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        // After the black hole (GravityWell), so the rings draw over its bent scene; its horizon depth hides a ring behind it.
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Ring"
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity;
                float _Width;
                float _Fill;
                float _Flow;
                float _Packets;
                float _Flicker;
                float _Seed;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                float s, c;
                sincos(input.uv.x * TWO_PI, s, c);
                float3 centreWS = TransformObjectToWorld(float3(c, 0.0, s));
                float3 tangentWS = TransformObjectToWorldDir(float3(-s, 0.0, c));
                float3 viewWS = GetWorldSpaceNormalizeViewDir(centreWS);
                // Across the ribbon: square to both the ring and the eye. Looking straight along the ring, any side does.
                float3 side = cross(tangentWS, viewWS);
                float length2 = dot(side, side);
                side = length2 > 1e-8 ? side * rsqrt(length2) : normalize(cross(tangentWS, float3(0.0, 1.0, 0.001)));
                float3 positionWS = centreWS + side * ((input.uv.y * 2.0 - 1.0) * _Width);

                Varyings output;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y;
                float u = input.uv.x;
                float across = input.uv.y * 2.0 - 1.0;
                // A bright filament down the middle in a soft sheath.
                float core = exp(-across * across * 16.0);
                float sheath = saturate(1.0 - abs(across));
                sheath *= sheath * 0.3;

                // The arc drawn so far, its leading edge burning brighter while it grows.
                float lead = _Fill - u;
                float any = step(0.001, _Fill);
                // A whole ring has no seam where its arc would end.
                float drawn = max(saturate(lead * 80.0), step(0.999, _Fill)) * any;
                float head = exp(-lead * lead * 1200.0) * step(_Fill, 0.995) * any;

                // Packets of charge running round, each a bright front with a fading tail. The front glows a little ahead of
                // itself too, so it never cuts off into a dark notch.
                float p = frac(u * _Packets - t * _Flow + _Seed);
                float front = exp(-min(1.0 - p, p * 3.0) * 18.0);
                float packet = front * 1.6 + pow(p, 4.0) * 0.35;
                // A slow shimmer, so the ring never reads as a still line.
                float shimmer = 0.75 + 0.25 * sin(u * TWO_PI * 5.0 + t * 2.3 + _Seed * 3.1) * sin(u * TWO_PI * 2.0 - t * 1.4);
                // Dropouts while the charge is low or falling: random 50 ms dips.
                float tick = floor(t * 20.0 + _Seed * 13.0);
                float roll = frac(sin(tick * 12.9898 + _Seed * 78.233) * 43758.5453);
                float flicker = 1.0 - _Flicker * step(0.55, roll) * 0.85;

                float energy = (core + sheath) * (shimmer + packet) * drawn + head * (core * 4.0 + sheath);
                // Green in the sheath, white-hot only down the filament and in the packets' fronts.
                half3 colour = lerp(_Color.rgb, half3(1.0, 1.0, 1.0), saturate(core * core * (0.35 + packet * 0.5)));
                return half4(colour * (energy * _Intensity * flicker), 0.0);
            }
            ENDHLSL
        }
    }
}
