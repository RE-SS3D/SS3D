// Footprints and drips of liquid on the station's floors (FloorMarkView.cs): one quad each, flat on the floor, thousands in
// one mesh and one draw. The outline is drawn here, not from a texture: a shoe's sole with its treads, a bare foot with its
// toes, a drip with the drops flung past it, or the wet film a mop leaves over a tile. A weaker one is broken up more rather than fainter, so it stays crisp like
// the rest of the station. Each carries when it was laid: it turns from its wet colour to its dried one by itself, and one
// that dries up shrinks to nothing. Lit like the station (StationFlatLighting.hlsl).
Shader "SS3D/Station Floor Mark"
{
    Properties
    {
        _GlossPower ("Highlight Tightness", Range(4, 1024)) = 300
        _HighlightCut ("Highlight Cut", Range(0.01, 1)) = 0.5
        _Gloss ("Highlight Strength", Range(0, 2)) = 0.35
        _Grain ("Grain (per metre)", Range(10, 300)) = 95
        _Now ("Now (s)", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-105"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex MarkVert
            #pragma fragment MarkFrag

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
                float _GlossPower;
                float _HighlightCut;
                float _Gloss;
                float _Grain;
                float _Now;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                // xy: across and along the mark, -1 to 1; z: its outline (0 shoe, 1 bare foot, 2 drip, 3 film); w: how strong it is.
                float4 shape : TEXCOORD0;
                // Linear colours; a is how much of the floor it hides.
                float4 wet : TEXCOORD1;
                float4 dry : TEXCOORD2;
                // x: when it was laid; y: seconds it dries in; z: its seed; w: how it shines wet.
                float4 life : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 shape : TEXCOORD1;
                float4 colour : TEXCOORD2;
                // x: how far it has dried; y: its seed; z: how it shines; w: 1 for one that dries up.
                float4 life : TEXCOORD3;
                // Seconds since it was laid.
                float age : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings MarkVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float dried = saturate((_Now - input.life.x) / max(abs(input.life.y), 0.01));
                float driesUp = input.dry.a <= 0.001 ? 1.0 : 0.0;
                // An empty slot's corners are all zero, and one that has dried up is done: neither reaches the rasteriser.
                bool isGone = input.shape.w <= 0.0 || (driesUp > 0.5 && dried >= 1.0);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = isGone ? float4(0.0, 0.0, -2.0, 1.0) : position.positionCS;
                output.positionWS = position.positionWS;
                output.shape = input.shape;
                output.colour = driesUp > 0.5 ? input.wet : lerp(input.wet, input.dry, dried);
                output.age = input.life.y < 0.0 ? 1.0 : _Now - input.life.x;
                output.life = float4(dried, input.life.z, input.life.w * (1.0 - dried), driesUp);
                return output;
            }

            float Mark_Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Mark_Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Mark_Hash(i), Mark_Hash(i + float2(1, 0)), f.x),
                    lerp(Mark_Hash(i + float2(0, 1)), Mark_Hash(i + float2(1, 1)), f.x), f.y);
            }

            // How far outside an ellipse a point is: about the distance to it, in half mark lengths.
            float Mark_Ellipse(float2 p, float2 centre, float2 size)
            {
                float2 q = (p - centre) / size;
                return (length(q) - 1.0) * min(size.x, size.y);
            }

            // A right foot's shoe: the ball of the foot and the heel, cut across by treads that fill up the stronger the print
            // is, with a gap at the arch. p is in half mark lengths, +y to the toes, +x to the outside.
            float Mark_Shoe(float2 p, float strength)
            {
                float ball = Mark_Ellipse(p, float2(-0.015 + 0.05 * (p.y - 0.4), 0.43), float2(0.385, 0.52));
                float heel = Mark_Ellipse(p, float2(0.0, -0.64), float2(0.31, 0.31));
                // The heel's front and the ball's back are cut straight, as soles are.
                heel = max(heel, p.y + 0.40);
                ball = max(ball, -(p.y + 0.06));
                float outer = max(Mark_Ellipse(p, float2(0.2, -0.22), float2(0.085, 0.3)), 0.0);
                float treads = abs(frac(p.y * 4.6 + abs(p.x) * 0.7) - 0.5) / 4.6 - lerp(0.032, 0.010, strength);
                return min(max(min(ball, heel), -treads), outer);
            }

            // A right foot, bare: ball, outer edge, heel and five toes.
            float Mark_Foot(float2 p)
            {
                float ball = Mark_Ellipse(p, float2(0.0, 0.30), float2(0.40, 0.28));
                float edge = Mark_Ellipse(p, float2(0.13, -0.18), float2(0.21, 0.50));
                float heel = Mark_Ellipse(p, float2(0.03, -0.66), float2(0.30, 0.29));
                float d = min(min(ball, edge), heel);
                d = min(d, Mark_Ellipse(p, float2(-0.27, 0.74), float2(0.125, 0.15)));
                d = min(d, Mark_Ellipse(p, float2(-0.075, 0.81), float2(0.08, 0.10)));
                d = min(d, Mark_Ellipse(p, float2(0.08, 0.775), float2(0.072, 0.09)));
                d = min(d, Mark_Ellipse(p, float2(0.215, 0.70), float2(0.066, 0.08)));
                return min(d, Mark_Ellipse(p, float2(0.335, 0.60), float2(0.058, 0.07)));
            }

            // A drip: a round blob with a wavy rim, and small drops flung past it, all inside the quad.
            float Mark_Drip(float2 p, float seed)
            {
                float angle = atan2(p.y, p.x);
                float turn = seed * 97.0;
                float rim = 0.46 + 0.045 * sin(angle * 3.0 + turn) + 0.035 * sin(angle * 5.0 + turn * 1.7) + 0.025 * sin(angle * 9.0 + turn * 2.3);
                float d = length(p) - rim;
                [unroll]
                for (int i = 0; i < 5; i++)
                {
                    float2 cell = float2(i * 7.0 + 1.0, turn);
                    float way = Mark_Hash(cell) * 6.2832;
                    float reach = 0.58 + 0.30 * Mark_Hash(cell + 3.0);
                    float size = 0.025 + 0.055 * Mark_Hash(cell + 9.0);
                    d = min(d, length(p - float2(cos(way), sin(way)) * reach) - size);
                }

                return d;
            }

            // A mopped tile: a square with a brushed edge. shown comes back as how much of the water still lies at a place: it
            // goes on with the last of the stroke, lies in the arcs the mop left, and dries in patches.
            float Mark_Film(float2 p, float seed, float dried, float age, out float shown)
            {
                // The arcs bow across the stroke.
                float2 arc = float2(p.x * 3.0 + seed * 31.0, p.y * 9.0 + p.x * p.x * 2.6 + seed * 17.0);
                float brushed = Mark_Noise(arc) * 0.65 + Mark_Noise(arc * float2(1.7, 2.3) + 5.0) * 0.35;
                float patches = Mark_Noise(p * 2.1 + seed * 43.0) * 0.6 + Mark_Noise(p * 5.3 + seed * 13.0) * 0.4;
                float2 q = abs(p) - 0.78;
                float edge = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - 0.1;
                float ragged = Mark_Noise(p * 3.1 + seed * 71.0) * 0.6 + brushed * 0.4;
                float wiped = saturate(age / 0.25);
                float gone = smoothstep(0.1, 1.0, dried) * 1.05;
                shown = smoothstep(gone - 0.12, gone + 0.06, patches * 0.8 + brushed * 0.2 + 0.02) * lerp(0.3, 1.0, smoothstep(0.3, 0.7, brushed)) * wiped;
                return edge + (ragged - 0.5) * 0.34;
            }

            half4 MarkFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                // Rounded, so every pixel hashes the same seed: interpolation wobbles its last bits across the quad.
                float seed = floor(input.life.y * 1024.0 + 0.5) / 1024.0;
                float strength = input.shape.w;
                float2 p = input.shape.xy;
                bool isFilm = input.shape.z > 2.5;
                bool isDrip = input.shape.z > 1.5 && !isFilm;
                float film = 1.0;
                float d;
                if (isFilm)
                {
                    d = Mark_Film(p, seed, input.life.w > 0.5 ? input.life.x : 0.0, input.age, film);
                }
                else if (isDrip)
                {
                    d = Mark_Drip(p, seed);
                }
                else if (input.shape.z > 0.5)
                {
                    d = Mark_Foot(float2(p.x * 0.46, p.y));
                }
                else
                {
                    d = Mark_Shoe(float2(p.x * 0.42, p.y), strength);
                }

                // Broken up the weaker it is, and as it dries up.
                // In its map's coordinates, so the grain stays with a shuttle's floor.
                float2 grainAt = TransformWorldToObject(input.positionWS).xz * _Grain + seed * 57.0;
                float grain = Mark_Noise(grainAt) * 0.6 + Mark_Noise(grainAt * 2.3 + 11.0) * 0.4;
                float left = input.life.w > 0.5 ? 1.0 - smoothstep(0.35, 1.0, input.life.x) : 1.0;
                float shown = isDrip ? left * 1.25 : (0.35 + 0.95 * strength) * left;
                float aa = max(fwidth(d), 1e-4);
                float cover = 1.0 - smoothstep(-aa, aa, d + (grain - 0.5) * (isDrip ? 0.03 : 0.05));
                float grainEdge = max(fwidth(grain), 0.02);
                cover *= isFilm ? film : 1.0 - smoothstep(shown - grainEdge, shown + grainEdge, grain);

                float alpha = cover * input.colour.a;
                clip(alpha - 0.004);

                StationSurface surface;
                surface.albedo = input.colour.rgb;
                surface.emission = 0.0;
                surface.normalWS = float3(0.0, 1.0, 0.0);
                surface.positionWS = input.positionWS;
                surface.viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;

                half3 specular;
                half3 colour = Station_ShadeSpecular(surface, _GlossPower, specular);
                half level = max(specular.r, max(specular.g, specular.b));
                half cut = smoothstep(_HighlightCut, _HighlightCut + max(fwidth(level), 0.01), level);
                // A print is too thin a film to shine as a drop does: the highlight would bleach half of it.
                float shine = isDrip ? 1.0 : isFilm ? 0.8 * film : 0.15;
                colour += specular / max(level, 0.001) * (cut * _Gloss * input.life.z * shine);
                return half4(colour, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
