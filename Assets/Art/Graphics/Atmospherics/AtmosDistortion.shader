Shader "Custom/AtmosDistortion"
{
    Properties
    {
        _AtmosDistortionStrength ("Distortion Strength", Float) = 0.02
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "AtmosDistortion"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex AtmosVert
            #pragma fragment AtmosDistortionFrag

            #include "AtmosCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

            TEXTURE2D_X(_BlitTexture);
            float _AtmosPlayerHaze;
            float _AtmosPlayerHazeScale;
            float _AtmosPlayerHazeSpeed;

            // Heat haze over the player's whole view (Scorching): ripples that drift up the screen.
            float2 AtmosPlayerHazeOffset(float2 uvScreen)
            {
                if (_AtmosPlayerHaze <= 0.0)
                    return 0.0;

                float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
                float2 p = float2(uvScreen.x * aspect, uvScreen.y) * _AtmosPlayerHazeScale;
                float t = _Time.y * _AtmosPlayerHazeSpeed;
                float nx = AtmosDistortionNoise(p + float2(0.0, -t))
                    + 0.5 * AtmosDistortionNoise(p * 2.3 + float2(5.2, -t * 1.7));
                float ny = AtmosDistortionNoise(p + float2(13.7, -t * 1.3))
                    + 0.5 * AtmosDistortionNoise(p * 2.1 + float2(9.4, -t * 2.1));
                return (float2(nx, ny) / 1.5 * 2.0 - 1.0) * _AtmosPlayerHaze;
            }

            half4 AtmosDistortionFrag(AtmosVaryings input) : SV_Target
            {
                float2 uvScreen = input.uv;
                float2 uvSample = uvScreen;
#if UNITY_UV_STARTS_AT_TOP
                uvSample.y = 1.0 - uvSample.y;
#endif

                // The player's haze moves the whole image first; the world shimmer works on top of it.
                uvSample = clamp(uvSample + AtmosPlayerHazeOffset(uvScreen), 0.0, 1.0);
                float depth = SampleSceneDepth(uvSample);
                bool isSky = depth <= 0.0;
                float3 centerColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uvSample).rgb;
                float2 distortion = AtmosEvaluateDistortionOffset(uvScreen, depth, isSky);
                if (length(distortion) <= 1e-5)
                    return half4(centerColor, 1.0);

                float2 distortedUV = clamp(uvSample + distortion, 0.0, 1.0);
                float3 distortedColor = SAMPLE_TEXTURE2D_X(
                    _BlitTexture,
                    sampler_LinearClamp,
                    distortedUV).rgb;

                // Heat shimmer should warp bright fire, not pull in black border/background pixels.
                float centerLum = dot(centerColor, float3(0.299, 0.587, 0.114));
                float distortedLum = dot(distortedColor, float3(0.299, 0.587, 0.114));
                float3 sceneColor = distortedLum < centerLum * 0.82 ? centerColor : distortedColor;

                return half4(sceneColor, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
