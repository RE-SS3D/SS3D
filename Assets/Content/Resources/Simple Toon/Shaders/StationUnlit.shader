// Station unlit: one flat colour, no lighting, like URP's Unlit, with the station's
// Doorway Clip (_DOORWAY_CLIP, see StationFlat.hlsl). Made for an airlock's door light,
// the strip along the top of each leaf: AirlockDoorLight and ConsumerPowerVisual tint
// _BaseColor through property blocks, and the strip slides into the wall with its leaf.
// Depth and normals come from the station passes in StationFlat.hlsl. No shadow caster,
// as URP's Unlit has none.
Shader "SS3D/Station Unlit"
{
    Properties
    {
        [MainColor] _BaseColor ("Color", COLOR) = (0,0,0,1)

        [Toggle(_DOORWAY_CLIP)] _DoorwayClip ("Doorway Clip (box set per door)", Float) = 0
        [HideInInspector] _DoorwayClipRow0 ("Doorway Box Row 0", Vector) = (0,0,0,0)
        [HideInInspector] _DoorwayClipRow1 ("Doorway Box Row 1", Vector) = (0,0,0,0)
        [HideInInspector] _DoorwayClipRow2 ("Doorway Box Row 2", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        // StationFlat.hlsl's passes with this shader's own inputs (its custom-input contract).
        #define STATION_CUSTOM_INPUT
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "StationEmission.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float4 _DoorwayClipRow0;
            float4 _DoorwayClipRow1;
            float4 _DoorwayClipRow2;
        CBUFFER_END

        half4 Station_Albedo(float2 meshUV)
        {
            return _BaseColor;
        }
        ENDHLSL

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex StationForwardVertex
            #pragma fragment StationUnlitFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local_fragment _DOORWAY_CLIP

            #include "StationFlat.hlsl"

            half4 StationUnlitFragment(StationVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                Station_DoorwayClip(input.positionWS);
                return half4(Station_Emission(_BaseColor.rgb), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex StationDepthOnlyVertex
            #pragma fragment StationDepthOnlyFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _DOORWAY_CLIP

            #include "StationFlat.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex StationDepthNormalsVertex
            #pragma fragment StationDepthNormalsFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _DOORWAY_CLIP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #define STATION_DEPTH_NORMALS_PASS
            #include "StationFlat.hlsl"
            ENDHLSL
        }
    }

    Fallback Off
}
