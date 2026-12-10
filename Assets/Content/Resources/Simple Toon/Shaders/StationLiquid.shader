// Floor liquid (FloorLiquidView.cs): a heightfield mesh, one per floor tile, whose vertices carry how deep the liquid is.
// The edge is cut where the depth runs out, wobbled by noise so a pool's outline is round and uneven rather than the
// cell grid's, and antialiased over one pixel of the depth's change. Thin liquid is lighter than deep, and may be a little
// see-through (blood isn't: lit floor showing through dark red turns it purple); the station lighting (StationFlatLighting.hlsl) shades it, and its highlights are cut
// hard, in each fixture's colour, the way the rest of the station is drawn: the mesh normals (the depth exaggerated)
// put them on the rounded rim, and a view held mostly toward straight down (_ViewSteady) keeps them from swimming
// across the pool as the camera turns. Where wind drives the liquid, the vertices carry how fast, and the depth is
// thinned in streaks drawn out along that run and moving with it, so a pool is seen to stream away.
Shader "SS3D/Station Liquid"
{
    Properties
    {
        [Header(Colour)][Space(5)]
        _Color ("Deep Colour", Color) = (0.24, 0.012, 0.008, 1)
        _ThinColor ("Thin Colour", Color) = (0.45, 0.028, 0.018, 1)
        _FullDepth ("Full Depth (m)", Range(0.0005, 0.02)) = 0.0035
        _Opacity ("Opacity", Range(0, 1)) = 1
        _ThinOpacity ("Thin Opacity", Range(0, 1)) = 1

        [Header(Edge)][Space(5)]
        _EdgeDepth ("Edge Depth (m)", Range(0.00005, 0.002)) = 0.001
        _EdgeNoise ("Edge Wobble", Range(0, 1)) = 0.5
        _NoiseScale ("Wobble Scale (per metre)", Range(1, 60)) = 9

        [Header(Wind)][Space(5)]
        _StreakDepth ("Streak Strength", Range(0, 1)) = 0.75
        _StreakScale ("Streak Scale (per metre)", Range(1, 60)) = 14
        _StreakLength ("Streak Length (m)", Range(0.02, 0.6)) = 0.3
        _StreakSpeed ("Streak Speed (times the liquid's)", Range(0, 6)) = 2
        _StreakFull ("Full At (m/s)", Range(0.05, 2)) = 0.5

        [Header(Highlight)][Space(5)]
        _GlossPower ("Tightness", Range(4, 1024)) = 400
        _HighlightCut ("Cut", Range(0.01, 1)) = 0.6
        _Gloss ("Strength", Range(0, 2)) = 0.3
        _ViewSteady ("Steady (view held toward straight down)", Range(0, 1)) = 0.8
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-100"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LiquidVert
            #pragma fragment LiquidFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "StationFlatLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _ThinColor;
                float _FullDepth;
                float _Opacity;
                float _ThinOpacity;
                float _EdgeDepth;
                float _EdgeNoise;
                float _NoiseScale;
                float _StreakDepth;
                float _StreakScale;
                float _StreakLength;
                float _StreakSpeed;
                float _StreakFull;
                float _GlossPower;
                float _HighlightCut;
                float _Gloss;
                float _ViewSteady;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 data : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 liquid : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings LiquidVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.liquid = input.data;
                return output;
            }

            float Liquid_Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Liquid_Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Liquid_Hash(cell);
                float b = Liquid_Hash(cell + float2(1.0, 0.0));
                float c = Liquid_Hash(cell + float2(0.0, 1.0));
                float d = Liquid_Hash(cell + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // Noise smeared along the run: streaks, with no frame of their own to swing about as the run turns.
            float Liquid_Smeared(float2 at, float2 along)
            {
                float sum = 0.0;
                for (int i = -2; i <= 2; i++)
                {
                    sum += Liquid_Noise((at + along * (_StreakLength * 0.25 * i)) * _StreakScale);
                }

                return saturate((sum * 0.2 - 0.5) * 2.6 + 0.5);
            }

            // How much of the depth is left between the streaks. Two copies ride the run, each put back to its start while
            // the other shows, so the streaks never shear apart where the run differs from place to place.
            float Liquid_Streaks(float2 at, float2 run)
            {
                float speed = length(run);
                float strength = saturate(speed / _StreakFull) * _StreakDepth;
                if (strength < 0.01)
                {
                    return 1.0;
                }

                float2 along = run / speed;
                const float period = 0.9;
                float beat = _Time.y / period + Liquid_Noise(at * 1.7);
                float first = frac(beat);
                float second = frac(beat + 0.5);
                float2 ride = run * (_StreakSpeed * period);
                float a = Liquid_Smeared(at - ride * (first - 0.5), along);
                float b = Liquid_Smeared(at - ride * (second - 0.5) + 7.3, along);
                return 1.0 - strength * (1.0 - lerp(a, b, abs(first * 2.0 - 1.0)));
            }

            half4 LiquidFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float depth = input.liquid.x * Liquid_Streaks(input.positionWS.xz, input.liquid.yz);

                // The edge: where the depth falls under a threshold that wobbles over the floor.
                float2 p = input.positionWS.xz * _NoiseScale;
                float wobble = Liquid_Noise(p) * 0.65 + Liquid_Noise(p * 2.7 + 17.0) * 0.35;
                float edge = _EdgeDepth * (1.0 + _EdgeNoise * (wobble * 2.0 - 1.0));
                float width = max(fwidth(depth), 1e-7);
                float coverage = saturate((depth - edge) / width + 0.5);
                clip(coverage - 0.004);

                float thick = saturate(depth / _FullDepth);
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                StationSurface surface;
                surface.albedo = lerp(_ThinColor.rgb, _Color.rgb, thick);
                surface.emission = 0.0;
                surface.normalWS = normalWS;
                surface.positionWS = input.positionWS;
                // The highlight is taken as if seen from mostly straight above, so it stays on the pool's rim by the
                // lights instead of sliding across the pool as the camera turns.
                surface.viewDirWS = normalize(lerp(viewDirWS, float3(0.0, 1.0, 0.0), _ViewSteady));
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;

                // The highlight, cut hard: where the lights' gloss passes the cut, a flat patch in their colour.
                half3 specular;
                half3 colour = Station_ShadeSpecular(surface, _GlossPower, specular);
                half level = max(specular.r, max(specular.g, specular.b));
                half cut = smoothstep(_HighlightCut, _HighlightCut + max(fwidth(level), 0.01), level);
                colour += specular / max(level, 0.001) * (cut * _Gloss);

                return half4(colour, coverage * lerp(_ThinOpacity, _Opacity, thick));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
