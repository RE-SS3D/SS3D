// The map editor's placement ghosts (ValidConstruction, InvalidConstruction, DeleteConstruction): a near-solid body in
// the ghost's colour, shaded from above so its shape reads like the object it stands for; a bright rim on the outline;
// lines on the tile edges it covers, so a floor or a rectangle shows its cells; dark stripes on a ghost that can't go
// there; and a dim outline where walls hide it. Its own light, so it reads the same in a dark room.
//
// Three passes, drawn in URP's pass order for each ghost: the outline behind walls (before the ghost writes depth),
// a depth-only pass, then the body against that depth, so only its front faces show and none show through each other.
Shader "SS3D/MapEditor/ConstructionGhost"
{
    Properties
    {
        _Color ("Colour", Color) = (0.36, 0.80, 1, 1)
        _Fill ("Body opacity", Range(0, 1)) = 0.88
        _Rim ("Rim strength", Range(0, 2)) = 0.8
        _RimPower ("Rim tightness", Range(0.5, 8)) = 3
        _Edge ("Tile edge strength", Range(0, 1)) = 0.5
        _EdgeWidth ("Tile edge width", Range(0.005, 0.1)) = 0.025
        _Hatch ("Stripes (can't go here)", Range(0, 1)) = 0
        _Hidden ("Opacity behind walls", Range(0, 1)) = 0.45
        _Pulse ("Rim pulse", Range(0, 0.5)) = 0.1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Fill;
            half _Rim;
            half _RimPower;
            half _Edge;
            half _EdgeWidth;
            half _Hatch;
            half _Hidden;
            half _Pulse;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            return output;
        }

        // Rim (silhouette) and tile-edge terms, 0..1.
        void Terms(Varyings input, float3 normal, out half rim, out half edge)
        {
            float3 toCamera = normalize(GetWorldSpaceViewDir(input.positionWS));
            rim = pow(saturate(1 - abs(dot(normal, toCamera))), _RimPower);

            // Tiles are centred on whole numbers, so their edges are at n + 0.5. A face lying on an edge plane (a wall's
            // end) would light up whole, so each axis only draws on faces that cross it.
            float2 fromCentre = abs(frac(input.positionWS.xz + 0.5) - 0.5);
            float2 toEdge = 0.5 - fromCentre;
            float2 blur = max(fwidth(input.positionWS.xz) * 1.5, 1e-4);
            float2 lines = 1 - smoothstep(_EdgeWidth, _EdgeWidth + blur, toEdge);
            lines *= float2(1 - abs(normal.x), 1 - abs(normal.z));
            edge = max(lines.x, lines.y);
        }

        // A slow, slight breath on the outline, so a ghost reads as live, not placed.
        half Pulse()
        {
            return 1 + _Pulse * sin(_Time.y * 4);
        }
        ENDHLSL

        // Where a wall or floor hides the ghost: a faint body and its outline.
        Pass
        {
            Name "GhostHidden"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Greater
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            half4 Frag(Varyings input) : SV_Target
            {
                half rim, edge;
                Terms(input, normalize(input.normalWS), rim, edge);
                half alpha = saturate(0.15 + rim * 1.2) * _Hidden * Pulse();
                return half4(lerp(_Color.rgb, 1, 0.25 * rim), alpha);
            }
            ENDHLSL
        }

        // Depth only, so the body below shows its front faces alone.
        Pass
        {
            Name "GhostDepth"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            half4 Frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Ghost"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            half4 Frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                half rim, edge;
                Terms(input, normal, rim, edge);

                // Its own light, from above and a little to one side: tops bright, sides a step darker, undersides dark.
                half wrap = dot(normal, normalize(float3(0.35, 1, 0.2))) * 0.5 + 0.5;
                half shade = 0.38 + 0.62 * wrap * wrap;
                half3 colour = _Color.rgb * shade;

                // Diagonal stripes, 0.2 wide in world space, darken a ghost that can't go there.
                float stripe = frac(dot(input.positionWS, float3(1, 1, 1)) * 2.5);
                float stripeBlur = max(fwidth(stripe) * 1.5, 1e-3);
                half hatch = _Hatch * smoothstep(0.5 - stripeBlur, 0.5 + stripeBlur, stripe);
                colour *= 1 - 0.55 * hatch;

                colour = lerp(colour, 1, saturate((rim * _Rim + edge * _Edge) * Pulse()) * 0.6);
                return half4(colour, saturate(_Fill + rim * _Rim * 0.5));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
