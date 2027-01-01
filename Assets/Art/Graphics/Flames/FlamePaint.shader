Shader "SS3D/FlamePaint"
{
    // The look of every fire: the summed heat of all flames (FlameRendererFeature) turned into colour, from a thin deep
    // red through orange to a pale core. Thin heat is see-through and only glows; thick heat hides what is behind it.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Flame paint"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Content/Resources/Simple Toon/Shaders/StationEmission.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // Heat at which the colour is halfway to the core. Rising ever slower keeps orange in a thick fire.
            #define HALF_HEAT 1.0

            // Linear, by rising heat. The hot half passes 1, so bloom picks it out.
            static const int StopCount = 5;
            static const float StopAt[StopCount] = { 0.0, 0.25, 0.5, 0.75, 1.0 };
            static const half3 StopColour[StopCount] =
            {
                half3(0.30, 0.018, 0.001),
                half3(0.80, 0.085, 0.005),
                half3(1.30, 0.320, 0.022),
                half3(1.70, 0.800, 0.120),
                half3(2.20, 1.600, 0.650),
            };

            half4 Frag(Varyings input) : SV_Target
            {
                // Four taps smooth out the grain of the ray steps.
                float2 texel = _BlitTexture_TexelSize.xy;
                float sum = 0;
                [unroll]
                for (int tap = 0; tap < 4; tap++)
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, input.texcoord
                        + (float2(tap & 1, tap >> 1) - 0.5) * texel, 0).r * 0.25;
                float heat = sum / (sum + HALF_HEAT);
                half3 colour = StopColour[0];
                [unroll]
                for (int i = 1; i < StopCount; i++)
                    colour = lerp(colour, StopColour[i], smoothstep(StopAt[i - 1], StopAt[i], heat));
                colour *= 1.0h + Station_EmissionBoost() * 0.55h * smoothstep(0.24h, 0.63h, heat);
                return half4(colour * smoothstep(0.0, 0.36, heat), smoothstep(0.05, 0.6, heat) * 0.92);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
