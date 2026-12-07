// The broad scorch round modelled wall damage (WallDamagePieces): a soft, ragged darkening of whatever it is drawn over,
// wall and pieces alike, so a dark room stays dark. Worked out from world position, so it runs round corners and 45°
// faces without stretching.
Shader "SS3D/StructuralDamage/WallDamageShade"
{
    Properties
    {
        _Strength("Strength", Range(0, 1)) = 0.7
        _Centre("Centre (world)", Vector) = (0, 0, 0, 0)
        _HalfHeight("Half height", Float) = 1.45
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Blend Zero SrcColor, Zero One
            ZWrite Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Strength;
            float4 _Centre;
            float _HalfHeight;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
            };

            Varyings Vert(float4 position : POSITION)
            {
                Varyings output;
                output.world = TransformObjectToWorld(position.xyz);
                output.position = TransformWorldToHClip(output.world);
                return output;
            }

            float Hash(float3 cell)
            {
                return frac(sin(dot(cell, float3(127.1, 311.7, 74.7))) * 43758.5453);
            }

            float Noise(float3 p)
            {
                float3 cell = floor(p);
                float3 f = frac(p);
                f = f * f * (3 - 2 * f);
                float low = lerp(lerp(Hash(cell), Hash(cell + float3(1, 0, 0)), f.x),
                    lerp(Hash(cell + float3(0, 1, 0)), Hash(cell + float3(1, 1, 0)), f.x), f.y);
                float high = lerp(lerp(Hash(cell + float3(0, 0, 1)), Hash(cell + float3(1, 0, 1)), f.x),
                    lerp(Hash(cell + float3(0, 1, 1)), Hash(cell + float3(1, 1, 1)), f.x), f.y);
                return lerp(low, high, f.z);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 offset = input.world - _Centre.xyz;
                float ragged = (Noise(input.world * 4.5) - 0.5) + (Noise(input.world * 13) - 0.5) * 0.4;

                // A broad rounded blot: out to the tile's sides at the impact height, drawing in above and below.
                float out01 = max(abs(offset.x), abs(offset.z));
                float radius = length(float2(out01 / 0.56, offset.y / _HalfHeight)) + ragged * 0.22;
                float darkness = _Strength * (1 - smoothstep(0.42, 1.08, radius));
                // Nothing reaches the tile's edge, where the next wall would cut it off in a straight line.
                darkness *= 1 - smoothstep(0.44, 0.5, out01);
                // Uneven inside too: soot, not a flat tint.
                darkness = saturate(darkness * (0.88 + 0.24 * Noise(input.world * 8)));
                float keep = 1 - darkness;
                return half4(keep, keep, keep, 1);
            }
            ENDHLSL
        }
    }
}
