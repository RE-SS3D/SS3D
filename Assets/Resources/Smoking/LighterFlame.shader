// The flame of a lighter (LighterFlame.cs): one small fire as a volume, marched through a box and painted from deep red to a pale
// core like the game's other fires (FlamePaint.shader), blue where it leaves the wick. It stands on y = 0 with its tip near y = 1
// and is about 1 wide, so its transform's scale is its size. Being solid, it looks right from every side and from above.
Shader "SS3D/Smoking/Lighter Flame"
{
    Properties
    {
        _Lean ("Tip Blown Aside (xz, in radii)", Vector) = (0, 0, 0, 0)
        _Clock ("Its Own Time (s)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Flame"
            Tags { "LightMode" = "UniversalForward" }

            // Drawn from the box's far side; the scene's depth cuts the march where something stands in the flame.
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FlameVert
            #pragma fragment FlameFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/Content/Resources/Simple Toon/Shaders/StationFlatLighting.hlsl"

            #define STEPS 28

            // The cylinder marched through, in radii: the flame at its widest and how far its middle strays from a straight line.
            #define REACH 2.1

            CBUFFER_START(UnityPerMaterial)
                float4 _Lean;
                float _Clock;
            CBUFFER_END

            // Linear, by rising heat, as FlamePaint has them; a flame this small is yellow sooner.
            static const half3 StopColour[5] =
            {
                half3(0.55, 0.045, 0.002),
                half3(1.05, 0.170, 0.008),
                half3(1.50, 0.480, 0.030),
                half3(1.90, 1.050, 0.170),
                half3(2.30, 1.800, 0.800),
            };

            struct Attributes { float4 positionOS : POSITION; };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float4 screen : TEXCOORD2;
            };

            Varyings FlameVert(Attributes input)
            {
                Varyings output;
                output.positionOS = input.positionOS.xyz;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.screen = ComputeScreenPos(output.positionCS);
                return output;
            }

            float Hash(float n) { return frac(sin(n * 127.1) * 43758.5453); }

            float Noise(float x)
            {
                float i = floor(x), f = frac(x);
                return lerp(Hash(i), Hash(i + 1.0), f * f * (3.0 - 2.0 * f));
            }

            // Where the flame's middle is at height h, besides the straight lean: the wind bends it more toward the tip, and
            // licks run up it.
            float2 Middle(float h)
            {
                float2 lick = float2(Noise(h * 2.6 - _Clock * 4.2), Noise(h * 2.3 - _Clock * 3.7 + 40.0)) - 0.5;
                float2 wave = float2(sin(h * 5.0 - _Clock * 8.3), sin(h * 4.4 - _Clock * 6.9 + 2.0));
                return _Lean.xz * (h * h - h) + (lick * 1.1 + wave * 0.16) * h;
            }

            half4 FlameFrag(Varyings input) : SV_Target
            {
                if (Station_IsOutOfSight(input.positionCS))
                {
                    discard;
                }

                // Straightened by its lean, so a ray stays a line and the flame fits a narrow cylinder. Steps are in metres.
                float3 toEyeWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 toEye = mul((float3x3)UNITY_MATRIX_I_M, toEyeWS);
                float3 from = input.positionOS;
                from.xz -= _Lean.xz * from.y;
                toEye.xz -= _Lean.xz * toEye.y;

                // Into and out of the cylinder, then its floor and ceiling.
                float a = max(dot(toEye.xz, toEye.xz), 1e-5);
                float b = dot(from.xz, toEye.xz);
                float inside = b * b - a * (dot(from.xz, from.xz) - REACH * REACH);
                if (inside <= 0.0)
                {
                    discard;
                }

                inside = sqrt(inside);
                float rise = abs(toEye.y) < 1e-4 ? 1e-4 : toEye.y;
                float2 level = float2(-from.y, 1.05 - from.y) / rise;
                float first = max((-b - inside) / a, min(level.x, level.y));
                float last = min((-b + inside) / a, max(level.x, level.y));

                // Nothing behind what the scene has there.
                float backDepth = -TransformWorldToView(input.positionWS).z;
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(input.screen.xy / input.screen.w), _ZBufferParams);
                first = max(first, (backDepth - sceneDepth) / max(dot(toEyeWS, UNITY_MATRIX_V[2].xyz), 0.01));
                if (last <= first)
                {
                    discard;
                }

                float tall = 0.84 + 0.2 * Noise(_Clock * 6.0 + 9.0);
                float stride = (last - first) / STEPS;
                float heat = 0.0;
                float blue = 0.0;
                [loop]
                for (int i = 0; i < STEPS; i++)
                {
                    float3 at = from + toEye * (first + stride * (i + 0.5));
                    float share = saturate(at.y / tall);

                    // A teardrop: narrow on the wick, widest a third of the way up, drawn out to the tip.
                    float width = 2.15 * pow(share + 0.02, 0.42) * pow(1.0 - share, 0.85);
                    float2 off = (at.xz - Middle(at.y)) / max(width, 0.02);
                    float thick = saturate(1.0 - dot(off, off));
                    heat += thick * lerp(1.3, 0.28, share) * smoothstep(-0.05, 0.28, share);
                    blue += thick * saturate(1.0 - share * 5.5);
                }

                // In radii of flame looked through, whatever its size.
                float metres = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                float through = stride / max(metres, 1e-4);
                heat *= through * 2.1;
                heat = heat / (heat + 1.0);
                blue = saturate(blue * through);

                float stop = saturate(heat * 1.15) * 4.0;
                int below = min((int)stop, 3);
                half3 colour = lerp(StopColour[below], StopColour[below + 1], smoothstep(0.0, 1.0, stop - below));
                half shown = smoothstep(0.12, 0.42, heat);
                return half4(colour * shown + half3(0.05, 0.2, 0.95) * blue * (1.0 - shown * 0.7), max(shown * 0.94, blue * 0.35));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
