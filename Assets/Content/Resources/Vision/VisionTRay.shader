Shader "Vision/VisionTRay"
{
    // fov.md §6b: the T-ray scanner's picture. Cable, pipes and disposal under the floor near the eye, drawn instanced
    // by VisionTRayRenderPass into the camera colour in their own palette colours (/tg/ t_ray_scan): their real 3D
    // shape, seen through the floor as an x-ray, a ghostly body with bright edges. Against the camera depth, a run shows
    // through what lies just over it (the floor) and fades out behind anything deeper in front (a wall, a crate), and it
    // fades out round the eye before the edge of the tiles gathered. The vision composite after it blacks out what is
    // out of sight.
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "VisionTRay"

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            // The eye at deck height (xyz) and how far the picture reaches round it in metres (w).
            float4 _TRayCenterReach;

            // One colour per draw: the pass sets it from the source material for each batch.
            float4 _Color;

            // How far behind the nearest surface a run still shows, in metres of view depth: enough for a floor tile
            // over it at a low camera, short of a wall's thickness and the room behind it.
            static const float ShowThrough = 0.35;
            static const float HideBehind = 0.9;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                // Hidden behind what stands deeper in front of it than the floor.
                float2 screenUV = input.positionCS.xy / _ScaledScreenParams.xy;
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float runDepth = -TransformWorldToView(input.positionWS).z;
                half through = 1.0 - smoothstep(ShowThrough, HideBehind, runDepth - sceneDepth);

                // Round, soft edge over the last tile and a half of reach.
                float distance = length(input.positionWS.xz - _TRayCenterReach.xz);
                half fade = 1.0 - smoothstep(_TRayCenterReach.w - 1.5, _TRayCenterReach.w, distance);

                half visible = through * fade;
                clip(visible - 0.002);

                // X-ray: a faint body, edges glowing where the surface turns away from the camera.
                float3 normal = normalize(input.normalWS);
                float3 toCamera = normalize(GetCameraPositionWS() - input.positionWS);
                half rim = pow(1.0 - saturate(abs(dot(normal, toCamera))), 2.0);
                half3 albedo = (SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * _Color).rgb;
                half3 color = albedo * (0.9 + (0.8 * rim)) + (rim * 0.2);
                half alpha = (0.5 + (0.45 * rim)) * visible;
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
