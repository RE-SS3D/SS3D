Shader "Custom/Selection"
{
    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "SelectionPick"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back
            Blend Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Globals the pick pass sets before each draw (SelectionPickRendererFeature), so not in Properties, where the
            // material's value would win. The colour the object is picked by, already in the target's colour space.
            float4 _SelectionPickColor;
            // The doorway box of an airlock leaf's slot (DoorwayClipShader), so the part of the leaf that slid into
            // the wall can't be picked. Zero keeps everything.
            float4 _SelectionClipRow0;
            float4 _SelectionClipRow1;
            float4 _SelectionClipRow2;

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Same test as Station_DoorwayClip (StationFlat.hlsl).
                float4 doorwayPoint = float4(input.positionWS, 1.0);
                float3 inBox = abs(float3(dot(_SelectionClipRow0, doorwayPoint), dot(_SelectionClipRow1, doorwayPoint),
                    dot(_SelectionClipRow2, doorwayPoint)));
                clip(0.5 - max(inBox.x, max(inBox.y, inBox.z)));
                return _SelectionPickColor;
            }
            ENDHLSL
        }

        Pass
        {
            Name "SelectionPickTransparent"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite Off
            ZTest LEqual
            Cull Back
            Blend Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Globals the pick pass sets before each draw (SelectionPickRendererFeature), so not in Properties, where the
            // material's value would win. The colour the object is picked by, already in the target's colour space.
            float4 _SelectionPickColor;
            // The doorway box of an airlock leaf's slot (DoorwayClipShader), so the part of the leaf that slid into
            // the wall can't be picked. Zero keeps everything.
            float4 _SelectionClipRow0;
            float4 _SelectionClipRow1;
            float4 _SelectionClipRow2;

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Same test as Station_DoorwayClip (StationFlat.hlsl).
                float4 doorwayPoint = float4(input.positionWS, 1.0);
                float3 inBox = abs(float3(dot(_SelectionClipRow0, doorwayPoint), dot(_SelectionClipRow1, doorwayPoint),
                    dot(_SelectionClipRow2, doorwayPoint)));
                clip(0.5 - max(inBox.x, max(inBox.y, inBox.z)));
                return _SelectionPickColor;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
