// Damage marks drawn on a copy of the surface's mesh (SteelWallDamageVfx). Each material is a small height field: its
// slope bends the normal, which is lit like the station (StationFlatLighting) and shades the surface already drawn
// underneath, so the paint colour is kept. Only bare metal, fresh wood, crushed glass and holes replace it.
Shader "SS3D/Steel Wall Damage"
{
    Properties
    {
        _Cracked("Cracked", Float) = 0
        _Particle("Particle", Float) = 0
        _SurfaceMode("Surface mode", Float) = 0
        _SurfaceCenter("Surface center", Vector) = (0,0,0,0)
        _SurfaceExtents("Surface extents", Vector) = (1,1,1,0)
        _Variation("Variation", Float) = 0
        _Wood("Wood", Float) = 0
        _Glass("Glass", Float) = 0
        // A door leaf's marks end at the doorway like the leaf: their door's copy of the material holds its box (DoorwayClip.OwnCopy). All zero keeps everything.
        [HideInInspector] _DoorwayClipRow0("Doorway Box Row 0", Vector) = (0,0,0,0)
        [HideInInspector] _DoorwayClipRow1("Doorway Box Row 1", Vector) = (0,0,0,0)
        [HideInInspector] _DoorwayClipRow2("Doorway Box Row 2", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            // colour = rgb + underneath * alpha: alpha darkens (1 = untouched), rgb adds what is new.
            Blend One SrcAlpha, Zero One
            ZWrite Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Assets/Content/Resources/Simple Toon/Shaders/StationFlatLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Cracked;
            float _Particle;
            float _SurfaceMode;
            float4 _SurfaceCenter;
            float4 _SurfaceExtents;
            float _Variation;
            float _Wood;
            float _Glass;
            float4 _DoorwayClipRow0;
            float4 _DoorwayClipRow1;
            float4 _DoorwayClipRow2;
            CBUFFER_END

            struct Attributes
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float3 world : TEXCOORD3;
                float4 color : COLOR;
            };

            // What the mark does at one point of its flat chart. Distances are signed: negative is inside.
            struct Mark
            {
                float height; // metres out of the surface
                float hole;   // distance to an opening you can see into
                float bare;   // distance to material with its finish gone
                float shade;  // darkening of what is underneath, 0..1
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.position.xyz);
                output.position = TransformWorldToHClip(output.world);
                output.local = input.position.xyz;
                output.normal = input.normal;
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            float Hash(float n)
            {
                return frac(sin(n * 127.1) * 43758.5453);
            }

            float Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3 - 2 * f);
                float n = cell.x + cell.y * 57;
                return lerp(lerp(Hash(n), Hash(n + 1), f.x), lerp(Hash(n + 57), Hash(n + 58), f.x), f.y);
            }

            // Distance to a segment whose half width runs from wa to wb: the shape of a scratch, tear or splinter.
            float Taper(float2 p, float2 a, float2 b, float wa, float wb)
            {
                float2 segment = b - a;
                float t = saturate(dot(p - a, segment) / max(dot(segment, segment), 1e-6));
                return length(p - a - t * segment) - lerp(wa, wb, t);
            }

            // Irregular seven-sided distance (1 on the outline): flat facets, to match the low-poly station.
            float Facets(float2 p, float2 radius, float seed)
            {
                float2 q = p / radius;
                float d = 0;
                for (int i = 0; i < 7; i++)
                {
                    float angle = (i + 0.7 * (Hash(i + seed) - 0.5)) * 0.8976;
                    float2 direction = float2(cos(angle), sin(angle));
                    d = max(d, dot(q, direction) / (0.8 + 0.4 * Hash(i * 3.1 + seed)));
                }
                return d;
            }

            Mark Metal(float2 p, float seed, bool cracked)
            {
                Mark mark = (Mark)0;
                mark.hole = 1;
                mark.shade = 0;

                // One main blow and a glancing second one, each a faceted bowl with a rolled-up lip.
                float size = cracked ? 1.15 : 1;
                float depth = cracked ? 0.095 : 0.075;
                float main = Facets(p, float2(0.22, 0.18) * size, seed);
                float side = Facets(p - float2(0.15, -0.14), float2(0.1, 0.08), seed + 11);
                mark.height = -depth * saturate((1 - main) / 0.9) - depth * 0.4 * saturate((1 - side) / 0.9);
                mark.height += depth * 0.09 * saturate(1 - abs(main - 1.07) / 0.11) * smoothstep(0.3, 0.7, Noise(p * 14 + seed));
                mark.shade = 0.38 * saturate(1 - main) + 0.18 * saturate(1 - side);

                // Paint knocked off where the blow landed, in jagged flakes.
                float jag = (Noise(p * 40 + seed) - 0.5) * 1.5 + (Noise(p * 115) - 0.5) * 0.7;
                float bare = (Facets(p - float2(-0.035, 0.015), float2(0.068, 0.036), seed + 23) - 1 + jag) * 0.05;
                bare = min(bare, (Facets(p - float2(0.115, -0.095), float2(0.032, 0.02), seed + 31) - 1 + jag) * 0.03);
                bare = min(bare, (Facets(p - float2(-0.15, 0.09), float2(0.026, 0.02), seed + 41) - 1 + jag) * 0.02);

                // Scratches dragging away from the impact.
                float scratch = Taper(p, float2(-0.21, 0.075), float2(-0.09, 0.12), 0.0004, 0.0045);
                scratch = min(scratch, Taper(p, float2(-0.19, 0.035), float2(-0.115, 0.063), 0.0002, 0.0028));
                scratch = min(scratch, Taper(p, float2(0.07, -0.135), float2(0.215, -0.185), 0.004, 0.0003));
                scratch = min(scratch, Taper(p, float2(0.05, 0.08), float2(0.13, 0.145), 0.003, 0.0002));
                mark.bare = min(bare, scratch);
                // The flake edge is a small step in the paint.
                mark.height -= 0.0035 * saturate(-mark.bare / 0.004 + 0.5);

                if (cracked)
                {
                    float2 q = p + float2(Noise(p * 34 + seed) - 0.5, Noise(p * 34 + seed + 19) - 0.5) * 0.026;
                    float tear = Taper(q, float2(-0.23, 0.31), float2(-0.1, 0.15), 0.0008, 0.008);
                    tear = min(tear, Taper(q, float2(-0.1, 0.15), float2(-0.13, 0.045), 0.008, 0.019));
                    tear = min(tear, Taper(q, float2(-0.13, 0.045), float2(0.045, -0.065), 0.019, 0.034));
                    tear = min(tear, Taper(q, float2(0.045, -0.065), float2(0.045, -0.2), 0.034, 0.012));
                    tear = min(tear, Taper(q, float2(0.045, -0.2), float2(0.21, -0.32), 0.012, 0.0008));
                    tear = min(tear, Taper(q, float2(0.045, -0.065), float2(0.2, 0.03), 0.016, 0.0008));
                    tear = min(tear, Taper(q, float2(-0.13, 0.045), float2(-0.23, -0.04), 0.01, 0.0008));
                    mark.hole = tear;

                    // Hairlines running on past the torn ends.
                    float hair = Taper(q, float2(-0.23, 0.31), float2(-0.25, 0.4), 0.0028, 0.0003);
                    hair = min(hair, Taper(q, float2(0.21, -0.32), float2(0.24, -0.42), 0.0028, 0.0003));
                    hair = min(hair, Taper(q, float2(0.045, -0.2), float2(-0.05, -0.31), 0.0035, 0.0003));
                    hair = min(hair, Taper(q, float2(-0.1, 0.15), float2(0.02, 0.24), 0.003, 0.0003));
                    mark.shade = max(mark.shade, 0.85 * saturate(0.5 - hair / 0.003));

                    // Torn plate curls outward, more on one side than the other, bright where it split.
                    float curl = saturate(1 - tear / 0.045);
                    mark.height += curl * curl * (q.y > -q.x * 0.7 ? 0.034 : 0.014);
                    mark.bare = min(mark.bare, tear - 0.007 * Noise(p * 60 + seed));
                }

                return mark;
            }

            Mark Wood(float2 p, float seed, bool cracked)
            {
                Mark mark = (Mark)0;
                mark.hole = 1;

                // Everything runs with the grain (p.y).
                float2 q = p + float2((Noise(p * float2(40, 16) + seed) - 0.5) * 0.018, 0);
                float gouge = Taper(q, float2(-0.11, -0.19), float2(-0.088, -0.01), 0.001, 0.019);
                gouge = min(gouge, Taper(q, float2(-0.088, -0.01), float2(-0.08, 0.17), 0.019, 0.001));
                gouge = min(gouge, Taper(q, float2(0.08, -0.1), float2(0.092, 0.04), 0.001, 0.012));
                gouge = min(gouge, Taper(q, float2(0.092, 0.04), float2(0.088, 0.14), 0.012, 0.0008));
                // Splinters lifted out of the gouges.
                float splinter = Taper(q, float2(-0.075, 0.03), float2(-0.032, 0.125), 0.008, 0.0003);
                splinter = min(splinter, Taper(q, float2(-0.1, -0.07), float2(-0.14, -0.14), 0.006, 0.0003));
                splinter = min(splinter, Taper(q, float2(0.098, 0.03), float2(0.13, -0.045), 0.005, 0.0003));

                mark.bare = min(gouge, splinter);
                mark.height = -0.014 * saturate(-gouge / 0.014) + 0.012 * saturate(-splinter / 0.006);
                mark.shade = 0.35 * saturate(1 - gouge / 0.02);

                if (cracked)
                {
                    float split = Taper(q, float2(-0.02, -0.42), float2(0.012, -0.17), 0.0008, 0.011);
                    split = min(split, Taper(q, float2(0.012, -0.17), float2(-0.012, 0.03), 0.011, 0.028));
                    split = min(split, Taper(q, float2(-0.012, 0.03), float2(0.01, 0.19), 0.028, 0.012));
                    split = min(split, Taper(q, float2(0.01, 0.19), float2(-0.004, 0.43), 0.012, 0.0008));
                    split = min(split, Taper(q, float2(0, 0.07), float2(0.085, 0.27), 0.01, 0.0005));
                    split = min(split, Taper(q, float2(0, -0.08), float2(-0.058, -0.28), 0.008, 0.0005));
                    mark.hole = split;

                    // Torn fibres frayed along both sides of the split.
                    float fray = split - 0.004 - 0.022 * Noise(p * float2(110, 22) + seed);
                    mark.bare = min(mark.bare, fray);
                    mark.height += 0.013 * saturate(1 - split / 0.03);
                }

                return mark;
            }

            // A web of straight fractures: spokes with a kink, joined by chords, around a crushed centre.
            Mark Glass(float2 p, float seed, bool cracked)
            {
                const int spokes = 9;
                float reach = cracked ? 1 : 0.5;
                float2 inner[spokes];
                float2 outer[spokes];
                for (int i = 0; i < spokes; i++)
                {
                    float angle = (i + 0.7 * (Hash(i + seed) - 0.5)) * 0.698;
                    float2 direction = float2(cos(angle), sin(angle));
                    inner[i] = direction * (0.07 + 0.05 * Hash(i * 5.3 + seed)) * (cracked ? 1.2 : 0.9);
                    outer[i] = direction * (0.17 + 0.07 * Hash(i * 7.7 + seed)) * (cracked ? 1.2 : 0.8);
                }

                float fracture = 1;
                for (int j = 0; j < spokes; j++)
                {
                    int next = j < spokes - 1 ? j + 1 : 0;
                    float2 end = outer[j] * (1.3 + 1.1 * Hash(j * 2.9 + seed)) * reach / 0.9;
                    fracture = min(fracture, Taper(p, 0, inner[j], 0.0022, 0.0018));
                    fracture = min(fracture, Taper(p, inner[j], end, 0.0018, 0.0002));
                    fracture = min(fracture, Taper(p, inner[j], inner[next], 0.0011, 0.0011));
                    if (cracked && Hash(j * 13.7 + seed) > 0.3)
                        fracture = min(fracture, Taper(p, outer[j], outer[next], 0.0011, 0.0006));
                }

                float crush = (Facets(p, cracked ? 0.045 : 0.024, seed) - 1 + (Noise(p * 90 + seed) - 0.5) * 0.9) * 0.025;

                Mark mark = (Mark)0;
                mark.height = -0.006 * saturate(0.5 - crush / 0.006) + 0.0035 * saturate(1 - fracture / 0.006);
                mark.hole = cracked ? crush + 0.018 : 1;
                mark.bare = min(fracture, crush);
                // The shadowed face of each fracture, so the lines have thickness.
                mark.shade = 0.35 * saturate(1 - fracture / 0.008);
                return mark;
            }

            Mark Evaluate(float2 p, float seed)
            {
                bool cracked = _Cracked > 0.5;
                Mark mark = (Mark)0;
                if (_Glass > 0.5)
                    mark = Glass(p, seed, cracked);
                else if (_Wood > 0.5)
                    mark = Wood(p, seed, cracked);
                else
                    mark = Metal(p, seed, cracked);
                return mark;
            }

            float Cover(float distance, float pixel)
            {
                return 1 - smoothstep(-pixel, pixel, distance);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Doorway Clip with no keyword, as these materials are made at runtime: the rows of the door's world to
                // box matrix (DoorwayClip), all zero on everything else. Same test as Station_DoorwayClip (StationFlat.hlsl).
                float4 doorwayPoint = float4(input.world, 1.0);
                float3 inBox = abs(float3(dot(_DoorwayClipRow0, doorwayPoint), dot(_DoorwayClipRow1, doorwayPoint),
                    dot(_DoorwayClipRow2, doorwayPoint)));
                clip(0.5 - max(inBox.x, max(inBox.y, inBox.z)));

                if (_Particle > 0.5)
                {
                    float2 uv = abs(input.uv * 2 - 1);
                    float opacity = input.color.a * (1 - smoothstep(0.24, 1, length(uv)));
                    return half4(input.color.rgb * opacity, 1 - opacity);
                }

                float3 normal = normalize(input.normal);
                if (_SurfaceMode < 0.5 || _SurfaceMode > 1.5)
                    clip(0.65 - abs(normal.y));

                // The flat chart p (metres) the mark is drawn in, and the object axes it runs along.
                bool alongX = abs(normal.z) > abs(normal.x);
                float2 p;
                float3 axisU;
                float3 axisV = float3(0, 1, 0);
                float variation = _Variation;
                if (_SurfaceMode < 0.5)
                {
                    float side = sign(alongX ? normal.z : normal.x);
                    p = float2((alongX ? input.local.x : input.local.z) * side, input.local.y - 1.22);
                    axisU = alongX ? float3(side, 0, 0) : float3(0, 0, side);
                    // Walls never move, so their tile position picks the variation.
                    float2 tile = floor(float2(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m23) + 0.5);
                    variation = frac(tile.x * 0.618 + tile.y * 0.414);
                    p += float2(alongX ? 0.045 : -0.065, 0) + float2(frac(variation * 5.3) - 0.5, frac(variation * 9.7) - 0.5)
                        * float2(0.14, 0.24);
                }
                else
                {
                    float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21),
                        length(UNITY_MATRIX_M._m02_m12_m22));
                    float3 q = (input.local - _SurfaceCenter.xyz) / max(_SurfaceExtents.xyz, 0.001);
                    float3 extents = _SurfaceExtents.xyz * scale;
                    float2 halfSize;
                    float lift = 0;
                    if (_SurfaceMode < 1.5)
                    {
                        // Tabletop only: no repeated marks on legs, underside or narrow side faces.
                        clip(normal.y - 0.65);
                        clip(q.y - 0.55);
                        p = q.xz;
                        halfSize = extents.xz;
                        axisU = float3(1, 0, 0);
                        axisV = float3(0, 0, 1);
                    }
                    else if (_SurfaceMode < 2.5)
                    {
                        // Each leaf owns its overlay, so the scar travels with the opening door.
                        p = float2(alongX ? q.x : q.z, q.y);
                        halfSize = float2(alongX ? extents.x : extents.z, extents.y);
                        axisU = alongX ? float3(1, 0, 0) : float3(0, 0, 1);
                        lift = 0.36;
                    }
                    else
                    {
                        // Machine side casings: preserve the front display and controls.
                        clip(abs(normal.x) - 0.65);
                        p = q.zy;
                        halfSize = extents.zy;
                        axisU = float3(0, 0, 1);
                    }

                    // Same shape in metres everywhere, shrunk on parts narrower than the mark.
                    p *= halfSize / clamp(min(halfSize.x, halfSize.y) / 0.34, 0.55, 1);
                    p -= float2((variation - 0.5) * 0.12, (variation - 0.5) * 0.08 + lift);
                }

                if (variation > 0.5)
                {
                    p.x = -p.x;
                    axisU = -axisU;
                }

                clip(0.6 - length(p));

                float seed = floor(variation * 8);
                float pixel = max(length(fwidth(p)) * 0.6, 0.0008);
                float offset = max(pixel, 0.0025);
                Mark mark = Evaluate(p, seed);
                float2 slope = float2(Evaluate(p + float2(offset, 0), seed).height - mark.height,
                    Evaluate(p + float2(0, offset), seed).height - mark.height) / offset;

                float3 flatNormal = normalize(TransformObjectToWorldNormal(normal));
                float3 viewDirection = normalize(GetWorldSpaceViewDir(input.world));
                float3 tangentU = normalize(TransformObjectToWorldDir(axisU));
                float3 tangentV = normalize(TransformObjectToWorldDir(axisV));
                float3 bent = normalize(flatNormal - tangentU * slope.x - tangentV * slope.y);

                float hole = Cover(mark.hole, pixel);
                float bare = Cover(mark.bare, pixel);

                // Looking into an opening: where a point set back behind it is solid, we see the torn side wall.
                float inside = 0;
                if (hole > 0)
                {
                    float2 tilt = float2(dot(viewDirection, tangentU), dot(viewDirection, tangentV))
                        / max(dot(viewDirection, flatNormal), 0.35);
                    inside = 1 - Cover(Evaluate(p - tilt * 0.022 + float2(0, 0.008), seed).hole, pixel);
                }

                StationSurface surface;
                surface.albedo = 1;
                surface.emission = 0;
                surface.positionWS = input.world;
                surface.viewDirWS = viewDirection;
                surface.positionCS = input.position;
                surface.receiveOcclusion = true;
                surface.normalWS = flatNormal;
                float flatLight = Luminance(Station_Shade(surface));
                surface.normalWS = bent;
                half3 specular;
                half3 light = Station_ShadeSpecular(surface, 28, specular);

                // Fixture light rolls off flat on a lit wall, so a fixed key from above and one side keeps the form
                // readable. It only scales what is there: a dark room stays dark.
                float3 key = normalize(float3(-0.35, 0.85, 0.4));
                float relief = clamp(Luminance(light) / max(flatLight, 0.001), 0.5, 1.35)
                    * (1 + 0.85 * (dot(bent, key) - dot(flatNormal, key)));
                float keep = relief * (1 - mark.shade * (_Glass > 0.5 ? 0.5 : 1));

                half3 finish;
                half shine = 0;
                if (_Glass > 0.5)
                {
                    finish = half3(0.56, 0.72, 0.78);
                    shine = 0.6;
                    bare *= 0.85;
                }
                else if (_Wood > 0.5)
                {
                    float fibre = Noise(p * float2(190, 17) + seed);
                    finish = lerp(half3(0.36, 0.17, 0.06), half3(0.66, 0.42, 0.18), fibre);
                }
                else
                {
                    // Bare steel, brushed unevenly, with a dark line where the paint breaks.
                    float grain = Noise(p * float2(26, 150) + seed);
                    finish = lerp(half3(0.13, 0.145, 0.16), half3(0.36, 0.39, 0.42), grain);
                    shine = 0.45;
                    keep *= 1 - 0.45 * saturate(1 - mark.bare / 0.006) * (1 - bare);
                }

                half3 interior = _Glass > 0.5 ? half3(0.03, 0.05, 0.06) : _Wood > 0.5 ? half3(0.09, 0.04, 0.015)
                    : half3(0.07, 0.07, 0.08);
                half3 replaced = finish * light * clamp(relief, 0.55, 1.4) + specular * shine * 0.25;
                replaced = lerp(replaced, interior * light * (inside * 0.9 + 0.1), hole);

                float cover = max(bare, hole);
                half3 glint = light * saturate(keep - 1) * 0.16 + specular * saturate(1 - mark.height * mark.height * 2000)
                    * saturate(length(slope) * 2) * shine * 0.12;
                half3 colour = replaced * cover + glint * (1 - cover);
                float alpha = min(keep, 1) * (1 - cover);

                clip(max(max(colour.r, colour.g), 1 - alpha) - 0.004);
                return half4(colour, alpha);
            }
            ENDHLSL
        }
    }
}
