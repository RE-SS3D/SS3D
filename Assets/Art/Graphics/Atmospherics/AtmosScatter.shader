Shader "Custom/AtmosScatter"
{
    Properties
    {
        _AtmosScatterColor ("Scatter Color", Color) = (0.65, 0.7, 0.75, 1)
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
            Name "AtmosScatter"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex AtmosVert
            #pragma fragment AtmosFrag

            // AtmosCommon pulls in core Core.hlsl/Common.hlsl (which define the SAMPLER macro).
            // GlobalSamplers.hlsl (sampler_LinearClamp) must come after so SAMPLER is already defined.
            #include "AtmosCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"
            // The opaque-only copy (URP's opaque texture) for the floor-light taps below.
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            // Scene color copied into this texture by the render feature before the scatter draw.
            TEXTURE2D_X(_BlitTexture);

            half4 AtmosFrag(AtmosVaryings input) : SV_Target
            {
                // uvScreen: NDC-aligned (bottom-left origin), used for world-space reconstruction.
                // uvSample: texture-space, flipped on platforms whose render textures start at top.
                float2 uvScreen = input.uv;
                float2 uvSample = uvScreen;
#if UNITY_UV_STARTS_AT_TOP
                uvSample.y = 1.0 - uvSample.y;
#endif

                float3 sceneColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uvSample).rgb;

                float depth = SampleSceneDepth(uvSample);
                bool isSky = (_AtmosDebugView == 0) && (depth <= 0.0);

                float3 worldPos = isSky
                    ? AtmosComputeWorldPosition(uvScreen, 0.0)
                    : AtmosComputeWorldPositionFromDepth(uvScreen, depth);

                // In debug views, project onto the tile plane so mask lookup is stable and
                // independent of whichever surface wrote depth (floors/plenum tops/wall tops).
                float3 debugWorldPos = worldPos;
                if (_AtmosDebugView != 0)
                    debugWorldPos.xz = AtmosComputeWorldXZOnPlane(uvScreen, 0.0);

                float4 debugColor = AtmosDebugColor(debugWorldPos);
                if (debugColor.a >= 0.0)
                    return half4(lerp(sceneColor, debugColor.rgb, debugColor.a), 1.0);

                float gasFog;
                float compFog;
                float3 compTint;
                // How lit the floor under this pixel is: eight taps around it, counting only those that land on the
                // floor (by depth), so a person or a crate doesn't light the fog round it in a bright halo. With no
                // floor tap (a pixel deep inside a body or a crate), a neutral level. The taps read the opaque copy:
                // a transparent (a ghost) writes no depth, so its taps pass as floor, and read from the full scene
                // its bright rim lit the fog round it in offset copies of itself.
                float lightSum = 0.0;
                float lightTaps = 0.0;
                [unroll]
                for (int tap = 0; tap < 8; tap++)
                {
                    float angle = tap * 0.785398 + 0.39;
                    float2 tapScreen = uvScreen + float2(cos(angle) * 0.02, sin(angle) * 0.032);
                    float2 tapUv = tapScreen;
#if UNITY_UV_STARTS_AT_TOP
                    tapUv.y = 1.0 - tapUv.y;
#endif
                    float tapDepth = SampleSceneDepth(tapUv);
                    float3 tapWorld = AtmosComputeWorldPositionFromDepth(tapScreen, tapDepth);
                    if (tapDepth > 0.0 && tapWorld.y < 0.12)
                    {
                        lightSum += dot(SampleSceneColor(tapUv), float3(0.2126, 0.7152, 0.0722));
                        lightTaps += 1.0;
                    }
                }

                float poolLight = lightTaps > 0.0 ? clamp(sqrt(lightSum / lightTaps) * 1.6, 0.35, 1.6) : 1.0;

                AtmosEvaluateScatter(uvScreen, depth, isSky, poolLight, gasFog, compFog, compTint);

                float3 afterGas = sceneColor * (1.0 - gasFog) + _AtmosScatterColor.rgb * gasFog;
                float3 result = afterGas * (1.0 - compFog) + compTint * compFog;

                return half4(result, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
