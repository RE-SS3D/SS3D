// The map editor's x-ray: what an object looks like while its layer is dimmed (TileLayerVisibilityService). Its tint is
// a property nothing else writes. The stock Unlit material it replaced took _BaseColor, which a door's light and a
// panel's indicators set per renderer in a property block (black when idle or off), so those pieces drew solid black
// through the x-ray whatever the dim colour was.
Shader "SS3D/MapEditor/XRayDim"
{
    Properties
    {
        _XRayDim ("X-ray tint", Color) = (0.85, 0.85, 0.85, 0.05)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "XRayDim"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _XRayDim;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target { return _XRayDim; }
            ENDHLSL
        }
    }
}
