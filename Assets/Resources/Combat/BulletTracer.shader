Shader "SS3D/Combat/BulletTracer"
{
    Properties
    {
        _Softness ("Edge softness", Range(0, 1)) = 0.3
        _Hollow ("Rim only", Range(0, 1)) = 0
        _Brightness ("Brightness", Range(1, 8)) = 1
    }
    SubShader
    {
        // After the heat haze (BulletTracerHaze), which redraws what is behind it and would cover the line.
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" }
        Pass
        {
            // Over what is behind it, not added to it: the line is the colour picked on the gun, on a dark floor or a light one.
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Softness;
                float _Hollow;
                float _Brightness;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                // 0 along the middle of the line, 1 at its edges.
                half across = saturate(abs(input.uv.y * 2.0 - 1.0));
                half edge = saturate((1.0 - across) / max(_Softness, 0.02));
                half rim = lerp(1.0, across * across, _Hollow);
                return half4(input.color.rgb * _Brightness, input.color.a * edge * rim);
            }
            ENDHLSL
        }
    }
}
