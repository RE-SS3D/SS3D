// Station glass: palette-tinted and never quite uniform (waves, smudges, a faint thin-film sheen), with a glow where it meets its frame and fixture glints. The look and why
// it is two passes: StationGlass.hlsl. Replaces STTransparent, the flat 11 % film.
Shader "SS3D/Station Glass"
{
    Properties
    {
        _MainTex ("Palette", 2D) = "white" {}

        [Header(Tint)][Space(5)]
        _Color ("Colour (alpha = film)", COLOR) = (1,1,1,0.12)
        _TintStrength ("Tint Strength", Range(0,1)) = 0.55
        _Dim ("Dim Behind", Range(0,0.6)) = 0.16

        [Header(Edge)][Space(5)]
        _EdgePower ("Falloff", Range(0.5,8)) = 4
        _EdgeFilm ("Film", Range(0,1)) = 0.2
        _EdgeGlow ("Glow", Range(0,3)) = 0.3

        [Header(Corner lines)][Space(5)]
        _EdgeLine ("Strength (thin lines along every border and crease; 0 = off)", Range(0,3)) = 0
        _EdgeLineWidth ("Width (pixels)", Range(0.5,6)) = 2
        _EdgeLit ("Lit in the dark (0 = follows the room light)", Range(0,1)) = 0.6

        [Header(Contact)][Space(5)]
        _ContactWidth ("Width", Range(0.01,0.5)) = 0.22
        _ContactGlow ("Glow", Range(0,3)) = 1.6

        [Header(Variation)][Space(5)]
        _WobbleScale ("Scale (patterns per metre)", Range(0.2,4)) = 0.9
        _Wobble ("Waviness", Range(0,1)) = 0.3
        _Smudge ("Smudge", Range(0,1)) = 0.3
        _Streaks ("Vertical Streaks", Range(0,1)) = 0
        _Iridescence ("Iridescence", Range(0,1)) = 0.1
        _Pebbles ("Pebbled (hammered glass)", Range(0,1)) = 0
        _PebbleScale ("Pebble cells per metre", Range(1,12)) = 4
        _Reflect ("Fake Ceiling Reflection", Range(0,2)) = 0.8

        [Header(Rim)][Space(5)]
        _RimGlow ("Rim Glow (the glass edge where a frame overlaps it)", Range(0,3)) = 1

        [Header(Inside the glass)][Space(5)]
        _Slab ("Slab thickness (things inside it stay clear)", Range(0,0.6)) = 0

        [Header(Layering)][Space(5)]
        // Equal + IncrementSaturate: one glass layer per pixel, so panes over panes don't stack. Always + Keep: a small glass
        // object (a beaker) that draws over other glass instead of vanishing behind a glass table, and leaves the count alone.
        [Enum(UnityEngine.Rendering.CompareFunction)] _GlassStencilComp ("Layer test (Equal = one layer per pixel; Always = over other glass)", Float) = 3
        [Enum(UnityEngine.Rendering.StencilOp)] _GlassStencilPass ("Layer count (IncrementSaturate; Keep with Always)", Float) = 3

        [Header(Glints)][Space(5)]
        _GlintStrength ("Strength", Range(0,4)) = 0.6
        _GlintPower ("Tightness", Range(4,512)) = 90

        [Header(Emission)][Space(5)]
        _EmissionMap ("Emission Map", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission Color", COLOR) = (0,0,0,0)

        [Toggle(_DOORWAY_CLIP)] _DoorwayClip ("Doorway Clip (box set per door)", Float) = 0
        [HideInInspector] _DoorwayClipRow0 ("Doorway Box Row 0", Vector) = (0,0,0,0)
        [HideInInspector] _DoorwayClipRow1 ("Doorway Box Row 1", Vector) = (0,0,0,0)
        [HideInInspector] _DoorwayClipRow2 ("Doorway Box Row 2", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "Transmit"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend DstColor Zero
            ZWrite Off
            ZTest LEqual
            Cull Back

            // One glass layer per pixel: bits 0-1 count the layers drawn. This pass draws on 0 and
            // makes it 1; Surface then draws on that 1 and makes it 2, so a second pane over the
            // same pixel skips both passes, in whichever order URP runs them.
            // A material with _GlassStencilComp Always (vessel glass) draws whatever the count and leaves it.
            Stencil
            {
                Ref 0
                ReadMask 3
                WriteMask 3
                Comp [_GlassStencilComp]
                Pass [_GlassStencilPass]
            }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Glass_Vert
            #pragma fragment Glass_FragTransmit
            #pragma shader_feature_local_fragment _DOORWAY_CLIP
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "StationGlass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Surface"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            Stencil
            {
                Ref 1
                ReadMask 3
                WriteMask 3
                Comp [_GlassStencilComp]
                Pass [_GlassStencilPass]
            }

            HLSLPROGRAM
            // 4.0 for the geometry stage that draws the corner lines (Glass_Geom).
            #pragma target 4.0
            #pragma vertex Glass_Vert
            #pragma geometry Glass_Geom
            #pragma fragment Glass_FragSurface
            #pragma shader_feature_local_fragment _DOORWAY_CLIP

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "StationGlass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ColorMask 0
            ZWrite On

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _DOORWAY_CLIP

            #include "StationGlassInput.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            #if defined(_DOORWAY_CLIP)
                float3 positionWS : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            #if defined(_DOORWAY_CLIP)
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            #endif
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_Target
            {
            #if defined(_DOORWAY_CLIP)
                Glass_DoorwayClip(input.positionWS);
            #endif
                return 0.0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex GlassShadowVertex
            #pragma fragment GlassShadowFragment

            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _DOORWAY_CLIP

            #include "StationGlassInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"

            // URP's shadow caster (its bias and clamping, GetShadowPositionHClip), carrying the world
            // position the Doorway Clip needs.
            struct GlassShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            #if defined(_DOORWAY_CLIP)
                float3 positionWS : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            GlassShadowVaryings GlassShadowVertex(Attributes input)
            {
                GlassShadowVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = GetShadowPositionHClip(input);
            #if defined(_DOORWAY_CLIP)
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            #endif
                return output;
            }

            half4 GlassShadowFragment(GlassShadowVaryings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
            #if defined(_DOORWAY_CLIP)
                Glass_DoorwayClip(input.positionWS);
            #endif
                return 0;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
