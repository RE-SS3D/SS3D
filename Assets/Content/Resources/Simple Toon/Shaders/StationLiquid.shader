// Floor liquid (FloorLiquidView.cs): a heightfield mesh, one per floor tile, whose vertices carry how deep the liquid is
// and what it looks like: its colours where deep and where thin, how it shines, how lumpy it is and how it glows
// (FloorLiquidLook.cs). Every liquid is drawn with this one material, and one fades into the next where they meet.
// The edge is cut where the depth runs out, wobbled by noise so a pool's outline is round and uneven rather than the
// cell grid's, and antialiased over one pixel of the depth's change. Lumps are bits in it: uneven round chunks scattered
// on a jittered grid, cut hard, lighter and domed so the light catches them. Blood hides the floor at any depth: lit
// floor showing through dark red turns it purple. The station lighting (StationFlatLighting.hlsl) shades it, and its
// highlights are cut hard, in each fixture's colour, the way the rest of the station is drawn: the mesh normals (the
// depth exaggerated) put them on the rounded rim, and a view held mostly toward straight down (_ViewSteady) keeps them
// from swimming across the pool as the camera turns. On a film they show only where its surface tilts (_RimTilt), so
// a lamp over its flat middle leaves no patch. Where wind drives the liquid, the vertices carry how fast, and the
// depth is thinned in streaks drawn out along that run and moving with it, so a pool is seen to stream away; the harder
// it blows, the longer they draw out. Light lanes ride down the wind over it, more of them the harder it blows, and deep
// liquid stands up in chop: crests across the wind riding down it, taller the harder it blows, which move its vertices
// and its light alike.
// Liquid deeper than a film (_DeepFrom: a pool standing tall, a flooded room) reads the scene's depth under it: the more
// of it the eye looks through, the more it darkens and hides what is under it (murk), a hard foam line lies where
// something stands up through it (walls, legs, furniture: closer under it than its floor), and slow ripples break its
// highlights up. Its surface moves with the waves bodies wading through it and spills landing in it make (a height field,
// FloorLiquidWaves.cs): the vertices rise and fall with them, and the light follows their slope.
// With _Detail on (the _LIQUID_DETAIL keyword) the stylized look gets details, each cut hard like its highlights: a
// shallow band, lighter and clearer, where a pool stands low (its edge; a whole film); patches of a little lighter or
// darker colour; the floor under it bent by its tilt (the opaque texture) and darker where wet; caustic lines on the
// floor under deep liquid; and froth on the crests of the waves bodies push up, in the world, not toward the eye.
// The vertices also carry how much of the liquid is frozen, less how strongly it burns (FloorLiquidHeat.cs). Ice is still:
// no waves, chop, ripples, streaks or bands move on it. It is paler and nearly solid, frosted white where it is thin, and
// crazed with fine cracks; it keeps its liquid's tint, so frozen blood is a pink frost. Burning liquid glows hot under its
// flames (FloorLiquidFire.cs), flickering, and darkens.
Shader "SS3D/Station Liquid"
{
    Properties
    {
        [Header(Hovering without gravity)][Space(5)]
        _FloatHeight ("Height (m)", Range(0, 1.5)) = 0.5
        _FloatBob ("Bob (m)", Range(0, 0.3)) = 0.06
        _FloatPuff ("Puff: how fat a thin pool swells", Range(0, 30)) = 10
        _FloatThickest ("Thickest (m)", Range(0.02, 0.8)) = 0.42
        _FloatFill ("Fill: how much fatter a tile holding over its film stands", Range(0, 20)) = 7
        _FloatWobble ("Wobble (share of its thickness)", Range(0, 2)) = 0.8
        _FloatSway ("Sway (m)", Range(0, 0.5)) = 0.16
        _FloatEdge ("Edge Depth (m): drawn in to here", Range(0.0005, 0.0025)) = 0.0013
        _FloatShadow ("Shadow", Range(0, 1)) = 0.55
        _FloatRim ("Rim Light", Range(0, 1)) = 0.35
        _FloatRagged ("Ragged: how far it stretches, necks and thins", Range(0, 1)) = 0.9
        _FloatGleam ("Gleam: its hard-cut wet shine", Range(0, 1)) = 0.8
        [HideInInspector] _FloatLayer ("Layer: 0 top, 1 underside, 2 shadow", Float) = 0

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
        _BreakLevel ("Film Breaks Up Under (m): of level over its film, into patches, fully under half that", Range(0.002, 0.08)) = 0.03
        _BreakShare ("Film Gaps: how much of a film lies dry between its patches", Range(0, 0.9)) = 0.4
        _BreakScale ("Patch Scale (per metre)", Range(0.5, 10)) = 3

        [Header(Wind)][Space(5)]
        _StreakDepth ("Streak Strength", Range(0, 1)) = 0.75
        _StreakScale ("Streak Scale (per metre)", Range(1, 60)) = 14
        _StreakLength ("Streak Length (m)", Range(0.02, 0.6)) = 0.3
        _StreakSpeed ("Streak Speed (times the liquid's)", Range(0, 6)) = 2
        _StreakFull ("Full At (m/s)", Range(0.05, 2)) = 0.5
        _StreakStretch ("Streak Stretch: times longer per m/s of run over Full At", Range(0, 4)) = 1.5
        _WindFull ("Strongest At (m/s of run): chop and lanes grow to here", Range(0.1, 2)) = 1.2
        _ChopHeight ("Chop Height (m): deep liquid's crests across the wind", Range(0, 0.06)) = 0.025
        _ChopScale ("Chop Scale (per metre)", Range(0.5, 8)) = 2.5
        _ChopSpeed ("Chop Speed (times the liquid's)", Range(0, 3)) = 1
        _LaneLight ("Pull Bands: the wind's lighter and darker bands along it", Range(0, 1)) = 0.6
        _LaneShare ("Band Share: how much of it each tone covers at its strongest", Range(0, 0.6)) = 0.3
        _LaneScale ("Band Scale (per metre)", Range(1, 30)) = 9
        _LaneLength ("Band Length (m)", Range(0.05, 1.5)) = 0.9

        [Header(Deep)][Space(5)]
        _DeepFrom ("Deep From (m): murk, foam and ripples over this", Range(0.005, 0.2)) = 0.03
        _Murk ("Murk (per metre looked through)", Range(0, 20)) = 4
        _MurkShade ("Murk Shade (times the deep colour)", Range(0, 1.5)) = 0.55
        _FoamWidth ("Foam Width (m)", Range(0, 0.2)) = 0.05
        _FoamLight ("Foam Lightness", Range(0, 1)) = 0.7
        _RippleStrength ("Ripples", Range(0, 1)) = 0.2
        _RippleScale ("Ripple Scale (per metre)", Range(0.2, 10)) = 2.2
        _RippleSpeed ("Ripple Speed (m/s)", Range(0, 2)) = 0.2


        [Header(Details)][Space(5)]
        [Toggle(_LIQUID_DETAIL)] _Detail ("Details (else plain)", Float) = 0
        _ShallowTo ("Shallow Band To (m)", Range(0.005, 0.3)) = 0.06
        _ShallowLight ("Shallow Band Lightness (toward its thin colour)", Range(0, 1)) = 0.6
        _ShallowClear ("Shallow Band Clearness", Range(0, 1)) = 0.5
        _Variation ("Patches", Range(0, 1)) = 0.5
        _WetDarken ("Wet Floor Darkens", Range(0, 0.8)) = 0.25
        _Refraction ("Refraction", Range(0, 0.3)) = 0.08
        _Caustics ("Caustics", Range(0, 1)) = 0.8
        _CausticScale ("Caustic Scale (per metre)", Range(0.5, 10)) = 3
        _CrestLight ("Wave Froth (on the crests bodies push up)", Range(0, 1)) = 0.25
        _CrestFrom ("Wave Froth Height (m: crests froth from a quarter of it, fully at three quarters)", Range(0.01, 0.5)) = 0.06
        _GlintPower ("Glint Tightness (cut like the highlight)", Range(50, 4000)) = 1200
        _FineRipples ("Fine Ripples (break the glints up)", Range(0, 1)) = 0.5

        [Header(Highlight)][Space(5)]
        _GlossPower ("Tightness", Range(4, 1024)) = 400
        _HighlightCut ("Cut", Range(0.01, 1)) = 0.6
        _Gloss ("Strength (times the liquid's)", Range(0, 2)) = 1
        _ViewSteady ("Steady (view held toward straight down)", Range(0, 1)) = 0.8
        _RimTilt ("On a film, shows from this tilt (its rim)", Range(0, 0.3)) = 0.06

        [Header(Frost and Fire)][Space(5)]
        _IceColour ("Ice Colour", Color) = (0.86, 0.94, 1, 1)
        _IceShare ("Ice Paleness", Range(0, 1)) = 0.6
        _IceOpacity ("Ice Opacity", Range(0, 1)) = 0.85
        _IceCrackScale ("Crack Scale (per metre)", Range(0.5, 12)) = 1.8
        _IceCrackWidth ("Crack Width", Range(0, 0.3)) = 0.035
        _BurnColour ("Burning Glow", Color) = (1, 0.42, 0.1, 1)
        _BurnGlow ("Burning Glow Strength", Range(0, 4)) = 1.4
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

            // Premultiplied: the natural model adds light of its own (glints, caustics, the bent floor) over what it lets through.
            Blend One OneMinusSrcAlpha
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
            #pragma shader_feature_local_fragment _ _LIQUID_DETAIL
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "StationFlatLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _FloatHeight;
                float _FloatBob;
                float _FloatPuff;
                float _FloatThickest;
                float _FloatFill;
                float _FloatWobble;
                float _FloatSway;
                float _FloatEdge;
                float _FloatShadow;
                float _FloatRim;
                float _FloatRagged;
                float _FloatGleam;
                float _FloatLayer;
                float _FullDepth;
                float _LumpScale;
                float _LumpLight;
                float _LumpTilt;
                float _EdgeDepth;
                float _EdgeNoise;
                float _NoiseScale;
                float _BreakLevel;
                float _BreakShare;
                float _BreakScale;
                float _StreakDepth;
                float _StreakScale;
                float _StreakLength;
                float _StreakSpeed;
                float _StreakFull;
                float _StreakStretch;
                float _WindFull;
                float _ChopHeight;
                float _ChopScale;
                float _ChopSpeed;
                float _LaneLight;
                float _LaneShare;
                float _LaneScale;
                float _LaneLength;
                float _DeepFrom;
                float _Murk;
                float _MurkShade;
                float _FoamWidth;
                float _FoamLight;
                float _RippleStrength;
                float _RippleScale;
                float _RippleSpeed;
                float _GlossPower;
                float _HighlightCut;
                float _Gloss;
                float _ViewSteady;
                float _RimTilt;
                float _ShallowTo;
                float _ShallowLight;
                float _ShallowClear;
                float _Variation;
                float _WetDarken;
                float _Refraction;
                float _Caustics;
                float _CausticScale;
                float _CrestLight;
                float _CrestFrom;
                float _GlintPower;
                float _FineRipples;
                float4 _IceColour;
                float _IceShare;
                float _IceOpacity;
                float _IceCrackScale;
                float _IceCrackWidth;
                float4 _BurnColour;
                float _BurnGlow;
            CBUFFER_END

            // Metres deep the middle of a lone mound is drawn (FloorLiquidView): what of the depth is film, not level.
            float _LiquidPeakDepth;

            // The waves on deep liquid (FloorLiquidWaves.cs): metres its surface stands over its rest, over a square of the
            // floor whose corner (world X, Z) is in x, y, one over its size (metres) in z, and w 1 while they run (else the
            // texture isn't set).
            TEXTURE2D(_LiquidWaves);
            SAMPLER(sampler_LiquidWaves);
            float4 _LiquidWavesArea;

            // x: how far liquid has lifted off without gravity, 0 lying to 1 hovering (FloorLiquidFloat).
            float4 _LiquidFloat;

            // A shuttle's region (FloorLiquidDeck.cs): x, y where it lies on the chart of tiles, z 1; 0 on the station.
            float4 _LiquidDeck;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 data : TEXCOORD0;
                half4 deep : TEXCOORD1;
                half4 thin : TEXCOORD2;
                half4 surface : TEXCOORD3;
                half4 bits : TEXCOORD4;
                half4 marks : TEXCOORD5;
                // x: how firmly the floor holds it (ice, a dried stain): it doesn't float; y: the pools' level here, without its
                // bank; z, w: the lean of the thin mounds along world X and Z, without that bank.
                half4 held : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                // In the floor's own directions (Liquid_Deck), the world's on the station.
                float3 normalWS : TEXCOORD1;
                float4 liquid : TEXCOORD2;
                // Each times how much liquid lies here, which is in surface's w: divided by it per pixel.
                float4 deep : TEXCOORD3;
                float4 thin : TEXCOORD4;
                float4 surface : TEXCOORD5;
                float4 bits : TEXCOORD6;
                float4 marks : TEXCOORD7;
                // x: how far it has lifted off without gravity; y, z: where it would lie at rest, world X and Z; w: its level.
                float4 lifted : TEXCOORD8;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Where on the floor's own tiles a point is, X and Z: the world's on the station. A shuttle's stay with it as it
            // flies and turns, so all that is laid out over the floor does too.
            float2 Liquid_Deck(float3 positionWS)
            {
                return _LiquidDeck.z < 0.5 ? positionWS.xz : TransformWorldToObject(positionWS).xz + _LiquidDeck.xy;
            }

            // Metres the waves raise the surface here, fading out to nothing at the square's edge.
            float Liquid_Wave(float2 positionXZ)
            {
                float2 uv = (positionXZ - _LiquidWavesArea.xy) * _LiquidWavesArea.z;
                float2 inside = saturate(min(uv, 1.0 - uv) * 24.0);
                return SAMPLE_TEXTURE2D_LOD(_LiquidWaves, sampler_LiquidWaves, uv, 0).r * inside.x * inside.y;
            }

            // How steeply the waves tilt the surface here, along world X and Z, across one of their cells.
            float2 Liquid_WaveSlope(float2 positionXZ)
            {
                const float cell = 1.0 / 16.0;
                float x = Liquid_Wave(positionXZ + float2(cell, 0.0)) - Liquid_Wave(positionXZ - float2(cell, 0.0));
                float z = Liquid_Wave(positionXZ + float2(0.0, cell)) - Liquid_Wave(positionXZ - float2(0.0, cell));
                return float2(x, z) / (2.0 * cell);
            }

            float Liquid_Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // A crazing of cracks: how far a point lies from the edge between its nearest two cells (of a jittered grid,
            // a cell to the unit), 0 on it.
            float Liquid_Cracks(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                float nearest = 8.0;
                float next = 8.0;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 o = float2(x, y);
                        float2 jitter = float2(Liquid_Hash(cell + o), Liquid_Hash(cell + o + 17.3));
                        float d = length(o + jitter - f);
                        next = d < nearest ? nearest : min(next, d);
                        nearest = min(nearest, d);
                    }
                }

                return next - nearest;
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

            // Noise smeared over reach metres along the run, scale to the metre: streaks, with no frame of their own to
            // swing about as the run turns. Its samples lie under a noise cell apart, so a long reach still smears into
            // lines instead of averaging spots, at most a dozen; the last is weighed by the share of a step left, so the
            // streaks stay whole where the reach changes over the floor. A longer smear averages out flatter, so it is
            // stretched back to the same contrast.
            float Liquid_Smeared(float2 at, float2 along, float reach, float scale)
            {
                float2 spacing = along * (0.8 / scale);
                float steps = min(reach * scale / 0.8, 11.0);
                int whole = (int)steps;
                float2 from = at - spacing * (steps * 0.5);
                float sum = 0.0;
                [loop] for (int i = 0; i <= whole; i++)
                {
                    sum += Liquid_Noise((from + spacing * i) * scale);
                }

                float last = steps - whole;
                sum += Liquid_Noise((from + spacing * (whole + 1)) * scale) * last;
                float mean = sum / (whole + 1 + last);
                return saturate((mean - 0.5) * (2.6 * sqrt(max(steps, 1.0) / 5.25)) + 0.5);
            }

            // Seconds a pattern riding the run takes from its start to where it is put back.
            static const float RidePeriod = 0.9;

            // Metres a second the chop and the lanes ride at most: faster, where the run turns or gathers (toward a
            // breach) their copies were pulled metres apart into broad smears.
            static const float RideMost = 1.2;

            // Two copies of a pattern ride the run, each put back to its start while the other shows, so the pattern moves
            // with the run and never shears apart where the run differs from place to place. x, y: how far along its ride
            // each copy is (-0.5 to 0.5); z: how much of the second shows. The beat starts at different times over the
            // floor (noise beatScale to the metre), so no copy is put back everywhere at once.
            float3 Liquid_Ride(float2 at, float beatScale)
            {
                float beat = _Time.y / RidePeriod + Liquid_Noise(at * beatScale);
                float first = frac(beat);
                float second = frac(beat + 0.5);
                return float3(first - 0.5, second - 0.5, abs(first * 2.0 - 1.0));
            }

            // How much of the depth is left between the streaks. They draw out longer the faster it runs past _StreakFull,
            // so a gale's streaks read apart from a breeze's.
            float Liquid_Streaks(float2 at, float2 run)
            {
                float speed = length(run);
                float strength = saturate(speed / _StreakFull) * _StreakDepth;
                if (strength < 0.01)
                {
                    return 1.0;
                }

                float2 along = run / speed;
                float reach = _StreakLength * (1.0 + _StreakStretch * max(speed - _StreakFull, 0.0));
                float3 ride = Liquid_Ride(at, 1.7);
                float2 travel = run * (_StreakSpeed * RidePeriod);
                float a = Liquid_Smeared(at - travel * ride.x, along, reach, _StreakScale);
                float b = Liquid_Smeared(at - travel * ride.y + 7.3, along, reach, _StreakScale);
                return 1.0 - strength * (1.0 - lerp(a, b, ride.z));
            }

            // How hard the wind blows here as the liquid shows it: 0 still, 1 from _WindFull of run up.
            float Liquid_Windy(float2 run)
            {
                return saturate(length(run) / _WindFull);
            }

            // One copy of the chop: noise drawn out across the run, so its crests lie across the wind. 0 on average.
            float Liquid_ChopCopy(float2 at, float2 across)
            {
                float2 p = at * _ChopScale;
                float sum = Liquid_Noise(p - across * 0.7) + Liquid_Noise(p) + Liquid_Noise(p + across * 0.7);
                return sum * (1.0 / 3.0) - 0.5;
            }

            // Metres the wind's chop lifts deep liquid here: crests across the run riding down it, taller the harder it
            // blows. The copies are blended keeping their spread, so it doesn't flatten while one hands over to the other.
            float Liquid_Chop(float2 at, float2 run)
            {
                float windy = Liquid_Windy(run);
                if (windy <= 0.0)
                {
                    return 0.0;
                }

                float2 along = run / length(run);
                float2 across = float2(-along.y, along.x);
                float3 ride = Liquid_Ride(at, 0.2);
                float2 travel = along * (min(length(run) * _ChopSpeed, RideMost) * RidePeriod);
                float a = Liquid_ChopCopy(at - travel * ride.x, across);
                float b = Liquid_ChopCopy(at - travel * ride.y + 7.3, across);
                float blend = (a * (1.0 - ride.z) + b * ride.z) * rsqrt(1.0 - 2.0 * ride.z + 2.0 * ride.z * ride.z);
                return blend * (4.0 * _ChopHeight * windy);
            }

            // Which way the chop tilts the surface here, along world X and Z.
            float2 Liquid_ChopSlope(float2 at, float2 run)
            {
                const float delta = 0.04;
                float here = Liquid_Chop(at, run);
                float x = Liquid_Chop(at + float2(delta, 0.0), run);
                float z = Liquid_Chop(at + float2(0.0, delta), run);
                return float2(x - here, z - here) / delta;
            }

            // The wind's pull on the liquid, riding down the run: x, noise drawn out along it (0 to 1, a half on average);
            // y, finer strands drawn out along it, to break its bands up; z, how much of it shows here, so it lies thicker
            // in some places than others; w, how hard it blows (Liquid_Windy). Cut by the caller, outside any branch.
            float4 Liquid_Flow(float2 at, float2 run)
            {
                float windy = Liquid_Windy(run);
                if (windy <= 0.0)
                {
                    return float4(0.5, 0.5, 0.0, 0.0);
                }

                float2 along = run / length(run);
                float3 ride = Liquid_Ride(at + 3.7, 0.5);
                float2 travel = along * (min(length(run) * _StreakSpeed, RideMost) * RidePeriod);
                float2 atA = at - travel * ride.x;
                float2 atB = at - travel * ride.y;
                float a = Liquid_Smeared(atA + 13.1, along, _LaneLength, _LaneScale);
                float b = Liquid_Smeared(atB + 21.7, along, _LaneLength, _LaneScale);
                float strandA = Liquid_Smeared(atA + 5.9, along, _LaneLength * 0.4, _LaneScale * 3.0);
                float strandB = Liquid_Smeared(atB + 9.4, along, _LaneLength * 0.4, _LaneScale * 3.0);
                float thickA = Liquid_Noise(atA * 0.45 + 2.2);
                float thickB = Liquid_Noise(atB * 0.45 + 8.6);
                return float4(lerp(a, b, ride.z), lerp(strandA, strandB, ride.z), lerp(thickA, thickB, ride.z), windy);
            }

            // One size of bits, on a grid of cells _LumpScale * scale to the metre: a cell holds one by chance, more often
            // the lumpier the liquid, somewhere in it. A bit is an uneven round chunk, domed. Keeps whichever bit stands
            // highest here: how far inside it this is (above 0), which way its dome leans here, and its own shade.
            void Liquid_Bits(float2 at, float scale, float size, float chance, inout float inside, inout float2 lean,
                inout float shade, inout float tint)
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
                            tint = Liquid_Hash(c + 13.6);
                        }
                    }
                }
            }

            // A speckled bit's colour (vomit's, after /tg/'s peach, lime, yellow and green flecks in pale yellow): the
            // liquid's own with its hue turned by the bit's pick, toward orange or green, then lit by its shade.
            float3 Liquid_Speck(float3 colour, float tint, float shade)
            {
                float turn = tint < 0.3 ? -0.085 : tint < 0.55 ? 0.0 : tint < 0.88 ? 0.085 : 0.2;
                float a = turn * 6.2832;
                float3 k = 0.57735;
                float3 c = colour * cos(a) + cross(k, colour) * sin(a) + k * dot(k, colour) * (1.0 - cos(a));
                float grey = dot(c, float3(0.299, 0.587, 0.114));
                float vivid = tint < 0.3 ? 0.55 : tint < 0.55 ? 1.7 : 1.5;
                float light = tint < 0.3 ? 1.25 : 1.0;
                return max(lerp(grey, c, vivid), 0.0) * light * (0.7 + 0.5 * shade);
            }

            // Bits in the liquid (vomit's, feces'): where one lies (0 or 1, cut hard), how the surface leans there along
            // world X and Z, how light it is, and a pick for its colour (0 to 1). Big chunks and small ones, the more and the
            // bigger the lumpier it is; a speckled liquid has fine flecks between them too.
            float Liquid_Lump(float2 at, float lumps, float speckle, out float2 lean, out float shade, out float tint)
            {
                float inside = 0.0;
                lean = 0.0;
                shade = 1.0;
                tint = 0.5;
                float amount = saturate(lumps);
                Liquid_Bits(at, 0.4, lerp(0.28, 0.42, amount), amount * 0.6, inside, lean, shade, tint);
                Liquid_Bits(at, 1.1, 0.32, amount * 0.7, inside, lean, shade, tint);
                Liquid_Bits(at, 1.7, 0.4, amount * speckle * 0.9, inside, lean, shade, tint);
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

            // Which way one copy of the ripples tilts the surface at a point of their pattern.
            float2 Liquid_RippleTilt(float2 at, float2 flow)
            {
                const float delta = 0.15;
                float here = Liquid_Ripple(at, flow);
                float x = Liquid_Ripple(at + float2(delta, 0.0), flow);
                float z = Liquid_Ripple(at + float2(0.0, delta), flow);
                return float2(x - here, z - here) / delta;
            }

            // Which way the ripples tilt the surface here, along world X and Z, scale times _RippleScale to the metre
            // (seed sets them apart). In still air they drift slowly; in wind they ride down it with the chop and stand
            // up more, the harder it blows (owner, 2026-12-12: the surface goes with the wind). The copies are blended
            // keeping their spread, so the glints don't dim while one hands over to the other.
            float2 Liquid_Ripples(float2 positionXZ, float2 run, float scale, float seed)
            {
                float rippleScale = _RippleScale * scale;
                float2 flow = _Time.y * (_RippleSpeed * rippleScale) * float2(0.7, 0.4);
                float windy = Liquid_Windy(run);
                if (windy <= 0.0)
                {
                    return Liquid_RippleTilt(positionXZ * rippleScale + seed, flow);
                }

                float2 along = run / length(run);
                float3 ride = Liquid_Ride(positionXZ, 0.2);
                float2 travel = along * (min(length(run) * _ChopSpeed, RideMost) * RidePeriod);
                float2 a = Liquid_RippleTilt((positionXZ - travel * ride.x) * rippleScale + seed, flow);
                float2 b = Liquid_RippleTilt((positionXZ - travel * ride.y) * rippleScale + seed + 7.3, flow);
                float handOver = ride.z * saturate(windy * 10.0);
                float spread = rsqrt(1.0 - 2.0 * handOver + 2.0 * handOver * handOver);
                return (a * (1.0 - handOver) + b * handOver) * (spread * (1.0 + windy));
            }

            // One layer of caustics: the edges between cells whose points wander, bright where two cells meet.
            float Liquid_CausticLayer(float2 p, float time)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                float nearest = 8.0;
                float next = 8.0;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 c = cell + float2(x, y);
                        float2 seed = float2(Liquid_Hash(c), Liquid_Hash(c + 19.1));
                        float2 spot = float2(x, y) + 0.5 + 0.4 * sin(time + seed * 6.2832);
                        float d = length(spot - f);
                        next = d < nearest ? nearest : min(next, d);
                        nearest = min(nearest, d);
                    }
                }

                return 1.0 - smoothstep(0.0, 0.2, next - nearest);
            }

            // Light the surface's tilt gathers on the floor under it: two layers of lines drifting apart, brighter where
            // they cross.
            float Liquid_Caustics(float2 positionXZ)
            {
                float2 p = positionXZ * _CausticScale;
                float a = Liquid_CausticLayer(p, _Time.y * 0.9);
                float b = Liquid_CausticLayer(p * 1.37 + 5.3, _Time.y * -0.7);
                return max(a, b) * 0.7 + min(a, b) * 0.3;
            }

            // The marks of a liquid (FloorLiquidTraits): all drawn from where they lie in the world, how deep the liquid is
            // and the time, never from the eye, so nothing moves when the camera turns (owner, 2026-12-12).

            // Droplets past the edge, flung there: whether a point is on one, where the liquid's depth (in shares of the
            // edge's) has thinned to nothing. Each cell of a fine grid holds at most one, wholly inside it, nearer the edge
            // more of them.
            float Liquid_Spatter(float2 at, float spatter, float near)
            {
                const float size = 0.07;
                float2 cell = floor(at / size);
                float keep = Liquid_Hash(cell + 3.7);
                float radius = size * (0.14 + 0.24 * Liquid_Hash(cell + 9.1));
                float2 centre = (cell + 0.5) * size + (float2(Liquid_Hash(cell), Liquid_Hash(cell + 5.3)) - 0.5) * (size - 2.0 * radius);
                float off = length(at - centre);
                float drop = saturate((radius - off) / max(fwidth(off), 1e-5) + 0.5);
                return drop * step(keep, spatter * (0.02 + 0.73 * near * near));
            }

            // Froth, as foam on stirred water: clumps in three sizes with gaps and holes between, cut hard like the rest.
            // density 0 is none and 1 nearly all; it thins out in broken patches, not an even fade. In the world, drifting
            // slowly, so it holds still as the camera turns.
            float Liquid_Froth(float2 at, float density)
            {
                if (density <= 0.0)
                {
                    return 0.0;
                }

                float2 drift = _Time.y * float2(0.04, -0.03);
                float clumps = Liquid_Noise(at * 9.0 + drift) * 0.55 + Liquid_Noise(at * 23.0 - drift * 2.0 + 5.1) * 0.3
                    + Liquid_Noise(at * 61.0 + 9.7) * 0.15;
                float cut = clumps - (1.0 - density);
                return saturate(cut / max(fwidth(cut), 1e-4) + 0.5);
            }

            // Bubbles on a fizzy liquid: rings that swell for a moment and pop, each on its own beat, more where it runs
            // thin along its edge.
            float Liquid_Bubbles(float2 at, float fizz, float edge)
            {
                const float size = 0.05;
                float2 cell = floor(at / size);
                if (Liquid_Hash(cell + 1.9) > fizz * lerp(0.1, 0.45, edge))
                {
                    return 0.0;
                }

                float beat = 1.2 + 1.6 * Liquid_Hash(cell + 7.7);
                float age = frac(_Time.y / beat + Liquid_Hash(cell + 2.3));
                float most = size * (0.12 + 0.18 * Liquid_Hash(cell + 4.1));
                float radius = most * smoothstep(0.0, 0.7, age);
                float2 centre = (cell + 0.5) * size + (float2(Liquid_Hash(cell + 6.6), Liquid_Hash(cell + 8.8)) - 0.5) * (size - 2.0 * most);
                float off = length(at - centre);
                float width = max(fwidth(off), 1e-5);
                float skin = saturate((size * 0.07 - abs(off - radius)) / width + 0.5);
                return skin * step(age, 0.85);
            }

            // One look at the rainbow swirls, from a film thickness that winds over the floor (Liquid_Sheen).
            float4 Liquid_SheenAt(float2 at, float seed)
            {
                float2 warp = float2(Liquid_Noise(at * 0.9 + 3.3 + seed), Liquid_Noise(at * 0.9 + 8.1 + seed)) - 0.5;
                float2 p = at * 1.6 + warp * 1.4;
                float film = Liquid_Noise(p) * 0.6 + Liquid_Noise(p * 2.3 + 12.0) * 0.4;
                float3 colour = 0.5 + 0.5 * cos(6.2832 * (film * 1.7 + float3(0.0, 0.33, 0.67)));
                float bands = smoothstep(0.38, 0.5, film) * (1.0 - smoothstep(0.64, 0.78, film));
                return float4(colour, bands);
            }

            // Rainbow swirls, as oil on a wet floor: the colours a thin film shows, wandering slowly where it lies still
            // and carried the way it runs. Carried as a flow map is: two copies, each pushed along for a few seconds and
            // then started again, faded in turn, so the run moves them without tearing them. x, y, z its colour, w how much
            // of it shows here.
            float4 Liquid_Sheen(float2 at, float2 run)
            {
                float2 wander = float2(sin(_Time.y * 0.07), cos(_Time.y * 0.05)) * 0.6;
                float phase = frac(_Time.y * 0.25);
                float4 first = Liquid_SheenAt(at + wander - run * (phase * 0.6), 0.0);
                float4 second = Liquid_SheenAt(at + wander - run * (frac(phase + 0.5) * 0.6), 5.7);
                return lerp(second, first, 1.0 - abs(1.0 - 2.0 * phase));
            }

            // Long soft streaks, as a gel smeared over the floor: bands drawn out along the world's X, bent this way and
            // that over a few metres so they curve.
            float Liquid_Smears(float2 at)
            {
                float bend = Liquid_Noise(at * 0.25 + 4.4) * 6.0;
                float2 p = float2(at.x * 0.7, (at.y + bend) * 5.0);
                float n = Liquid_Noise(p) * 0.7 + Liquid_Noise(p * 2.1 + 7.0) * 0.3;
                return smoothstep(0.55, 0.78, n);
            }

            // Hovering without gravity. A pool lifts off where it lies and swells into a lens: fat where it stands deepest and
            // closed at its rim, bobbing and wobbling in place. All of it is this deformation; the liquid itself stays put.
            // Its outline creeps, stretches and pinches off, in place of the ragged edge it has lying down.
            // It is shaped by the thin mounds and by how high the pool's level stands (over: metres, without its bank), never by
            // the depth: a level's bank rises within a cell of the mesh, and cut there the outline followed the cells, square.
            float Liquid_Mound(float amount, float depth)
            {
                return min(amount * _LiquidPeakDepth, depth);
            }

            float Liquid_FloatEdge(float2 at)
            {
                return _FloatEdge * (0.75 + 0.5 * Liquid_Noise(at * 2.1 + _Time.y * float2(0.16, -0.12)));
            }

            // How deep its mounds count as here: lumps and strands of it swell and thin, pulled out of shape, so a film necks
            // into beads and tendrils and a full tile only stands uneven.
            float Liquid_FloatDepth(float mound, float over, float2 at)
            {
                float2 pull = float2(Liquid_Noise(at * 1.9 + _Time.y * float2(0.09, 0.05)),
                    Liquid_Noise(at * 1.9 + 23.1 - _Time.y * float2(0.06, 0.08))) - 0.5;
                float2 p = at + pull * 0.6;
                // A full tile stands so fat that small lumps would be creases, finer than the mesh's cells: it has broad ones.
                float fullness = smoothstep(0.0, 0.06, over);
                float lumps = lerp(Liquid_Noise(p * 3.1 + _Time.y * 0.11), Liquid_Noise(p * 7.3 - _Time.y * 0.17 + 5.5),
                    0.4 - 0.32 * fullness);
                float ragged = _FloatRagged * (1.0 - 0.68 * fullness);
                return mound * lerp(1.0, 0.15 + 1.75 * smoothstep(0.15, 0.85, lumps), ragged);
            }

            float Liquid_FloatThickness(float mound, float over, float edge)
            {
                // Rounded at the rim, and held under its thickest however deep it lay; a flood's is half as thick as it was deep.
                // Past a full tile's rim, where nothing is drawn, it runs on below nothing: so top and underside cross at the rim
                // inside the mesh's cell there. Stopped at nothing, they met at the next vertex out and the rim gaped in teeth.
                // A film stops at nothing: its strands are finer than the cells, and would be pulled inside out into shards.
                float inside = abs(mound - edge);
                float dome = saturate(inside / max(_LiquidPeakDepth * 0.5, 1e-5));
                float fat = pow(max(inside, 1e-7), 0.65) * _FloatPuff + over * _FloatFill * dome * sqrt(dome);
                float thickest = max(_FloatThickest + over * 0.5, 1e-3);
                return (mound < edge ? -smoothstep(0.0, 0.06, over) : 1.0) * thickest * (1.0 - exp(-fat / thickest));
            }

            float Liquid_FloatWobble(float2 at)
            {
                float slow = Liquid_Noise(at * 1.6 + _Time.y * float2(0.33, -0.25));
                float quick = Liquid_Noise(at * 3.4 + _Time.y * float2(-0.47, 0.41));
                return slow * 0.7 + quick * 0.3 - 0.5;
            }

            float3 Liquid_Float(float3 positionWS, float2 at, float mound, float over, float lifted)
            {
                float thick = Liquid_FloatThickness(Liquid_FloatDepth(mound, over, at), over, Liquid_FloatEdge(at));
                // Each stretch of it hovers and bobs at its own height and beat, slowly changing over a few metres.
                float place = Liquid_Noise(at * 0.35 + 8.7);
                float middle = _FloatHeight * (0.7 + 0.6 * place) + sin(_Time.y * 1.1 + place * 14.0) * _FloatBob + over * 0.5;
                float wobble = Liquid_FloatWobble(at) * thick * _FloatWobble;
                float side = _FloatLayer < 0.5 ? thick * 0.6 + wobble : wobble * 0.5 - thick * 0.4;
                float2 sway = float2(Liquid_Noise(at * 0.8 + _Time.y * 0.21), Liquid_Noise(at * 0.8 + 31.7 - _Time.y * 0.18)) - 0.5;
                positionWS.xz += TransformObjectToWorldDir(float3(sway.x, 0.0, sway.y), false).xz * (_FloatSway * lifted);
                // Its shadow stays on the floor under it.
                positionWS.y += _FloatLayer > 1.5 ? 0.0 : (middle + side) * lifted;
                return positionWS;
            }

            Varyings LiquidVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                float3 positionWS = position.positionWS;
                float2 deck = Liquid_Deck(positionWS);
                // As the floor lies: LiquidFrag turns it to the world once its waves and ripples are on it.
                float3 normal = SafeNormalize(input.normalOS);

                // Deep liquid rises and falls with its waves and the wind's chop; a film doesn't. A trough never sinks
                // through to the floor. The light follows their slope per pixel (LiquidFrag): the vertices lie further
                // apart than the waves' cells.
                float stirred = saturate((input.data.x - _DeepFrom) / _DeepFrom) * (1.0 - saturate(input.data.w));
                if (stirred > 0.0)
                {
                    float lift = Liquid_Chop(deck, input.data.yz);
                    if (_LiquidWavesArea.w > 0.5)
                    {
                        lift += Liquid_Wave(deck);
                    }

                    positionWS.y += max(lift, -0.6 * input.data.x) * stirred;
                }

                output.lifted = float4(_LiquidFloat.x * (1.0 - saturate(input.held.x)), deck, input.held.y);
                if (output.lifted.x > 0.0)
                {
                    // Up from the floor it lay on, not from its surface, and lit by its mounds: neither has the level's bank.
                    positionWS.y -= input.data.x * output.lifted.x;
                    positionWS = Liquid_Float(positionWS, deck, Liquid_Mound(input.surface.w, input.data.x), input.held.y, output.lifted.x);
                    normal = normalize(lerp(normal, normalize(float3(input.held.z, 1.0, input.held.w)), saturate(output.lifted.x)));
                }

                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = normal;
                output.liquid = input.data;
                output.deep = input.deep;
                output.thin = input.thin;
                output.surface = input.surface;
                output.bits = input.bits;
                output.marks = input.marks;
                return output;
            }

            half4 LiquidFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                // From here on input.positionWS.xz is where it lies on the floor's own tiles (Liquid_Deck).
                float3 positionWS = input.positionWS;
                input.positionWS.xz = Liquid_Deck(positionWS);

                // How much of it is frozen, and how strongly it burns. Nothing rides down the wind on ice.
                float frozen = saturate(input.liquid.w);
                float burning = saturate(-input.liquid.w);
                float2 run = input.liquid.yz * (1.0 - frozen);
                float thinned = Liquid_Streaks(input.positionWS.xz, run);
                float depth = input.liquid.x * thinned;

                // The edge: where the depth falls under a threshold that wobbles over the floor.
                float2 p = input.positionWS.xz * _NoiseScale;
                float wobble = Liquid_Noise(p) * 0.65 + Liquid_Noise(p * 2.7 + 17.0) * 0.35;
                float edge = _EdgeDepth * (1.0 + _EdgeNoise * (wobble * 2.0 - 1.0));
                float floating = saturate(input.lifted.x);
                // Fully lifted (a settled lift is a hair under 1): what only lying liquid shows, a film's gaps and foam, is
                // left out. Hovering is the only thing that skips work here, so lying liquid draws as it always has.
                bool hovering = floating > 0.999;
                float2 rest = input.lifted.yz;
                // Its outline is its depth's lying and its mounds' lifted off: the same line on the floor, as a level only
                // rises inside the edge.
                float outline = depth;
                float full = input.lifted.w;
                float lay = Liquid_Mound(input.surface.w, input.liquid.x) * thinned;
                [branch] if (floating > 0.0)
                {
                    float drawn = Liquid_FloatDepth(lay, full, rest);
                    edge = lerp(edge, Liquid_FloatEdge(rest), floating);
                    outline = lerp(lay, drawn, floating);
                    depth = lerp(depth, drawn, floating);
                }

                // Hovering, its sides can stand edge-on to the view, where the depth races across a pixel: left to smooth over
                // all of that, they drew as hairlines on either side of the outline. So it smooths little, and only inward.
                float width = clamp(fwidth(outline), 1e-7, floating > 0.0 ? edge * 0.12 : 1.0);
                float coverage = saturate((outline - edge) / width + 0.5 * (1.0 - floating));

                // A film (liquid standing under _BreakLevel over its thin mounds, whose depth surface.w counts) breaks into
                // patches instead of tinting the floor evenly: dry gaps open where its patch pattern is lowest, more of them
                // where its mounds thin out. Patches stay where they are; a pool standing deeper stays whole, and so does a
                // lumpy one (vomit, feces), which lies in a splat as /tg/'s does, and a puddle that hasn't run onto the tiles
                // beside (bits.y): a pee or a splash. Only a film run thin over the floor breaks up.
                float over = max(input.liquid.x - input.surface.w * _LiquidPeakDepth, 0.0);
                float film = (1.0 - smoothstep(_BreakLevel * 0.5, _BreakLevel, over))
                    * (1.0 - saturate((input.surface.y + input.bits.y + input.bits.w) / max(input.surface.w, 1e-4)))
                    * (1.0 - floating);
                float gaps = film * (_BreakShare + (0.8 - _BreakShare) * saturate(1.0 - input.surface.w * 0.5));
                float2 at = input.positionWS.xz * _BreakScale;
                float patch = 1.0;
                [branch] if (!hovering)
                {
                    patch = Liquid_Noise(at) * 0.7 + Liquid_Noise(at * 2.3 + 41.0) * 0.3 + (wobble - 0.5) * 0.15;
                    coverage = min(coverage, saturate((patch - gaps) / max(fwidth(patch), 1e-4) + 0.5));
                }

                // Spatter: droplets just past the edge, where the mounds have thinned under it toward nothing.
                float spatter = input.marks.z / max(input.surface.w, 1e-4) * (1.0 - floating);
                [branch] if (spatter > 0.01)
                {
                    float near = saturate(depth / max(edge, 1e-6));
                    coverage = max(coverage, Liquid_Spatter(input.positionWS.xz, spatter, near) * step(depth, edge));
                }

                // Its shadow and underside show only as far as it is off the floor.
                coverage *= _FloatLayer > 0.5 ? floating : 1.0;
                clip(coverage - 0.004);

                // Hovering, its shadow is soft and lies under it; and it is shaded as deep as it has swollen, not as the film
                // it lay as, so deep liquid's murk, ripples and glints show in it.
                float shell = Liquid_FloatThickness(outline, full, edge);
                float swollen = max(shell, 0.0);
                if (_FloatLayer > 1.5)
                {
                    float shade = _FloatShadow * smoothstep(0.0, 0.12, swollen);
                    return half4(0.0, 0.0, 0.0, shade * coverage);
                }

                // The underside is drawn dark under the top, seen through it and round its rim: it leaves out what wouldn't
                // show there (its ripples and wobble's tilt, highlights, crests, the floor bent through it and its caustics),
                // which made it cost most of a hovering pool's GPU time (liquids-zero-g.md, Pitfalls).
                bool underside = _FloatLayer > 0.5;

                input.liquid.x = lerp(input.liquid.x, swollen, floating);

                // What lies here, and x: its shine, y: its lumps, z: its glow.
                float amount = max(input.surface.w, 1e-4);
                float4 deep = input.deep / amount;
                float4 thin = input.thin / amount;
                float3 look = input.surface.xyz / amount;

                // Hovering, it is its deep colour where it stands fat and its thin one where it is drawn out.
                float thick = lerp(saturate(depth / _FullDepth), smoothstep(0.015, 0.15, swollen), floating);
                float4 body = lerp(thin, deep, thick);
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);

                // Deep liquid: what the eye looks through to what lies under it, and what pokes up close under it. All
                // of it fades out to a film's depth, worked out everywhere so the edges' derivatives hold.
                float deepness = saturate((input.liquid.x - _DeepFrom) / _DeepFrom);
                float moving = deepness * (1.0 - frozen);
                float surfaceEye = -TransformWorldToView(positionWS).z;
                float below;
                [branch] if (underside && hovering)
                {
                    below = swollen / max(viewDirWS.y, 0.3);
                }
                else
                {
                    below = max(Liquid_SceneEyeDepth(GetNormalizedScreenSpaceUV(input.positionCS)) - surfaceEye, 0.0);
                    // Hovering, the eye looks through the lens, not through all the air under it.
                    below = lerp(below, min(below, swollen / max(viewDirWS.y, 0.3)), floating);
                }

                // Over the void (a sheet running off into space) nothing lies under it for metres: it is taken to stand
                // over its own depth, not metres of murk, and is drawn more solid (below), so it is seen going.
                float overVoid = saturate((below - 1.5) / 1.5);
                below = lerp(below, input.liquid.x / max(viewDirWS.y, 0.2), overVoid);

                // Capped short of solid, so the floor and its caustics still show darker and bluer under deep water
                // rather than one milky haze over it (owner, 2026-12-13).
                float murk = (1.0 - exp(-below * _Murk * 0.45)) * deepness * 0.7;
                body.rgb = lerp(body.rgb, deep.rgb * _MurkShade, murk);
                body.a = lerp(body.a, 1.0, murk);
                #if defined(_LIQUID_DETAIL)
                    // Patches of it a little lighter or darker, and clearer or cloudier.
                    float drift = Liquid_Noise(input.positionWS.xz * 0.6 + 3.1) * 0.65 + Liquid_Noise(input.positionWS.xz * 1.9) * 0.35;
                    // What hides the floor (blood, oil: opacity 1) keeps hiding it, so only see-through liquid changes how
                    // much it lets through, and only it gets the shallow band.
                    float clear = saturate(1.0 - body.a);
                    body.rgb *= 1.0 + _Variation * (drift - 0.5) * 0.5;
                    body.a = saturate(body.a + _Variation * (drift - 0.5) * 2.4 * body.a * clear);
                    // The shallow band: where it stands under _ShallowTo (its line wobbling like the edge's) it is nearer
                    // its thin colour and clearer, cut hard, so a pool's edge reads as a band.
                    float shallowTo = _ShallowTo * (0.8 + 0.4 * wobble);
                    float shallow = saturate((shallowTo - input.liquid.x) / max(fwidth(input.liquid.x), 1e-5) + 0.5)
                        * saturate(clear * 2.0);
                    body.rgb = lerp(body.rgb, thin.rgb, shallow * _ShallowLight);
                    body.a = lerp(body.a, body.a * body.a, shallow * _ShallowClear);
                #endif

                // Foam round what stands up through it: solid against it, breaking up into clumps further out, out to
                // twice _FoamWidth; its lightness varies a little, so it isn't one flat white.
                float foamNear = saturate(1.0 - below / max(_FoamWidth * 2.0, 1e-4));
                float gate = saturate((input.liquid.x - _DeepFrom) / max(fwidth(input.liquid.x), 1e-5) + 0.5);
                // Only what stands up through it, closer under it than its own floor seen along this view: shallow
                // liquid doesn't foam all over where its floor is near.
                float floorBelow = input.liquid.x / max(viewDirWS.y, 0.2);
                float raised = saturate((floorBelow * 0.7 - below) / max(fwidth(below), 1e-4) + 0.5);
                float foam = 0.0;
                float foamShade = 1.0;
                [branch] if (!hovering)
                {
                    foam = Liquid_Froth(input.positionWS.xz, foamNear * foamNear * 1.3) * gate * raised
                        * (_FoamWidth > 0.0 ? 1.0 : 0.0);
                    foam *= (1.0 - frozen) * (1.0 - floating);
                    foamShade = 0.72 + 0.28 * Liquid_Noise(input.positionWS.xz * 31.0 + 2.2);
                }

                body.rgb = lerp(body.rgb, lerp(body.rgb, 1.0, _FoamLight * foamShade), foam);
                body.a = lerp(body.a, 1.0, foam);

                // The wind's pull: bands of its own colours, its thin one lighter and its deep one darker, drawn out along
                // the run and riding down it, more of them the harder it blows, cut hard, so the liquid itself is seen
                // pulled along (owner, 2026-12-12: not only its highlights).
                // Not one flat tone: a light band has a lighter core and is torn into strands along its length, and the
                // bands lie thicker in some places than others (owner, 2026-12-12: too homogenous).
                float4 flow = Liquid_Flow(input.positionWS.xz, run);
                float bands = _LaneShare * flow.w * (0.4 + 1.2 * flow.z);
                float bandEdge = max(fwidth(flow.x), 1e-4);
                float pulled = _LaneLight * saturate(flow.w * 3.0);
                float strand = saturate((flow.y - 0.45) / max(fwidth(flow.y), 1e-4) + 0.5);
                float lighter = saturate((flow.x - (1.0 - bands)) / bandEdge + 0.5) * pulled * lerp(0.35, 1.0, strand);
                float core = saturate((flow.x - (1.0 - bands * 0.35)) / bandEdge + 0.5) * pulled * strand;
                float darker = saturate((bands - flow.x) / bandEdge + 0.5) * pulled;
                body.rgb = lerp(body.rgb, deep.rgb * 0.7, darker);
                body.rgb = lerp(body.rgb, lerp(thin.rgb, 1.0, 0.15), lighter);
                body.rgb = lerp(body.rgb, lerp(thin.rgb, 1.0, 0.5), core);
                body.a = lerp(body.a, 1.0, max(max(lighter, core), darker * 0.6));

                // Over the void it is more solid, toward its thin colour: a stream of it, not a hole's darkness through it.
                body.rgb = lerp(body.rgb, thin.rgb, overVoid * 0.4);
                body.a = lerp(body.a, max(body.a, 0.85), overVoid);

                // Ice: its own tint paled toward the ice colour and nearly solid, frosted white where it is thin and in
                // patches, crazed with fine light cracks.
                float frost = 0.0;
                [branch] if (frozen > 0.0)
                {
                    frost = saturate((1.0 - thick) * 0.55 + (Liquid_Noise(input.positionWS.xz * 7.0 + 5.3) - 0.5) * 0.5);
                    float crack = Liquid_Cracks(input.positionWS.xz * _IceCrackScale);
                    // Not every cell's edge: the cracks run in broken lines, some patches of the ice whole.
                    float broken = saturate((Liquid_Noise(input.positionWS.xz * 1.3 + 9.1) - 0.35) * 4.0);
                    float cracks = saturate((_IceCrackWidth - crack) / max(fwidth(crack), 1e-4) + 0.5) * saturate(thick * 3.0) * broken;
                    float3 ice = lerp(lerp(body.rgb, _IceColour.rgb * lerp(1.0, body.rgb, 0.35), _IceShare), 1.0, frost * 0.6);
                    body.rgb = lerp(body.rgb, lerp(ice, 1.0, cracks * 0.35), frozen);
                    body.a = lerp(body.a, max(body.a, _IceOpacity), frozen);
                }

                // Burning: darker, with its heat glowing through, flickering.
                float flicker = 0.0;
                [branch] if (burning > 0.0)
                {
                    flicker = burning * (0.55 + 0.45 * Liquid_Noise(input.positionWS.xz * 2.3 + _Time.y * float2(2.1, -1.7)));
                    body.rgb *= 1.0 - 0.35 * burning;
                }

                // Hovering, its rim rounds over and its wobble tilts it.
                [branch] if (floating > 0.0)
                {
                    const float reach = 0.05;
                    float2 here = rest;
                    float2 slope = 0.0;
                    [branch] if (!underside)
                    {
                        slope = float2(
                            Liquid_FloatWobble(here + float2(reach, 0.0)) - Liquid_FloatWobble(here - float2(reach, 0.0)),
                            Liquid_FloatWobble(here + float2(0.0, reach)) - Liquid_FloatWobble(here - float2(0.0, reach)))
                            * (swollen * _FloatWobble / (2.0 * reach));
                        slope += (float2(Liquid_FloatThickness(Liquid_FloatDepth(lay, full, here + float2(reach, 0.0)), full, edge),
                            Liquid_FloatThickness(Liquid_FloatDepth(lay, full, here + float2(0.0, reach)), full, edge)) - shell) * (0.6 / reach);
                    }

                    float2 round = normalWS.xz * 2.5 - slope;
                    normalWS = normalize(lerp(normalWS, float3(round.x, normalWS.y, round.y), floating));
                }

                // The waves tilt the surface, so the light runs over them.
                [branch] if (_LiquidWavesArea.w > 0.5 && moving > 0.0)
                {
                    float2 slope = Liquid_WaveSlope(input.positionWS.xz) * moving;
                    normalWS = normalize(normalWS - float3(slope.x, 0.0, slope.y));
                }

                // So does the wind's chop, but its faces don't light up like the waves' (they lit broad flat patches
                // seen low over it).
                [branch] if (moving > 0.0)
                {
                    float2 chop = Liquid_ChopSlope(input.positionWS.xz, run) * moving;
                    normalWS = normalize(normalWS - float3(chop.x, 0.0, chop.y));
                }

                // The ripples fade out as it gets deep: over a deep pool they read as a tiled normal map, bending the floor
                // under it and breaking its light into a haze (owner, 2026-12-13). Its waves and the wind's chop stay.
                float rippling = moving * lerp(1.0, 0.15, smoothstep(0.12, 0.5, input.liquid.x) * (1.0 - floating));
                float2 tilt = 0.0;
                [branch] if (!underside)
                {
                    tilt = Liquid_Ripples(input.positionWS.xz, run, 1.0, 0.0) * (_RippleStrength * rippling);
                    #if defined(_LIQUID_DETAIL)
                        // Finer ripples over them, three times smaller, so the glints come in many small pieces.
                        tilt += Liquid_Ripples(input.positionWS.xz, run, 3.3, 11.0) * (_RippleStrength * _FineRipples * rippling);
                    #endif
                }

                normalWS = normalize(normalWS - float3(tilt.x, 0.0, tilt.y));

                if (look.y > 0.01)
                {
                    float2 lean;
                    float shade;
                    float tint;
                    float lump = Liquid_Lump(input.positionWS.xz, look.y, input.bits.x / amount, lean, shade, tint);
                    float3 bit = body.rgb * (_LumpLight * shade);
                    bit = lerp(bit, Liquid_Speck(body.rgb, tint, shade), saturate(input.bits.x / amount));
                    body.rgb = lerp(body.rgb, min(bit, 1.0), lump);
                    body.a = lerp(body.a, 1.0, lump);
                    normalWS = normalize(normalWS + float3(lean.x, 0.0, lean.y));
                }

                // Its marks (FloorLiquidTraits): x its sheen, y its fizz, z its spatter (above), w its rim darkened drying;
                // and from bits, z its streaks.
                float4 marks = input.marks / amount;
                float streaks = input.bits.z / amount;
                // Its rim: the band a few centimetres inside its outline as drawn, the depth's cut or a film's gap,
                // whichever is nearer. Measured in metres over the floor (a pixel's own width there), so it is as wide
                // seen from any side.
                float pixelWorld = max(length(ddx(input.positionWS.xz)), length(ddy(input.positionWS.xz)));
                float fromCut = (depth - edge) / width * pixelWorld;
                float fromGap = film > 0.01 ? (patch - gaps) / max(fwidth(patch), 1e-4) * pixelWorld : 1e4;
                float rimBand = 1.0 - smoothstep(0.015, 0.05, min(fromCut, fromGap));
                [branch] if (marks.x > 0.01)
                {
                    // Over half, the swirls lie all over it; under, only along its thin edge (welding fuel).
                    float4 sheen = Liquid_Sheen(input.positionWS.xz, run);
                    float everywhere = saturate(marks.x * 2.0 - 1.0);
                    float shown = max(everywhere, saturate(marks.x * 2.0) * rimBand) * sheen.w * (1.0 - frozen);
                    body.rgb += sheen.rgb * (0.13 * shown);
                }

                [branch] if (streaks > 0.01)
                {
                    float smear = Liquid_Smears(input.positionWS.xz) * streaks;
                    body.rgb = lerp(body.rgb, lerp(thin.rgb, 1.0, 0.45), smear * 0.8);
                    body.a = lerp(body.a, max(body.a, 0.7), smear * 0.5);
                }

                [branch] if (marks.y > 0.01)
                {
                    float bubble = Liquid_Bubbles(input.positionWS.xz, marks.y, max(rimBand, 1.0 - thick)) * (1.0 - frozen);
                    body.rgb = lerp(body.rgb, lerp(thin.rgb, 1.0, 0.5), bubble * 0.7);
                    body.a = lerp(body.a, 1.0, bubble * 0.6);
                }

                [branch] if (marks.w > 0.01)
                {
                    // An opaque rim of its own deep colour, darker, round a paler middle, as a drink dries to a ring: on a
                    // see-through stain (urine) it is its colour gathered at the edge; on a dark one (blood) the rim going
                    // black first.
                    float ring = marks.w * rimBand;
                    body.a *= 1.0 - 0.35 * marks.w * (1.0 - rimBand);
                    body.rgb = lerp(body.rgb, deep.rgb * 0.6, ring);
                    body.a = lerp(body.a, 1.0, ring * 0.9);
                }

                #if defined(_LIQUID_DETAIL)
                    // Froth on the crests the waves stand up to, thicker the higher they stand, in clumps (it was the faces
                    // turned toward the eye lit flat, which slid about as the camera turned).
                    [branch] if (!underside)
                    {
                        float crestHeight = _LiquidWavesArea.w > 0.5 ? Liquid_Wave(input.positionWS.xz) : 0.0;
                        float crestDensity = saturate((crestHeight - _CrestFrom * 0.25) / (_CrestFrom * 0.5)) * moving;
                        float crest = Liquid_Froth(input.positionWS.xz * 2.4 + 3.7, crestDensity * 0.55);
                        float crestShade = 0.7 + 0.3 * Liquid_Noise(input.positionWS.xz * 27.0 + 6.1);
                        body.rgb = lerp(body.rgb, lerp(thin.rgb, 1.0, 0.8 * crestShade), crest * saturate(_CrestLight * 3.0));
                        body.a = lerp(body.a, 1.0, crest * 0.8);
                    }
                #endif

                // Its shape is done: from the floor's own directions to the world's, for the light and the eye.
                float2 deckTilt = normalWS.xz;
                normalWS = TransformObjectToWorldNormal(normalWS);

                // Hovering, its rounded side catches the light: paler and more solid where it turns away from the eye.
                float glance = saturate(1.0 - dot(normalWS, viewDirWS));
                float rimLight = glance * glance * _FloatRim * floating * (1.0 - frozen);
                body.rgb = lerp(body.rgb, lerp(thin.rgb, 1.0, 0.35), rimLight);
                body.a = lerp(body.a, 1.0, rimLight);

                // And it gleams: hard-cut streaks on the slopes that face up and one way, over its lumps and ripples, broken up.
                // As if seen from mostly above, like the highlight, so they don't slide as the camera turns.
                [branch] if (floating > 0.0 && _FloatLayer < 0.5)
                {
                    float3 above = normalize(lerp(viewDirWS, float3(0.0, 1.0, 0.0), _ViewSteady));
                    float facing = dot(normalWS, normalize(normalize(float3(0.75, 1.0, 0.5)) + above));
                    float streak = facing - 0.985 - 0.02 * (Liquid_Noise(rest * 13.0 + _Time.y * 0.3) - 0.35);
                    float gleam = saturate(streak / max(fwidth(streak), 1e-4) + 0.5) * _FloatGleam * floating * (1.0 - frozen)
                        * saturate(look.x * 2.0);
                    body.rgb = lerp(body.rgb, lerp(thin.rgb, 1.0, 0.85), gleam);
                    body.a = lerp(body.a, 1.0, gleam);
                }

                // Its underside, seen through it and round its rim: its deep colour in its own shade, with no light of its own.
                if (_FloatLayer > 0.5)
                {
                    body.rgb = lerp(body.rgb, deep.rgb, 0.5) * 0.55;
                    look.x = 0.0;
                }

                StationSurface surface;
                surface.albedo = body.rgb;
                surface.emission = body.rgb * look.z + _BurnColour.rgb * (_BurnGlow * flicker);
                surface.normalWS = normalWS;
                surface.positionWS = positionWS;
                // The highlight is taken as if seen from mostly straight above, so it stays on the pool's rim by the
                // lights instead of sliding across the pool as the camera turns.
                surface.viewDirWS = normalize(lerp(viewDirWS, float3(0.0, 1.0, 0.0), _ViewSteady));
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;

                // The highlight, cut hard: where the lights' gloss passes the cut, a flat patch in their colour.
                half3 specular = 0.0;
                half3 colour;
                [branch] if (underside)
                {
                    // No light of its own (look.x is 0): its highlights would only be thrown away.
                    colour = Station_Shade(surface);
                }
                else
                {
                    #if defined(_LIQUID_DETAIL)
                        colour = Station_ShadeSpecular(surface, _GlintPower, specular);
                    #else
                        colour = Station_ShadeSpecular(surface, _GlossPower, specular);
                    #endif
                }

                half3 lit = colour;
                half level = max(specular.r, max(specular.g, specular.b));
                half cut = smoothstep(_HighlightCut, _HighlightCut + max(fwidth(level), 0.01), level);
                // A film lies nearly flat, so a lamp above it showed as one broad flat patch, like spilt paint. On a film
                // the highlight shows only where the surface tilts (its rim, a lump), from _RimTilt; deeper liquid keeps
                // all of it, broken into glints by its ripples.
                half rim = smoothstep(_RimTilt, _RimTilt * 2.0, length(normalWS.xz));
                half shine = saturate(look.x * _Gloss) * lerp(lerp(rim, 1.0, deepness), 1.0 - frost * 0.8, frozen);
                colour += specular / max(level, 0.001) * (cut * shine);

                // A highlight lies on the surface, so it shows whole however see-through the liquid is.
                half hide = lerp(body.a, 1.0, cut * shine);
                #if defined(_LIQUID_DETAIL)
                    // The floor it lets through: darker where wet (some patches more), bent by the surface's tilt the more
                    // the further the eye looks through it (not where something stands in front of the surface there, a
                    // leg, which would be pulled into it), with caustic lines on it under deep liquid where a light reaches.
                    // Added as the change from the straight view, so what was drawn on the floor before it still shows.
                    float wet = saturate(_WetDarken * (1.0 + _Variation * (drift - 0.5) * 2.0));
                    float through = (1.0 - hide) * (1.0 - wet);
                    [branch] if (underside)
                    {
                        // The top over it bends the floor and lays its caustics on it; the underside only darkens it.
                        return half4(colour * hide * coverage, (1.0 - through) * coverage);
                    }

                    float path = max(below, input.liquid.x / max(viewDirWS.y, 0.2));
                    float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    float3 bend = TransformWorldToViewDir(float3(normalWS.x, 0.0, normalWS.z), false);
                    float2 bentUV = screenUV + bend.xy * (_Refraction * min(path, 0.4) / max(surfaceEye, 0.5));
                    if (Liquid_SceneEyeDepth(bentUV) < surfaceEye)
                    {
                        bentUV = screenUV;
                    }

                    float3 straight = SampleSceneColor(screenUV);
                    float3 bent = SampleSceneColor(bentUV);
                    float web = Liquid_Caustics(input.positionWS.xz + deckTilt * 0.3);
                    float lines = saturate((web - 0.55) / max(fwidth(web), 1e-4) + 0.5);
                    // On puddles and low water only: they fade out from 0.15 to 0.35 m deep (owner, 2026-12-13: they lit up
                    // deep soda once the murk thinned).
                    float settled = saturate((input.liquid.x - 0.03) / 0.05) * (1.0 - smoothstep(0.15, 0.35, input.liquid.x));
                    float reached = max(Luminance(lit) / max(Luminance(body.rgb), 0.02) - Station_GetLightingParams().ambient, 0.0);
                    float caustic = lines * (_Caustics * settled * reached) * (1.0 - frozen);
                    return half4((colour * hide + through * (bent - straight + bent * caustic)) * coverage,
                        (1.0 - through) * coverage);
                #else
                    half alpha = coverage * hide;
                    return half4(colour * alpha, alpha);
                #endif
            }
            ENDHLSL
        }
    }

    Fallback Off
}
