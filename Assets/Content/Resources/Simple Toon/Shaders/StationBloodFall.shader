// A burst body's blood (BloodFall.cs): the body's own meshes, as it stood, in blood. It hangs for a beat in the body's
// shape, then comes down in strands that let go at slightly different times; holes open in it on the way; on the floor it
// runs outwards and thins away, where the floor liquid takes over. All of it is worked out here from the seconds since the
// burst, so nothing is simulated. Opaque, in the pools' colours, lit like the station
// (StationFlatLighting.hlsl) with the pools' hard-cut highlight. Drawn with the transparents, after the pools, because it
// isn't in the depth prepass; it writes depth, so it hides its own far side.
Shader "SS3D/Station Blood Fall"
{
    Properties
    {
        [Header(Colour)][Space(5)]
        _Color ("Deep Colour", Color) = (0.24, 0.012, 0.008, 1)
        _ThinColor ("Thin Colour", Color) = (0.45, 0.028, 0.018, 1)

        [Header(Falling)][Space(5)]
        _ClumpScale ("Strands (per metre)", Range(1, 20)) = 4
        _Swell ("Swell (m)", Range(0, 0.1)) = 0.012
        _Drift ("Drift Outwards (m/s)", Range(0, 3)) = 0.35
        _Run ("Run On The Floor (m)", Range(0, 2)) = 0.45

        [Header(Tearing)][Space(5)]
        _TearScale ("Holes (per metre)", Range(1, 60)) = 10
        _Tear ("Torn When It Lands", Range(0, 1)) = 0.7
        _Strands ("Drawn Out Downwards (times)", Range(1, 8)) = 6

        [Header(Highlight)][Space(5)]
        _GlossPower ("Tightness", Range(4, 1024)) = 90
        _HighlightCut ("Cut", Range(0.01, 1)) = 0.5
        _Gloss ("Strength", Range(0, 2)) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-90"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex FallVert
            #pragma fragment FallFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "StationFlatLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _ThinColor;
                float _ClumpScale;
                float _Swell;
                float _Drift;
                float _Run;
                float _TearScale;
                float _Tear;
                float _Strands;
                float _GlossPower;
                float _HighlightCut;
                float _Gloss;
            CBUFFER_END

            // Set per body (BloodFall.cs). The body's middle (xyz, world) and the height of the floor under it (w).
            float4 _FallMiddle;
            // x seconds since the burst; y the latest a strand lets go; z seconds it takes to thin away on the floor; w a seed.
            float4 _Fall;
            // How much of its blood the body still had, 0..1: one that bled out is in tatters from the start.
            float _FallShare;

            // The station's gravity, as Unity's physics has it.
            #define FALL_GRAVITY 9.81

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                // Where on the body it was: the holes stay put in the blood as it falls.
                float3 standing : TEXCOORD2;
                // x how far it has come down, 0..1; y how long it has been on the floor, 0..1 of its run-out.
                float2 gone : TEXCOORD3;
            };

            float Fall_Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Fall_Noise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                float3 u = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(lerp(Fall_Hash(i), Fall_Hash(i + float3(1, 0, 0)), u.x),
                         lerp(Fall_Hash(i + float3(0, 1, 0)), Fall_Hash(i + float3(1, 1, 0)), u.x), u.y),
                    lerp(lerp(Fall_Hash(i + float3(0, 0, 1)), Fall_Hash(i + float3(1, 0, 1)), u.x),
                         lerp(Fall_Hash(i + float3(0, 1, 1)), Fall_Hash(i + float3(1, 1, 1)), u.x), u.y),
                    u.z);
            }

            Varyings FallVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.standing = positionWS - _FallMiddle.xyz;

                float floorY = _FallMiddle.w;
                float height = max(positionWS.y - floorY, 0.0);
                // Taller than wide, so it comes down in strands.
                float3 tall = float3(1.0, 1.0 / _Strands, 1.0);
                float clump = Fall_Noise(output.standing * tall * _ClumpScale + _Fall.w);

                // All of it hangs for a beat, as the body stood; then each strand lets go, falls, and lands.
                float seconds = max(_Fall.x - lerp(0.25, 1.0, clump) * _Fall.y, 0.0);
                float landing = sqrt(2.0 * height / FALL_GRAVITY);
                float falling = min(seconds, landing);
                float lying = saturate((seconds - landing) / max(_Fall.z, 0.01));

                float2 outwards = output.standing.xz;
                outwards /= max(length(outwards), 0.05);
                // Runs out fast, then slows; each strand its own way and as far as it likes.
                float ran = 1.0 - (1.0 - lying) * (1.0 - lying);
                float turn = (clump - 0.5) * 2.4;
                float2 way = float2(outwards.x * cos(turn) - outwards.y * sin(turn), outwards.x * sin(turn) + outwards.y * cos(turn));
                positionWS += normalWS * (_Swell * saturate(_Fall.x * 20.0));
                positionWS.xz += way * (falling * _Drift * (0.4 + clump) + ran * _Run * (0.3 + clump));
                // Just over the floor's liquid, so the two don't fight for the same depth.
                positionWS.y = max(positionWS.y - 0.5 * FALL_GRAVITY * falling * falling, floorY + 0.006 + 0.004 * clump);

                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = lerp(normalWS, float3(0.0, 1.0, 0.0), saturate(lying * 6.0));
                output.gone = float2(landing > 0.0 ? falling / landing : 1.0, lying);
                return output;
            }

            half4 FallFrag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 p = input.standing * float3(1.0, 1.0 / _Strands, 1.0) * _TearScale + _Fall.w;
                float pattern = Fall_Noise(p) * 0.65 + Fall_Noise(p * 2.6 + 11.0) * 0.35;

                // Holes open as it falls, and on the floor they take the rest of it.
                float torn = (1.0 - _FallShare) * 0.6;
                torn = lerp(torn, 1.0, input.gone.x * input.gone.x * _Tear);
                torn = lerp(torn, 1.0, input.gone.y);
                // The noise lies mostly between 0.15 and 0.85.
                clip((pattern - 0.12) / 0.76 - torn);

                float3 normalWS = normalize(input.normalWS);
                normalWS = front ? normalWS : -normalWS;

                StationSurface surface;
                surface.albedo = lerp(_ThinColor.rgb, _Color.rgb, smoothstep(0.35, 0.6, pattern));
                surface.emission = 0.0;
                surface.normalWS = normalWS;
                surface.positionWS = input.positionWS;
                surface.viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;

                half3 specular;
                half3 colour = Station_ShadeSpecular(surface, _GlossPower, specular);
                half level = max(specular.r, max(specular.g, specular.b));
                half cut = smoothstep(_HighlightCut, _HighlightCut + max(fwidth(level), 0.01), level);
                colour += specular / max(level, 0.001) * (cut * _Gloss);
                return half4(colour, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
