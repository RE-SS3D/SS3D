// The trail off the tip of a cigar or a cigarette (SmokeTrail.cs): one unbroken stream, however it bends and from wherever it is
// seen. Each piece of its curve is a quad on which the smoke a view ray passes through is worked out, a soft tube's worth of it.
// The pieces add up to exactly the whole curve, so there are no puffs to see, no seams, and no folds where it turns at the view.
// What breaks it up is carried along with the smoke: fine threads that run with the stream, torn into wisps as it ages.
Shader "SS3D/Tobacco Trail"
{
    Properties
    {
        _SoftDistance ("Soft Where It Meets Things, At Most (m)", Range(0.01, 0.5)) = 0.1
        _Up ("Light Let Through (turns its shading to the ceiling)", Range(0, 1)) = 0.65
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TrailVert
            #pragma fragment TrailFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS

            #include "TobaccoSmoke.hlsl"

            // How far from the curve there is still smoke to see, in its widths (standard deviations).
            #define REACH 3.2

            // A piece seen end on is drawn at least this share of its length long, or the stream would thin out where it points
            // at the view.
            #define LEAST_SEEN 0.3

            struct Attributes
            {
                float3 fromWS : POSITION;
                float3 toWS : NORMAL;
                // xy: the quad's corner (-1 to 1). z: which thread, as a seed.
                float3 corner : TEXCOORD0;
                // At its start and end, xy: width (standard deviation, m); zw: optical thickness through its middle.
                float4 body : TEXCOORD1;
                // At its start and end, xy: metres along the stream; zw: age (0 to 1).
                float4 run : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screen : TEXCOORD1;
                // On the plane facing the view, metres. x: along the piece from its start. y: aside of it.
                float2 at : TEXCOORD2;
                nointerpolation float4 body : TEXCOORD3;
                nointerpolation float4 run : TEXCOORD4;
                // xyz: the world's way of "aside". w: the piece's length as seen.
                nointerpolation float4 aside : TEXCOORD5;
                nointerpolation float seed : TEXCOORD6;
            };

            Varyings TrailVert(Attributes input)
            {
                Varyings output;
                float3 middle = (input.fromWS + input.toWS) * 0.5;
                float3 toEye = GetWorldSpaceNormalizeViewDir(middle);
                float3 way = input.toWS - input.fromWS;
                float whole = length(way);
                way -= toEye * dot(way, toEye);
                float seen = length(way);
                float3 along = seen > 1e-6 ? way / seen : UNITY_MATRIX_V[0].xyz;
                float3 aside = normalize(cross(toEye, along));
                seen = max(seen, max(whole * LEAST_SEEN, 1e-5));

                // Never thinner than a pixel, only fainter: far off it stays a line and doesn't crawl.
                float pixel = 2.0 * TransformWorldToHClip(middle).w / (abs(UNITY_MATRIX_P._m11) * _ScaledScreenParams.y);
                float2 width = max(input.body.xy, pixel * 0.6);
                output.body = float4(width, input.body.zw * input.body.xy / width);

                float reach = max(width.x, width.y) * REACH;
                output.at = float2(input.corner.x < 0.0 ? -reach : seen + reach, input.corner.y * reach);
                output.positionWS = middle + along * (output.at.x - seen * 0.5) + aside * output.at.y;
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.screen = ComputeScreenPos(output.positionCS);
                output.run = input.run;
                output.aside = float4(aside, seen);
                output.seed = input.corner.z;
                return output;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + float3(0.71, 0.113, 0.419));
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Noise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float4 low = float4(Hash(i), Hash(i + float3(1, 0, 0)), Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)));
                float4 high = float4(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), Hash(i + float3(0, 1, 1)), Hash(i + 1.0));
                float4 across = lerp(low, high, f.z);
                float2 side = lerp(across.xz, across.yw, f.x);
                return lerp(side.x, side.y, f.y);
            }

            // The error function, close enough.
            float2 Erf(float2 x)
            {
                float2 square = x * x;
                float2 curve = square * (1.2732 + 0.147 * square) / (1.0 + 0.147 * square);
                return sign(x) * sqrt(1.0 - exp(-curve));
            }

            half4 TrailFrag(Varyings input) : SV_Target
            {
                if (Station_IsOutOfSight(input.positionCS))
                {
                    discard;
                }

                float seen = input.aside.w;
                float share = input.at.x / seen;
                float width = lerp(input.body.x, input.body.y, saturate(share));
                float thickness = lerp(input.body.z, input.body.w, saturate(share));
                float age = saturate(lerp(input.run.z, input.run.w, share));
                float metres = lerp(input.run.x, input.run.y, share);

                // Where this is in the smoke itself: widths off its middle, and along it. Neighbouring pieces agree on it, so
                // what is drawn with it runs on across them.
                float torn = smoothstep(0.02, 0.4, age);
                float3 inside = input.aside.xyz * (input.at.y / width);
                inside.y += metres * 13.0;
                inside += float3(input.seed, input.seed * 1.7 + age * 1.3, input.seed * 0.6 - age * 0.9);
                float bend = Noise(inside * float3(0.55, 0.8, 0.55)) - 0.5;
                float aside = input.at.y / width + bend * 2.4 * torn;

                // Fine threads along the stream, wandering with it; then gaps, which grow until only wisps are left.
                float threads = Noise(float3(inside.x * 2.1, inside.y * 0.4, inside.z * 2.1) + bend * 2.6 + 19.0);
                float gaps = Noise(inside * float3(0.9, 0.62, 0.9) + bend * 1.4 + 53.0);
                float eaten = lerp(0.0, 0.5, age);
                float kept = lerp(0.35, 1.0, threads) * 1.7 * smoothstep(eaten, eaten + 0.38, gaps * 0.7 + threads * 0.3);

                float2 ends = Erf(float2(input.at.x, seen - input.at.x) / (1.41421 * width));
                float depth = thickness * exp(-0.5 * aside * aside) * 0.5 * (ends.x + ends.y) * lerp(1.0, kept, torn);
                half alpha = (1.0 - exp(-max(depth, 0.0))) * Smoke_Clear(input.screen, Smoke_SoftnessOf(width * 2.0));
                if (alpha < 0.001)
                {
                    discard;
                }

                return Smoke_Shade(alpha, float3(0.0, 1.0, 0.0), input.positionWS, input.positionCS);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
