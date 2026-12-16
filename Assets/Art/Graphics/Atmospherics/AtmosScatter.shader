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

            // Scene color copied into this texture by the render feature before the scatter draw.
            TEXTURE2D_X(_BlitTexture);
            TEXTURE2D_X(_AtmosFloorLight);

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
                // How lit the floor under this pixel is, from the blurred map of the passes below. Deep inside a body or
                // a crate, out of reach of any floor, a neutral level.
                float2 floorLight = SAMPLE_TEXTURE2D_X(_AtmosFloorLight, sampler_LinearClamp, uvSample).rg;
                float lit = clamp(sqrt(floorLight.r / max(floorLight.g, 1e-4)) * 1.6, 0.35, 1.6);
                float poolLight = lerp(1.0, lit, saturate(floorLight.g * 20.0));

                AtmosEvaluateScatter(uvScreen, depth, isSky, poolLight, gasFog, compFog, compTint);

                float3 afterGas = sceneColor * (1.0 - gasFog) + _AtmosScatterColor.rgb * gasFog;
                float3 result = afterGas * (1.0 - compFog) + compTint * compFog;

                return half4(result, 1.0);
            }
            ENDHLSL
        }

        // The light on the floor, for gas that lies on it: a small map (AtmosRendererFeature.FloorLightHeight rows) of
        // brightness and of how much of each texel is floor, then blurred. Small and blurred, so nothing bright on the
        // floor shows in the fog as a copy of itself; a few fixed taps per pixel drew a vent's lamp once per tap.
        Pass
        {
            Name "AtmosFloorLight"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex AtmosVert
            #pragma fragment FloorLightFrag

            #include "AtmosCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"
            // URP's opaque-only copy: a transparent (a ghost) writes no depth, so it would pass as floor.
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            // Higher than this is a body, a crate or a wall, not the floor the gas lies on.
            #define FLOOR_TOP 0.12

            float4 _AtmosFloorLightTexel;

            half4 FloorLightFrag(AtmosVaryings input) : SV_Target
            {
                float light = 0.0;
                float onFloor = 0.0;
                [unroll]
                for (int i = 0; i < 16; i++)
                {
                    float2 cell = (float2(i % 4, i / 4) - 1.5) * 0.25;
                    float2 tapScreen = input.uv + cell * _AtmosFloorLightTexel.xy;
                    float2 tapUv = tapScreen;
#if UNITY_UV_STARTS_AT_TOP
                    tapUv.y = 1.0 - tapUv.y;
#endif
                    float depth = SampleSceneDepth(tapUv);
                    if (depth <= 0.0 || AtmosComputeWorldPositionFromDepth(tapScreen, depth).y >= FLOOR_TOP)
                        continue;

                    // A lamp or a glowing crystal counts for no more than a brightly lit floor.
                    light += min(dot(SampleSceneColor(tapUv), float3(0.2126, 0.7152, 0.0722)), 1.0);
                    onFloor += 1.0;
                }

                return half4(light / 16.0, onFloor / 16.0, 0.0, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "AtmosFloorLightBlur"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex AtmosVert
            #pragma fragment FloorLightBlurFrag

            #include "AtmosCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

            TEXTURE2D_X(_BlitTexture);
            float4 _AtmosFloorLightTexel;

            half4 FloorLightBlurFrag(AtmosVaryings input) : SV_Target
            {
                float2 uv = input.uv;
#if UNITY_UV_STARTS_AT_TOP
                uv.y = 1.0 - uv.y;
#endif
                float2 sum = 0.0;
                float total = 0.0;
                [unroll]
                for (int y = -3; y <= 3; y++)
                {
                    [unroll]
                    for (int x = -3; x <= 3; x++)
                    {
                        float weight = exp(-(x * x + y * y) / 4.5);
                        sum += weight * SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(x, y) * _AtmosFloorLightTexel.xy).rg;
                        total += weight;
                    }
                }

                return half4(sum / total, 0.0, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
