Shader "SS3D/Firefighting/ExtinguisherSpray"
{
    // Water out of a fire extinguisher: soft mist that billows and thins, and hard bright drops.
    // Particle streams: POSITION, COLOR, TEXCOORD0.xy = UV, TEXCOORD0.z = StableRandom.x, TEXCOORD0.w = AgePercent.
    Properties
    {
        _Mode ("0 mist, 1 drop", Float) = 0
        _SoftDistance ("Soft depth fade (m)", Float) = 0.35
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Mode;
                float _SoftDistance;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float4 uv : TEXCOORD0;
                float4 screen : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.screen = position.positionNDC;
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            float Fbm(float2 p)
            {
                float sum = 0, amp = 0.5;
                for (int i = 0; i < 4; i++) { sum += Noise(p) * amp; p = p * 2.03 + 17.1; amp *= 0.5; }
                return sum;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv.xy;
                float2 p = uv * 2 - 1;
                // Never darker than this: water mist is what you look for in a smoky, badly lit room.
                half3 lighting = clamp(SampleSH(float3(0, 1, 0)) + GetMainLight().color * 0.35, 0.75, 1);

                if (_Mode > 0.5)
                {
                    float drop = saturate(1 - length(p));
                    float a = smoothstep(0, 0.45, drop) * input.color.a;
                    return half4(input.color.rgb * lighting * a, a);
                }

                float seed = input.uv.z * 63.7;
                float age = input.uv.w;
                float2 q = uv * 1.7 + seed;
                float warp = Fbm(q + age * 0.9) - 0.47;
                float detail = Fbm(q * 2.1 + warp * 1.6 - age * 0.6);
                float body = saturate(1 - length(p + warp * 0.9));
                // The puff wears away from its thin parts as it ages, rather than fading as a flat disc.
                float density = smoothstep(0, 0.95, body) * smoothstep(age * 0.5 - 0.2, age * 0.5 + 0.4, detail + 0.12);

                float2 screenUV = input.screen.xy / input.screen.w;
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float soft = saturate((sceneDepth - input.positionCS.w) / max(_SoftDistance, 0.001));
                float a = density * input.color.a * soft;
                // Top-lit: brighter above, a cool blue underneath.
                half3 tint = lerp(half3(0.8, 0.89, 0.97), half3(1, 1, 1), saturate(0.5 + p.y * 0.25 + warp * 0.5));
                return half4(input.color.rgb * tint * lighting * a, a);
            }
            ENDHLSL
        }
    }
}
