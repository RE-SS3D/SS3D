Shader "SS3D/Combat/BulletTracerHaze"
{
    Properties
    {
        _Distortion ("Distortion", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            // The opaque scene as drawn so far (every SS3D quality level keeps it); see-through things behind the haze are not in it.
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Distortion;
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
                // -1 at one edge of the line, 1 at the other.
                float across = clamp(input.uv.y * 2.0 - 1.0, -1.0, 1.0);
                // Which way "across the line" points on screen.
                float2 slope = float2(ddx(input.uv.y), ddy(input.uv.y));
                float2 outwards = slope / max(length(slope), 1e-6);
                // A lens: nothing along the middle or at the edge, most in between; a few % of the screen's height.
                // Ripples run back along it, so the air looks disturbed rather than like a glass rod.
                float ripple = 1.0 + 0.5 * sin(input.uv.x * 45.0 + _Time.y * 40.0);
                float bend = across * (1.0 - across * across) * ripple * _Distortion * 0.1 * _ScreenParams.y;
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS) - outwards * bend * (_ScreenParams.zw - 1.0);
                half edge = saturate((1.0 - abs(across)) * 3.0);
                return half4(SampleSceneColor(uv), edge * input.color.a);
            }
            ENDHLSL
        }
    }
}
