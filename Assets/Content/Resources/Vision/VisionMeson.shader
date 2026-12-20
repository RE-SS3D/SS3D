Shader "Vision/VisionMeson"
{
    // fov.md §6a: the meson scanner picture. Walls and floors near the eye, drawn instanced by VisionMesonRenderPass into
    // a target of their own as one intensity: unlit (it ignores the room's light), dim, shaded by facing, with a faint
    // one-metre grid on floors and a brighter rim where a surface turns away. Both sides draw, so a mesh open at the top shows its inside, not a black hole. It
    // fades out over the last tile of reach.
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "VisionMeson"

            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // xyz = the eye at deck height, w = reach in metres (a square, as the tiles gathered are).
            float4 _MesonCenterReach;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half Frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 normal = normalize(input.normalWS) * (front ? 1.0 : -1.0);
                float3 toCamera = normalize(GetCameraPositionWS() - input.positionWS);

                // Facing: tops brightest, walls a step down, so a corridor reads as floor between walls.
                half shade = 0.10 + (0.12 * saturate(normal.y)) + (0.05 * abs(normal.x));

                // A faint tile grid on what faces up (tiles are one metre, centred on whole numbers).
                float2 cell = abs(frac(input.positionWS.xz + 0.5) - 0.5);
                float2 width = fwidth(input.positionWS.xz) * 1.2;
                half grid = (1.0 - min(min(smoothstep(0.0, width.x, cell.x), smoothstep(0.0, width.y, cell.y)), 1.0)) * saturate(normal.y);

                // Edges: where a surface turns away from the camera, as an outline would draw.
                half rim = pow(1.0 - saturate(abs(dot(normal, toCamera))), 3.0);

                // Fade over the last tile of reach, square like the tiles gathered.
                float2 offset = abs(input.positionWS.xz - _MesonCenterReach.xz);
                half fade = 1.0 - smoothstep(_MesonCenterReach.w - 1.0, _MesonCenterReach.w, max(offset.x, offset.y));

                // Kept dim, so the picture reads as a scan in the dark and not as lit floor; the grid and edges carry the shape.
                return saturate(shade + (0.30 * grid) + (0.35 * rim)) * fade;
            }
            ENDHLSL
        }
    }
}
