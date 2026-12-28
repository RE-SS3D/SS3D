// The lid over a device that sits in the floor (a vent, a scrubber): no colour, only depth, so the floor behind it isn't
// drawn and the device shows in the hole. Nothing is cut out of the floor's mesh. It goes by drawing order (tile.md):
// the device first (its housing's material and StationPortLight are at Geometry-2), then this, then the floors.
// No depth or normals pass: the depth texture keeps the whole floor there, so occlusion and decals see it as flat.
Shader "SS3D/Station Floor Inset"
{
    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry-1"
        }

        Pass
        {
            Name "Lid"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex LidVertex
            #pragma fragment LidFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct LidAttributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 LidVertex(LidAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.positionOS.xyz);
            }

            half4 LidFragment() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
