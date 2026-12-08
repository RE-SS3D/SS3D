// The Item Icon Baker's studio colour pass (editor only; ItemIconStudio). It takes the properties IconPreviewGenerator
// copies onto ObjectIcon (texture, colour, intensity, brightness, emission) and shades them by the global
// _SS3DIconShade: 0 unlit (albedo as it is), 1 soft (one wide key light from the upper left, in view space).
Shader "Hidden/SS3D/ItemIconStudio"
{
    Properties
    {
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _Color ("Color", COLOR) = (1,1,1,1)
        _ColIntense ("Intensity", Range(0,3)) = 1
        _ColBright ("Brightness", Range(-1,1)) = 0
        _EmissionMap ("Emission Map", 2D) = "black" {}
        [HDR]_EmissionColor ("Emission Color", Color) = (0,0,0,0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "IconStudio"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _ColIntense;
                float _ColBright;
                float4 _EmissionColor;
            CBUFFER_END

            float _SS3DIconShade;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 texcoord : TEXCOORD0;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 texcoord : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.texcoord = TRANSFORM_TEX(input.texcoord, _MainTex);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 texSample = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.texcoord);
                half4 texColor = texSample * _Color * _ColIntense + _ColBright;
                half alpha = texSample.a * _Color.a;
                half3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.texcoord).rgb * _EmissionColor.rgb;

                float3 normalVS = normalize(TransformWorldToViewDir(normalize(input.normalWS)));
                float3 key = normalize(float3(-0.45, 0.6, 0.66));
                float wrap = saturate(dot(normalVS, key) * 0.5 + 0.5);
                float light = lerp(1.0, lerp(0.62, 1.1, wrap), saturate(_SS3DIconShade));

                return half4(texColor.rgb * light + emission, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
