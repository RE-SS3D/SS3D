// A printed picture lit from behind, such as the ad on a vending machine: unlit, a little out of focus because it stands
// behind the machine's glass, and brightest in the middle, where the lamp is.
// _EmissionColor is the lamp: ConsumerPowerVisual blacks it out when the machine loses power, and what is left is the
// picture times _BaseColor, dark.
// Depth and normals come from the station passes in StationFlat.hlsl. No shadow caster, as Station Screen has none.
Shader "SS3D/Station Backlit Ad"
{
    Properties
    {
        [MainTexture] _MainTex ("Picture (with mipmaps)", 2D) = "white" {}
        [MainColor] _BaseColor ("Unlit", COLOR) = (0.06,0.06,0.07,1)
        [HDR] _EmissionColor ("Lamp", COLOR) = (1,1,1,1)
        _Blur ("Blur (how far it spreads, as a share of the picture's height)", Range(0, 0.1)) = 0.03
        _Falloff ("Darker towards the edges", Range(0, 1)) = 0.35
        _LampArea ("Where the picture is: its middle (xy) and half size (zw), in UV", Vector) = (0.5,0.5,0.5,0.5)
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
            float4 _MainTex_TexelSize;
            half4 _BaseColor;
            half4 _EmissionColor;
            float4 _LampArea;
            float _Blur;
            half _Falloff;
        CBUFFER_END

        half4 Station_Albedo(float2 meshUV)
        {
            return _BaseColor;
        }
        ENDHLSL

        Pass
        {
            Name "Backlit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex StationForwardVertex
            #pragma fragment StationBacklitFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "StationFlat.hlsl"

            #define BACKLIT_TAPS 40
            #define BACKLIT_GOLDEN_ANGLE 2.39996323

            // A round, soft-edged (Gaussian) blur, as through frosted glass. The taps lie on a sunflower spiral, so they never
            // line up with the picture's texels, which shows as a low-resolution picture instead of a blurred one. Each reads
            // the mip whose texels are as far apart as the taps, so nothing falls between them; from afar the mip the hardware
            // would pick is coarser, and is used instead.
            half3 Station_Blurred(float2 uv)
            {
                float radius = _Blur * _MainTex_TexelSize.w;
                float2 across = ddx(uv) * _MainTex_TexelSize.zw;
                float2 down = ddy(uv) * _MainTex_TexelSize.zw;
                float seen = 0.5 * log2(max(max(dot(across, across), dot(down, down)), 1.0));
                float apart = radius * sqrt(PI / BACKLIT_TAPS);
                float mip = max(log2(max(apart, 1.0)), seen);

                float2 turn;
                sincos(BACKLIT_GOLDEN_ANGLE, turn.x, turn.y);
                float2 direction = float2(1.0, 0.0);
                half3 sum = 0.0;
                half weights = 0.0;
                for (int i = 0; i < BACKLIT_TAPS; i++)
                {
                    // The square of how far out the tap is: even steps of it spread the taps evenly over the disc.
                    float out2 = (i + 0.5) / BACKLIT_TAPS;
                    half weight = exp(-3.0 * out2);
                    float2 tap = uv + direction * sqrt(out2) * radius * _MainTex_TexelSize.xy;
                    // Nothing is lit past the picture's edge, so that is soft too.
                    float2 past = abs(tap - _LampArea.xy) - _LampArea.zw;
                    half lit = step(max(past.x, past.y), 0.0);
                    sum += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, tap, mip).rgb * weight * lit;
                    weights += weight;
                    direction = float2(direction.x * turn.y - direction.y * turn.x, direction.x * turn.x + direction.y * turn.y);
                }

                return sum / weights;
            }

            half4 StationBacklitFragment(StationVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 fromLamp = (input.uv - _LampArea.xy) / max(_LampArea.zw, 0.001);
                half lamp = 1.0 - _Falloff * saturate(dot(fromLamp, fromLamp) * 0.5);
                half3 picture = Station_Blurred(input.uv);
                return half4(picture * _BaseColor.rgb + Station_Emission(picture * _EmissionColor.rgb * lamp), 1.0);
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
