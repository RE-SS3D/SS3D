// The lights set into a floor vent or scrubber (atmospherics.md): a light running round the housing, or rings pulled in
// to its middle, stepped by the clock, with no lighting. Nothing runs per frame outside the GPU: AtmosPortLights swaps
// one shared material per state, so every vent that blows shares one, and they batch.
// The mesh UVs lie flat over the housing, (0.5, 0.5) in its middle (Tools/export_vent_scrubber.py), so the patterns are
// drawn from the angle round it and the distance out from it whatever shape the light faces are.
// _HeadColor leads the lit stretch and _LightColor follows it, then dies away over _Trail like the glow of an old screen's
// phosphor. _RestColor is the glass everywhere else. _SideColor blinks over it on the two sides across from each other, left and right of the pipe.
// Depth and normals come from the station passes in StationFlat.hlsl. No shadow caster, as URP's Unlit has none.
Shader "SS3D/Station Port Light"
{
    Properties
    {
        [HDR] _RestColor ("Glass", COLOR) = (0.01,0.012,0.016,1)
        [HDR] _LightColor ("Light", COLOR) = (0.03,0.19,0.92,1)
        [HDR] _HeadColor ("Light's Head", COLOR) = (0.08,0.27,1,1)

        [Header(Pattern)]
        [Enum(Still, 0, RunsRound, 1, PullsIn, 2)] _Pattern ("Pattern", Float) = 0
        [Toggle] _Square ("Runs Round a Square", Float) = 0
        [Toggle] _Clockwise ("Clockwise", Float) = 0
        _Period ("Seconds per Lap or Pull", Float) = 0.78
        _Count ("Lights at Once", Float) = 1
        _Length ("Lit Share", Range(0, 1)) = 0.14
        _Trail ("Afterglow (share, after the lit one)", Range(0, 1)) = 0.5
        _HeadShare ("Head's Share of the Light", Range(0, 1)) = 0.3
        _PullFrom ("Pull Starts (share of the half width)", Range(0, 1.5)) = 1
        _PullTo ("Pull Ends (share of the half width)", Range(0, 1)) = 0.2

        [Header(Sides)]
        [HDR] _SideColor ("Side Light", COLOR) = (0,0,0,1)
        _SideHalfLength ("Side Light's Half Length (0 is none)", Range(0, 1)) = 0
        _SideBlink ("Side Light's Seconds Lit, then Dark", Float) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry-2" // Before the lid that hides the floor over them: StationFloorInset.shader.
        }

        HLSLINCLUDE
        // StationFlat.hlsl's passes with this shader's own inputs (its custom-input contract).
        #define STATION_CUSTOM_INPUT
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "StationEmission.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _RestColor;
            half4 _LightColor;
            half4 _HeadColor;
            half4 _SideColor;
            float _Pattern;
            float _Square;
            float _Clockwise;
            float _Period;
            float _Count;
            float _Length;
            float _Trail;
            float _HeadShare;
            float _PullFrom;
            float _PullTo;
            float _SideHalfLength;
            float _SideBlink;
        CBUFFER_END

        half4 Station_Albedo(float2 meshUV)
        {
            return _RestColor;
        }
        ENDHLSL

        Pass
        {
            Name "PortLight"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex StationForwardVertex
            #pragma fragment StationPortLightFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "StationFlat.hlsl"

            // How far round the middle a point is, 0 to 1 counter-clockwise from +X.
            float PortLight_TurnRound(float2 p)
            {
                return frac(atan2(p.y, p.x) / TWO_PI);
            }

            // The same along a square's sides, so that a light keeps its pace past the corners.
            float PortLight_TurnSquare(float2 p)
            {
                float2 a = max(abs(p), 1e-5);
                float turn = a.x >= a.y
                    ? (p.x > 0.0 ? 0.0 : 0.5) + p.y / (p.x > 0.0 ? a.x : -a.x) * 0.125
                    : (p.y > 0.0 ? 0.25 : 0.75) - p.x / (p.y > 0.0 ? a.y : -a.y) * 0.125;
                return frac(turn);
            }

            // What is left of the light at a point: 1 along the lit stretch, then the afterglow, which dies away fast at
            // first and slowly at the end and is out where the trail ends.
            float PortLight_Glow(float behind, float soft)
            {
                const float Out = 0.0183; // exp(-4)
                float after = saturate((behind - _Length) / max(_Trail, 1e-3));
                return _Trail > 0.0 ? (exp(-4.0 * after) - Out) / (1.0 - Out) : saturate((_Length - behind) / soft);
            }

            half4 StationPortLightFragment(StationVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // -1 to 1 across the housing.
                float2 p = input.uv * 2.0 - 1.0;
                float clock = _Time.y / max(_Period, 1e-3);

                // How far the point lies behind the nearest light ahead of it: 0 at the head, 1 at the next head.
                float behind = 1.0;
                if (_Pattern > 1.5)
                {
                    float way = (_PullFrom - length(p)) / max(_PullFrom - _PullTo, 1e-3);
                    behind = frac((clock - way) * _Count);
                }
                else if (_Pattern > 0.5)
                {
                    float turn = _Square > 0.5 ? PortLight_TurnSquare(p) : PortLight_TurnRound(p);
                    behind = frac((clock - (_Clockwise > 0.5 ? 1.0 - turn : turn)) * _Count);
                }

                // Edges a pixel wide, however far the camera is. The width comes from p, as behind jumps at the head.
                half3 color = _RestColor.rgb;
                float soft = max(fwidth(p.x) + fwidth(p.y), 1e-4) * (_Pattern > 1.5 ? 1.0 : 0.125) * _Count;
                if (_Pattern > 0.5)
                {
                    float lit = PortLight_Glow(behind, soft) * saturate(behind / soft);
                    float head = saturate((_Length * _HeadShare - behind) / soft);
                    color = lerp(color, lerp(_LightColor.rgb, _HeadColor.rgb, head), lit);
                }
                else
                {
                    color = _LightColor.rgb;
                }

                bool blinks = frac(_Time.y / max(2.0 * _SideBlink, 1e-3)) < 0.5;
                if (blinks && abs(p.x) > abs(p.y))
                {
                    color = lerp(color, _SideColor.rgb, saturate((_SideHalfLength - abs(p.y)) / max(fwidth(p.y), 1e-4)));
                }

                return half4(Station_Emission(color), 1.0);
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
