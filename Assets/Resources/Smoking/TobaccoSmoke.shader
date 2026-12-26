// Smoke breathed out of a cigar or a cigarette (SmokeCloud.cs): soft round puffs, in one mesh. Lit by the station like everything
// else, so it is bright under a lamp and dim in a dark corridor, and gone where the field of view hides it. The vertices hold
// world positions; a puff's corners are spread here, facing the view. The trail off the tip is TobaccoTrail.shader.
Shader "SS3D/Tobacco Smoke"
{
    Properties
    {
        _SoftDistance ("Soft Where It Meets Things, At Most (m)", Range(0.01, 0.5)) = 0.1
        _Up ("Light Let Through (turns its shading to the ceiling)", Range(0, 1)) = 0.65
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SmokeVert
            #pragma fragment SmokeFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS

            #include "TobaccoSmoke.hlsl"

            struct Attributes
            {
                float4 positionWS : POSITION;
                // xy: the puff's corner (-1 to 1). z: its size, metres. w: a whole seed, and its age (0 to 1) as the fraction.
                float4 shape : TEXCOORD0;
                float alpha : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 shape : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float4 screen : TEXCOORD2;
                float alpha : TEXCOORD3;
            };

            Varyings SmokeVert(Attributes input)
            {
                Varyings output;
                float3 aside = UNITY_MATRIX_V[0].xyz * input.shape.x + UNITY_MATRIX_V[1].xyz * input.shape.y;
                output.positionWS = input.positionWS.xyz + aside * input.shape.z;
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.screen = ComputeScreenPos(output.positionCS);
                output.shape = input.shape;
                output.alpha = input.alpha;
                return output;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1.0), f.x), f.y);
            }

            half4 SmokeFrag(Varyings input) : SV_Target
            {
                if (Station_IsOutOfSight(input.positionCS))
                {
                    discard;
                }

                float2 at = input.shape.xy;
                float age = frac(input.shape.w);
                float seed = floor(input.shape.w) * 0.37;

                // A soft ball, eaten by slow billows, more as it ages, until only shreds of it are left.
                float round = saturate(1.0 - dot(at, at));
                float2 flow = at * 1.7 + seed;
                float billow = Noise(flow + _Time.y * 0.17) * 0.65 + Noise(flow * 2.3 - _Time.y * 0.11) * 0.35;
                float eaten = lerp(0.12, 0.5, age);
                float thick = smoothstep(eaten, eaten + 0.6, pow(round, 0.7) * (0.25 + billow * 1.35));
                float3 toEye = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 normalWS = UNITY_MATRIX_V[0].xyz * at.x + UNITY_MATRIX_V[1].xyz * at.y + toEye * sqrt(round);

                half alpha = saturate(thick * input.alpha * Smoke_Clear(input.screen, Smoke_SoftnessOf(input.shape.z)));
                return Smoke_Shade(alpha, normalWS, input.positionWS, input.positionCS);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
