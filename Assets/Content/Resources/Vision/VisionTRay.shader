Shader "Vision/VisionTRay"
{
    // fov.md §6b: the T-ray scanner's picture. Cable, pipes and disposal under the floor near the eye, drawn instanced
    // by VisionTRayRenderPass into the camera colour at half opacity in their own palette colours (/tg/ t_ray_scan,
    // alpha 128). Each is laid flat just over the floor's top and depth tested there, so a person, a crate or a wall
    // still hides it, and the vision composite after it blacks out whatever is out of sight.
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
            ZTest LEqual
            Cull Off
            Offset -1, -1

            // Flattened, a run's own triangles overlap: each pixel takes the first one only, so the picture stays even.
            // Bit 7 is clear of the glass layer count (bits 0-1, rendering.md).
            Stencil
            {
                Ref 128
                ReadMask 128
                WriteMask 128
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            float _TRayFloorHeight;

            // One colour per draw: the pass sets it from the source material for each batch.
            float4 _Color;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS.y = _TRayFloorHeight;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * _Color;
                return half4(albedo.rgb, 0.5);
            }
            ENDHLSL
        }
    }
}
