Shader "Custom/InteractionOutline"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Silhouette"
            ZTest LEqual
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _SilhouetteTint;
            float4 _SilhouetteRow0;
            float4 _SilhouetteRow1;
            float4 _SilhouetteRow2;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct MaskVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            MaskVaryings MaskVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                MaskVaryings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 MaskFragment(MaskVaryings input) : SV_Target
            {
                float4 p = float4(input.positionWS, 1.0);
                float3 box = abs(float3(dot(_SilhouetteRow0, p), dot(_SilhouetteRow1, p), dot(_SilhouetteRow2, p)));
                clip(0.5 - Max3(box.x, box.y, box.z));
                return _SilhouetteTint;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Rim"
            ZTest Always
            Blend One OneMinusSrcAlpha
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Rim
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            half4 SampleMask(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
            }

            half4 Rim(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                half4 centre = SampleMask(uv);
                float2 pixel = rcp(_ScaledScreenParams.xy);
                half4 edge = 0;
                half4 halo = 0;
                const float2 directions[8] = {
                    float2(1,0), float2(-1,0), float2(0,1), float2(0,-1),
                    float2(0.707,0.707), float2(-0.707,0.707), float2(0.707,-0.707), float2(-0.707,-0.707)
                };
                if (centre.a >= 0.5h)
                {
                    half4 over = centre;
                    [unroll]
                    for (int j = 0; j < 8; j++)
                    {
                        half4 near = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv + pixel * directions[j] * 1.5, 0);
                        if (near.a >= 0.5h && near.g > over.g + 0.02h)
                            over = near;
                    }
                    clip(over.g - centre.g - 0.02h);
                    return over;
                }
                [unroll]
                for (int i = 0; i < 8; i++)
                {
                    float2 delta = pixel * directions[i];
                    edge = max(edge, SampleMask(uv + delta * 1.5));
                    halo += SampleMask(uv + delta * 3.0);
                }
                halo *= 0.125h;
                return edge + halo * (0.32h * (1.0h - edge.a));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
