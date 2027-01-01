// A computer's idle monitor: a flipbook of whole frames, stepped by the clock, with no lighting (the tube gives off its
// own light). Nothing runs per frame outside the GPU, so a room of computers costs what a room of posters does.
// _MainTex is a sheet of _Columns x _Rows frames, left to right then down. It is drawn and saved from the UI bible
// (gameplay/console-screens.js), glow included. The afterglow is added here: the last frames fade out wherever they were
// brighter, as the SMES terminal's readings do.
// _EmissionColor is the monitor's brightness: ConsumerPowerVisual blacks it out when the machine loses power, and
// what is left is _BaseColor, the dark glass.
// Depth and normals come from the station passes in StationFlat.hlsl. No shadow caster, as URP's Unlit has none.
Shader "SS3D/Station Screen"
{
    Properties
    {
        [MainTexture] _MainTex ("Frames", 2D) = "black" {}
        [MainColor] _BaseColor ("Glass", COLOR) = (0.03,0.04,0.035,1)
        [HDR] _EmissionColor ("Brightness", COLOR) = (1,1,1,1)
        _Columns ("Columns", Float) = 4
        _Rows ("Rows", Float) = 4
        _FramesPerSecond ("Frames Per Second", Float) = 8
        _Afterglow ("Afterglow", Range(0, 1)) = 0.7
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

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _EmissionColor;
            float _Columns;
            float _Rows;
            float _FramesPerSecond;
            half _Afterglow;
        CBUFFER_END

        half4 Station_Albedo(float2 meshUV)
        {
            return _BaseColor;
        }
        ENDHLSL

        Pass
        {
            Name "Screen"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex StationForwardVertex
            #pragma fragment StationScreenFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "StationFlat.hlsl"

            // How many of the last frames still glow.
            #define AFTERGLOW_FRAMES 3

            half3 Station_ScreenFrame(float2 uv, float index)
            {
                float frames = _Columns * _Rows;
                index -= frames * floor(index / frames);
                float row = floor(index / _Columns);
                float2 cell = float2(index - row * _Columns, _Rows - 1.0 - row);
                // Half a texel in from the frame's edge, so its neighbour never shows.
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, (cell + clamp(uv, 0.004, 0.996)) / float2(_Columns, _Rows)).rgb;
            }

            half4 StationScreenFragment(StationVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float clock = _Time.y * _FramesPerSecond;
                float index = floor(clock);
                half3 picture = Station_ScreenFrame(input.uv, index);
                for (int back = 1; back <= AFTERGLOW_FRAMES; back++)
                {
                    half left = _Afterglow * (1.0 - (back - 1 + frac(clock)) / AFTERGLOW_FRAMES);
                    picture += max(Station_ScreenFrame(input.uv, index - back) - picture, 0.0) * left;
                }

                return half4(_BaseColor.rgb + Station_Emission(picture * _EmissionColor.rgb), 1.0);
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #define STATION_DEPTH_NORMALS_PASS
            #include "StationFlat.hlsl"
            ENDHLSL
        }
    }

    Fallback Off
}
