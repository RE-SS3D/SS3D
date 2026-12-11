// Floor liquid (FloorLiquidView.cs): a heightfield mesh, one per floor tile, whose vertices carry how deep the liquid is
// and what it looks like: its colours where deep and where thin, how it shines, how lumpy it is and how it glows
// (FloorLiquidLook.cs). Every liquid is drawn with this one material, and one fades into the next where they meet.
// The edge is cut where the depth runs out, wobbled by noise so a pool's outline is round and uneven rather than the
// cell grid's, and antialiased over one pixel of the depth's change. Lumps are bits in it: uneven round chunks scattered
// on a jittered grid, cut hard, lighter and domed so the light catches them. Blood hides the floor at any depth: lit
// floor showing through dark red turns it purple. The station lighting (StationFlatLighting.hlsl) shades it, and its
// highlights are cut hard, in each fixture's colour, the way the rest of the station is drawn: the mesh normals (the
// depth exaggerated) put them on the rounded rim, and a view held mostly toward straight down (_ViewSteady) keeps them
// from swimming across the pool as the camera turns. Where wind drives the liquid, the vertices carry how fast, and the
// depth is thinned in streaks drawn out along that run and moving with it, so a pool is seen to stream away.
// Liquid deeper than a film (_DeepFrom: a pool standing tall, a flooded room) reads the scene's depth under it: the more
// of it the eye looks through, the more it darkens and hides what is under it (murk), a hard foam line lies where
// something stands up through it (walls, legs, furniture: closer under it than its floor), and slow ripples break its
// highlights up. Bodies wading through it stir it (FloorLiquidStir.cs, globals): a bow wave rises ahead of each and a
// trough sinks behind, and the rings each leaves behind it spread, catch the light and fade.
Shader "SS3D/Station Liquid"
{
    Properties
    {
        [Header(Depth)][Space(5)]
        _FullDepth ("Full Depth (m): its deep colour from here", Range(0.0005, 0.02)) = 0.0035

        [Header(Lumps)][Space(5)]
        _LumpScale ("Scale (per metre)", Range(2, 60)) = 17
        _LumpLight ("Lightness (times the liquid's)", Range(0.2, 3)) = 1.55
        _LumpTilt ("Height", Range(0, 2)) = 0.6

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

        [Header(Deep)][Space(5)]
        _DeepFrom ("Deep From (m): murk, foam and ripples over this", Range(0.005, 0.2)) = 0.03
        _Murk ("Murk (per metre looked through)", Range(0, 20)) = 4
        _MurkShade ("Murk Shade (times the deep colour)", Range(0, 1.5)) = 0.55
        _FoamWidth ("Foam Width (m)", Range(0, 0.2)) = 0.05
        _FoamLight ("Foam Lightness", Range(0, 1)) = 0.7
        _RippleStrength ("Ripples", Range(0, 1)) = 0.2
        _RippleScale ("Ripple Scale (per metre)", Range(0.2, 10)) = 2.2
        _RippleSpeed ("Ripple Speed (m/s)", Range(0, 2)) = 0.2

        [Header(Stir)][Space(5)]
        _StirHeight ("Bow Wave (m): ahead of a body wading at 2 m/s", Range(0, 0.1)) = 0.05
        _StirReach ("Bow Wave Reach (m)", Range(0.1, 1)) = 0.35
        _RingHeight ("Rings (m)", Range(0, 0.05)) = 0.015
        _RingLight ("Ring Lightness", Range(0, 1)) = 0.2
        _RingSpeed ("Ring Speed (m/s)", Range(0.1, 3)) = 0.8
        _RingLife ("Ring Life (s)", Range(0.2, 3.5)) = 1.6

        [Header(Highlight)][Space(5)]
        _GlossPower ("Tightness", Range(4, 1024)) = 400
        _HighlightCut ("Cut", Range(0.01, 1)) = 0.6
        _Gloss ("Strength (times the liquid's)", Range(0, 2)) = 1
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "StationFlatLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _FullDepth;
                float _LumpScale;
                float _LumpLight;
                float _LumpTilt;
                float _EdgeDepth;
                float _EdgeNoise;
                float _NoiseScale;
                float _StreakDepth;
                float _StreakScale;
                float _StreakLength;
                float _StreakSpeed;
                float _StreakFull;
                float _DeepFrom;
                float _Murk;
                float _MurkShade;
                float _FoamWidth;
                float _FoamLight;
                float _RippleStrength;
                float _RippleScale;
                float _RippleSpeed;
                float _StirHeight;
                float _StirReach;
                float _RingHeight;
                float _RingLight;
                float _RingSpeed;
                float _RingLife;
                float _GlossPower;
                float _HighlightCut;
                float _Gloss;
                float _ViewSteady;
            CBUFFER_END

            // Bodies wading (FloorLiquidStir.cs): x, z where one stands; y, w how fast it goes along X and Z.
            float4 _LiquidStirBodies[8];

            // The rings they left: x, y where one began; z when, as _Time.y; w how strong.
            float4 _LiquidStirRings[24];

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 data : TEXCOORD0;
                half4 deep : TEXCOORD1;
                half4 thin : TEXCOORD2;
                half4 surface : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 liquid : TEXCOORD2;
                // Each times how much liquid lies here, which is in surface's w: divided by it per pixel.
                float4 deep : TEXCOORD3;
                float4 thin : TEXCOORD4;
                float4 surface : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // How high bodies wading push the surface here: up ahead of each, the more the faster it goes, and down behind.
            float Liquid_BowWaves(float2 positionXZ)
            {
                float height = 0.0;
                for (int i = 0; i < 8; i++)
                {
                    float4 body = _LiquidStirBodies[i];
                    float speed = length(body.yw);
                    if (speed < 0.05)
                    {
                        continue;
                    }

                    float2 offset = positionXZ - body.xz;
                    float away = max(length(offset), 1e-3);
                    float around = (away - _StirReach) / (_StirReach * 0.6);
                    float ahead = dot(offset / away, body.yw / speed);
                    height += exp(-around * around) * (ahead + 0.3) * saturate(speed * 0.5);
                }

                return height * _StirHeight;
            }

            // The rings spreading from where bodies waded, here: xy how they tilt the surface along X and Z, z how much
            // crest lies here.
            float3 Liquid_Rings(float2 positionXZ)
            {
                const float width = 0.08;
                float3 sum = 0.0;
                for (int i = 0; i < 24; i++)
                {
                    float4 ring = _LiquidStirRings[i];
                    float age = _Time.y - ring.z;
                    if (ring.w <= 0.0 || age <= 0.0 || age >= _RingLife)
                    {
                        continue;
                    }

                    float2 offset = positionXZ - ring.xy;
                    float away = max(length(offset), 1e-3);
                    float radius = 0.2 + age * _RingSpeed;
                    float across = (away - radius) / width;
                    float life = 1.0 - age / _RingLife;
                    float strength = ring.w * life * life / (1.0 + radius * 1.5);
                    float crest = exp(-across * across) * strength;
                    sum.xy += offset / away * (-2.0 * across * crest / width);
                    sum.z += crest;
                }

                return float3(sum.xy * _RingHeight, saturate(sum.z));
            }

            Varyings LiquidVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                float3 positionWS = position.positionWS;
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                // Bodies wading push deep liquid up ahead of them and down behind; a film isn't stirred.
                float stirred = saturate((input.data.x - _DeepFrom) / _DeepFrom);
                if (stirred > 0.0)
                {
                    const float delta = 0.05;
                    float here = Liquid_BowWaves(positionWS.xz);
                    float alongX = Liquid_BowWaves(positionWS.xz + float2(delta, 0.0));
                    float alongZ = Liquid_BowWaves(positionWS.xz + float2(0.0, delta));
                    positionWS.y += here * stirred;
                    normalWS = normalize(normalWS - float3(alongX - here, 0.0, alongZ - here) / delta * stirred);
                }

                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = normalWS;
                output.liquid = input.data;
                output.deep = input.deep;
                output.thin = input.thin;
                output.surface = input.surface;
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

            // One size of bits, on a grid of cells _LumpScale * scale to the metre: a cell holds one by chance, more often
            // the lumpier the liquid, somewhere in it. A bit is an uneven round chunk, domed. Keeps whichever bit stands
            // highest here: how far inside it this is (above 0), which way its dome leans here, and its own shade.
            void Liquid_Bits(float2 at, float scale, float size, float chance, inout float inside, inout float2 lean,
                inout float shade)
            {
                float2 p = at * (_LumpScale * scale);
                float2 cell = floor(p);
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 c = cell + float2(x, y) + scale * 17.0;
                        if (Liquid_Hash(c + 3.1) > chance)
                        {
                            continue;
                        }

                        float2 centre = c - scale * 17.0 + 0.2 + 0.6 * float2(Liquid_Hash(c), Liquid_Hash(c + 11.7));
                        float2 off = p - centre;
                        float spin = Liquid_Hash(c + 7.9) * 6.2832;
                        float angle = atan2(off.y, off.x);
                        float radius = size * (0.6 + 0.4 * Liquid_Hash(c + 5.3))
                            * (1.0 + 0.22 * sin(angle * 3.0 + spin) + 0.1 * sin(angle * 5.0 - spin * 2.0));
                        float into = 1.0 - length(off) / radius;
                        if (into > inside)
                        {
                            inside = into;
                            lean = off / radius;
                            shade = 0.7 + 0.6 * Liquid_Hash(c + 9.4);
                        }
                    }
                }
            }

            // Bits in the liquid (vomit's, feces'): where one lies (0 or 1, cut hard), how the surface leans there along
            // world X and Z, and how light it is. Big chunks and small ones, the more and the bigger the lumpier it is.
            float Liquid_Lump(float2 at, float lumps, out float2 lean, out float shade)
            {
                float inside = 0.0;
                lean = 0.0;
                shade = 1.0;
                float amount = saturate(lumps);
                Liquid_Bits(at, 0.4, lerp(0.28, 0.42, amount), amount * 0.6, inside, lean, shade);
                Liquid_Bits(at, 1.1, 0.32, amount * 0.7, inside, lean, shade);
                float lump = saturate(inside / max(fwidth(inside), 1e-4) + 0.5);
                lean *= _LumpTilt * lump;
                return lump;
            }

            // Metres from the camera to what the scene drew opaque under this pixel, along its view.
            float Liquid_SceneEyeDepth(float2 screenUV)
            {
                float raw = SampleSceneDepth(screenUV);
                if (unity_OrthoParams.w == 0.0)
                {
                    return LinearEyeDepth(raw, _ZBufferParams);
                }

                #if UNITY_REVERSED_Z
                raw = 1.0 - raw;
                #endif
                return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
            }

            float Liquid_Ripple(float2 at, float2 flow)
            {
                return Liquid_Noise(at + flow) + Liquid_Noise(at * 1.7 - flow * 1.3 + 5.1);
            }

            // Which way slow ripples tilt the surface here, along world X and Z.
            float2 Liquid_Ripples(float2 positionXZ)
            {
                float2 at = positionXZ * _RippleScale;
                float2 flow = _Time.y * (_RippleSpeed * _RippleScale) * float2(0.7, 0.4);
                const float delta = 0.15;
                float here = Liquid_Ripple(at, flow);
                float x = Liquid_Ripple(at + float2(delta, 0.0), flow);
                float z = Liquid_Ripple(at + float2(0.0, delta), flow);
                return float2(x - here, z - here) / delta;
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

                // What lies here, and x: its shine, y: its lumps, z: its glow.
                float amount = max(input.surface.w, 1e-4);
                float4 deep = input.deep / amount;
                float4 thin = input.thin / amount;
                float3 look = input.surface.xyz / amount;

                float thick = saturate(depth / _FullDepth);
                float4 body = lerp(thin, deep, thick);
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                // Deep liquid: what the eye looks through to what lies under it, and what pokes up close under it. All
                // of it fades out to a film's depth, worked out everywhere so the edges' derivatives hold.
                float deepness = saturate((input.liquid.x - _DeepFrom) / _DeepFrom);
                float surfaceEye = -TransformWorldToView(input.positionWS).z;
                float below = max(Liquid_SceneEyeDepth(GetNormalizedScreenSpaceUV(input.positionCS)) - surfaceEye, 0.0);

                float murk = (1.0 - exp(-below * _Murk)) * deepness;
                body.rgb = lerp(body.rgb, deep.rgb * _MurkShade, murk);
                body.a = lerp(body.a, 1.0, murk);

                float foamWobble = Liquid_Noise(input.positionWS.xz * 7.0 + _Time.y * float2(0.13, -0.09));
                float reach = _FoamWidth * (0.55 + 0.9 * foamWobble);
                float gate = saturate((input.liquid.x - _DeepFrom) / max(fwidth(input.liquid.x), 1e-5) + 0.5);
                // Only what stands up through it, closer under it than its own floor seen along this view: shallow
                // liquid doesn't foam all over where its floor is near.
                float floorBelow = input.liquid.x / max(viewDirWS.y, 0.2);
                float raised = saturate((floorBelow * 0.7 - below) / max(fwidth(below), 1e-4) + 0.5);
                float foam = saturate((reach - below) / max(fwidth(below), 1e-4) + 0.5) * gate * raised
                    * (_FoamWidth > 0.0 ? 1.0 : 0.0);
                body.rgb = lerp(body.rgb, lerp(body.rgb, 1.0, _FoamLight), foam);
                body.a = lerp(body.a, 1.0, foam);

                float2 tilt = Liquid_Ripples(input.positionWS.xz) * (_RippleStrength * deepness);
                normalWS = normalize(normalWS - float3(tilt.x, 0.0, tilt.y));

                // Rings spreading from where bodies waded catch the light, a little lighter on their crests.
                [branch] if (deepness > 0.0)
                {
                    float3 rings = Liquid_Rings(input.positionWS.xz);
                    normalWS = normalize(normalWS - float3(rings.x, 0.0, rings.y) * deepness);
                    body.rgb = lerp(body.rgb, 1.0, rings.z * _RingLight * deepness);
                }

                if (look.y > 0.01)
                {
                    float2 lean;
                    float shade;
                    float lump = Liquid_Lump(input.positionWS.xz, look.y, lean, shade);
                    body.rgb *= lerp(1.0, _LumpLight * shade, lump);
                    body.a = lerp(body.a, 1.0, lump);
                    normalWS = normalize(normalWS + float3(lean.x, 0.0, lean.y));
                }

                StationSurface surface;
                surface.albedo = body.rgb;
                surface.emission = body.rgb * look.z;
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
                half shine = saturate(look.x * _Gloss);
                colour += specular / max(level, 0.001) * (cut * shine);

                // A highlight lies on the surface, so it shows whole however see-through the liquid is.
                return half4(colour, coverage * lerp(body.a, 1.0, cut * shine));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
