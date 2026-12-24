// The space sky behind the station (rendering-lighting.md §9): a procedural starfield, nebula and galactic band, plus
// the round's one big body (gas giant, star or rocky planet) and an optional moon. Everything is arithmetic on the view
// direction, so it stays sharp at any resolution: stars are little pixel-art dots and sparkles snapped to whole screen
// pixels, as in SS13, and bodies are exact spheres with an anti-aliased rim.
//
// Every value is set per round by SpaceSkySubSystem from a SpaceSkyLook (SpaceSkyRecipe rolls it from the round's
// seed); the defaults below draw a plain starfield. Colours are linear.
Shader "SS3D/Space Sky"
{
    Properties
    {
        _SkySeed ("Seed offset (0-100)", Float) = 0
        _SkyExposure ("Exposure", Float) = 1
        _SpaceColor ("Space", Vector) = (0.004, 0.005, 0.01, 0)
        _NebulaColorA ("Nebula A", Vector) = (0.05, 0.03, 0.09, 0)
        _NebulaColorB ("Nebula B", Vector) = (0.02, 0.06, 0.08, 0)
        _NebulaParams ("Nebula: strength, scale, warp, coverage", Vector) = (1, 2.2, 0.9, 0.45)
        _BandNormal ("Galactic band: normal xyz, half width", Vector) = (0.3, 0.8, 0.5, 0.3)
        _BandColor ("Galactic band glow", Vector) = (0.02, 0.02, 0.03, 0)
        _StarParams ("Stars: density, brightness, size, tint", Vector) = (1, 1, 1, 0.8)
        _StarFlicker ("Stars: flicker depth (0-1), speed, share that flickers (0-1)", Vector) = (0.75, 1, 0.5, 0)

        _BodyKind ("Body: 0 none, 1 gas giant, 2 star, 3 rocky", Float) = 0
        _BodyDir ("Body: direction xyz, angular radius (rad)", Vector) = (0.5, -0.6, 0.6, 0.35)
        _BodyAxisX ("Body frame X", Vector) = (1, 0, 0, 0)
        _BodyAxisY ("Body frame Y (spin axis)", Vector) = (0, 1, 0, 0)
        _BodyAxisZ ("Body frame Z", Vector) = (0, 0, 1, 0)
        _BodyColor0 ("Body colour 0", Vector) = (0.5, 0.4, 0.3, 0)
        _BodyColor1 ("Body colour 1", Vector) = (0.6, 0.5, 0.4, 0)
        _BodyColor2 ("Body colour 2", Vector) = (0.4, 0.3, 0.25, 0)
        _BodyColor3 ("Body colour 3", Vector) = (0.7, 0.6, 0.5, 0)
        _BodyParams ("Body: frequency, detail scale, turbulence, glow", Vector) = (6, 1, 1.2, 0)
        _BodyCap ("Rocky: polar cap latitude (2 = none)", Float) = 2
        _StormParams ("Gas giant storm: local direction xyz, size (0 = none)", Vector) = (0, 0, 1, 0)
        _AtmosphereColor ("Atmosphere rim", Vector) = (0.3, 0.35, 0.45, 0)
        _BodyLight ("Light on the body (linear, with intensity)", Vector) = (1, 0.95, 0.9, 0)
        _BodyNight ("Night side level", Float) = 0.03
        _KeyLightDir ("Direction toward the lighting star", Vector) = (0.4, 0.7, -0.6, 0)

        _RingNormal ("Ring: plane normal xyz, on", Vector) = (0, 1, 0, 0)
        _RingParams ("Ring: inner, outer (body radii), gap (0-1), band frequency", Vector) = (1.4, 2.3, 0.62, 9)
        _RingColor ("Ring colour, opacity", Vector) = (0.6, 0.55, 0.5, 0.8)

        _MoonDir ("Moon: direction xyz, angular radius (0 = none)", Vector) = (0, -1, 0, 0)
        _MoonColor ("Moon colour", Vector) = (0.45, 0.43, 0.42, 0)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "RenderPipeline" = "UniversalPipeline"
            "PreviewType" = "Skybox"
        }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "SpaceSky"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SpaceSkyNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _SkySeed;
                float _SkyExposure;
                float4 _SpaceColor;
                float4 _NebulaColorA;
                float4 _NebulaColorB;
                float4 _NebulaParams;
                float4 _BandNormal;
                float4 _BandColor;
                float4 _StarParams;
                float4 _StarFlicker;
                float _BodyKind;
                float4 _BodyDir;
                float4 _BodyAxisX;
                float4 _BodyAxisY;
                float4 _BodyAxisZ;
                float4 _BodyColor0;
                float4 _BodyColor1;
                float4 _BodyColor2;
                float4 _BodyColor3;
                float4 _BodyParams;
                float _BodyCap;
                float4 _StormParams;
                float4 _AtmosphereColor;
                float4 _BodyLight;
                float _BodyNight;
                float4 _KeyLightDir;
                float4 _RingNormal;
                float4 _RingParams;
                float4 _RingColor;
                float4 _MoonDir;
                float4 _MoonColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                // The sky mesh sits on the camera and is never rotated: object space is the world direction.
                output.direction = input.positionOS.xyz;
                return output;
            }

            // ---- Background: space, nebula, galactic band ----

            // Returns the background colour; starDim (0-1) is how much dust in front of the stars dims them.
            float3 SpaceSky_Background(float3 dir, out float starDim, out float band)
            {
                float3 q = dir * _NebulaParams.y + _SkySeed;
                float warp = SpaceSky_Fbm2(q * 0.7 + 5.3) - 0.5;
                float3 warped = q + warp * _NebulaParams.z * float3(1.0, 0.7, -0.6);
                float density = SpaceSky_Fbm4(warped);
                float hue = SpaceSky_ValueNoise(q * 0.45 + 3.1);

                float cloud = smoothstep(_NebulaParams.w, _NebulaParams.w + 0.32, density);
                float3 nebula = lerp(_NebulaColorA.rgb, _NebulaColorB.rgb, smoothstep(0.3, 0.7, hue));

                float bandDistance = dot(dir, _BandNormal.xyz) / max(_BandNormal.w, 0.01);
                band = exp(-bandDistance * bandDistance);

                float3 colour = _SpaceColor.rgb;
                colour += nebula * (cloud * cloud) * _NebulaParams.x;
                colour += _BandColor.rgb * band * (0.45 + 0.55 * density);
                starDim = 1.0 - 0.45 * cloud;
                return colour;
            }

            // ---- Stars: pixel-art dots and sparkles, as in SS13 ----

            // The screen's pixel grid, seen from this pixel. On the plane one unit in front of the camera a direction moves
            // linearly with the pixel, so any star's exact pixel position follows from the plane point's derivatives,
            // and every pixel of a star agrees on where its centre is.
            struct SkyPixelGrid
            {
                float3 forward;
                float3 planePoint;
                float3 perPixelX; // dot with an offset on the plane: that offset in pixels
                float3 perPixelY;
                float2 pixel;
                float artPixelSize; // whole screen pixels per art pixel: 2 at 1080p, 4 at 2160p
            };

            SkyPixelGrid SpaceSky_PixelGrid(float3 dir, float2 pixel)
            {
                SkyPixelGrid grid;
                grid.forward = -UNITY_MATRIX_V[2].xyz;
                grid.planePoint = dir / dot(dir, grid.forward);
                float3 stepX = ddx(grid.planePoint);
                float3 stepY = ddy(grid.planePoint);
                grid.perPixelX = stepX / max(dot(stepX, stepX), 1e-12);
                grid.perPixelY = stepY / max(dot(stepY, stepY), 1e-12);
                grid.pixel = pixel;
                grid.artPixelSize = max(1.0, round(_ScaledScreenParams.y / 540.0 * _StarParams.z));
                return grid;
            }

            // Which art pixel of the star this fragment is: whole numbers from the star's centre, (0, 0) the centre one.
            float2 SpaceSky_ArtPixel(SkyPixelGrid grid, float3 starDir)
            {
                float3 toStar = starDir / max(dot(starDir, grid.forward), 0.01) - grid.planePoint;
                float2 centre = grid.pixel + float2(dot(toStar, grid.perPixelX), dot(toStar, grid.perPixelY));
                // An art pixel of odd size is centred on a screen pixel, one of even size on a corner between them.
                float halfPixel = 0.5 * fmod(grid.artPixelSize, 2.0);
                centre = floor(centre) + halfPixel;
                return floor(abs(grid.pixel - centre) / grid.artPixelSize + 0.5);
            }

            // Brightness of a sparkle's art pixel: x the core, y the arms.
            float2 SpaceSky_SparkleShape(float2 artPixel, bool big)
            {
                float along = max(artPixel.x, artPixel.y);
                float across = min(artPixel.x, artPixel.y);
                if (along < 0.5)
                {
                    return float2(1.0, 0.0);
                }

                if (across > 0.5)
                {
                    return float2(0.0, big && along < 1.5 ? 0.3 : 0.0);
                }

                if (big)
                {
                    return float2(0.0, along < 1.5 ? 0.85 : (along < 2.5 ? 0.5 : (along < 3.5 ? 0.22 : (along < 4.5 ? 0.08 : 0.0))));
                }

                return float2(0.0, along < 1.5 ? 0.4 : (along < 2.5 ? 0.1 : 0.0));
            }

            // SS13's scatter of dot colours: white, teal, amber, rose and blue.
            float3 SpaceSky_DotTint(float roll)
            {
                if (roll < 0.35)
                {
                    return float3(1.0, 1.0, 1.0);
                }

                if (roll < 0.62)
                {
                    return float3(0.25, 0.9, 0.9);
                }

                if (roll < 0.76)
                {
                    return float3(1.0, 0.7, 0.3);
                }

                return roll < 0.87 ? float3(1.0, 0.35, 0.4) : float3(0.4, 0.55, 1.0);
            }

            // A star's brightness now, 1 at rest: some stars dip and recover, each at its own pace.
            float SpaceSky_Flicker(float phase, float pick)
            {
                if (pick > _StarFlicker.z)
                {
                    return 1.0;
                }

                float time = _Time.y * _StarFlicker.y * lerp(1.6, 4.2, frac(phase * 7.31)) + phase * 60.0;
                float wave = 0.5 + 0.35 * sin(time) + 0.15 * sin(time * 2.7 + 1.3);
                return 1.0 - _StarFlicker.x * wave * wave;
            }

            // One layer of stars on a cube-face grid: at most one star per cell, kept a quarter of a cell inside it so no
            // star is ever cut by a cell edge. The margin must be wider than the star even in a face's corners, where
            // cells are smallest: a dot fits the finest layer, a sparkle needs the coarse one.
            float3 SpaceSky_StarLayer(float3 dir, SkyPixelGrid grid, float cellsPerHalfFace, float probability, bool sparkle,
                float brightness, float layerSeed, float bandBoost)
            {
                float3 absDir = abs(dir);
                float3 axis;
                float3 tangentU;
                float3 tangentV;
                float face;
                if (absDir.x >= absDir.y && absDir.x >= absDir.z)
                {
                    axis = float3(sign(dir.x), 0.0, 0.0);
                    tangentU = float3(0.0, 0.0, 1.0);
                    tangentV = float3(0.0, 1.0, 0.0);
                    face = dir.x > 0.0 ? 0.0 : 1.0;
                }
                else if (absDir.y >= absDir.z)
                {
                    axis = float3(0.0, sign(dir.y), 0.0);
                    tangentU = float3(1.0, 0.0, 0.0);
                    tangentV = float3(0.0, 0.0, 1.0);
                    face = dir.y > 0.0 ? 2.0 : 3.0;
                }
                else
                {
                    axis = float3(0.0, 0.0, sign(dir.z));
                    tangentU = float3(1.0, 0.0, 0.0);
                    tangentV = float3(0.0, 1.0, 0.0);
                    face = dir.z > 0.0 ? 4.0 : 5.0;
                }

                float2 uv = float2(dot(dir, tangentU), dot(dir, tangentV)) / dot(dir, axis);
                float2 cell = floor(uv * cellsPerHalfFace);
                float3 key = float3(cell, face * 131.0 + layerSeed);
                float3 roll = SpaceSky_Hash33(key);
                float3 jitter = SpaceSky_Hash33(key + 11.7);
                float2 starUV = (cell + 0.25 + 0.5 * jitter.xy) / cellsPerHalfFace;
                float3 starDir = normalize(axis + tangentU * starUV.x + tangentV * starUV.y);

                // Cells shrink toward a face's corners; scale the chance by the cell's solid angle so density is even.
                float stretch = 1.0 + dot(starUV, starUV);
                float evenly = rsqrt(stretch * stretch * stretch);
                // Denser along the galactic band; judged at the star, so a whole star is in or out.
                float bandDistance = dot(starDir, _BandNormal.xyz) / max(_BandNormal.w, 0.01);
                float chance = probability * evenly * (1.0 + bandBoost * exp(-bandDistance * bandDistance)) * _StarParams.x;
                if (roll.x > chance)
                {
                    return 0.0;
                }

                float2 artPixel = SpaceSky_ArtPixel(grid, starDir);
                float magnitude = roll.y * roll.y * roll.y;
                float flicker = SpaceSky_Flicker(jitter.z, roll.x / chance);

                if (!sparkle)
                {
                    float inside = max(artPixel.x, artPixel.y) < 0.5 ? 1.0 : 0.0;
                    float3 dotTint = lerp(float3(1.0, 1.0, 1.0), SpaceSky_DotTint(roll.z), _StarParams.w);
                    return dotTint * (inside * brightness * lerp(0.35, 1.6, magnitude) * flicker);
                }

                // Mostly small plus signs, some big sparkles. The arms fade further than the core, so a flickering
                // sparkle draws its arms in and flares them out again.
                float2 shape = SpaceSky_SparkleShape(artPixel, roll.y > 0.72);
                float3 sparkleTint = lerp(float3(0.05, 0.75, 1.0), float3(0.45, 0.85, 1.0), roll.z);
                sparkleTint = lerp(float3(1.0, 1.0, 1.0), sparkleTint, _StarParams.w);
                float3 core = lerp(sparkleTint, float3(1.0, 1.0, 1.0), 0.6) * shape.x;
                return (core * flicker + sparkleTint * (shape.y * flicker * flicker)) * brightness;
            }

            float3 SpaceSky_Stars(float3 dir, float2 pixel)
            {
                SkyPixelGrid grid = SpaceSky_PixelGrid(dir, pixel);
                float3 stars = SpaceSky_StarLayer(dir, grid, 44.0, 0.4, false, 0.5, 3.1, 1.2);
                stars += SpaceSky_StarLayer(dir, grid, 31.0, 0.28, false, 1.3, 7.7, 0.8);
                stars += SpaceSky_StarLayer(dir, grid, 14.0, 0.25, false, 3.2, 13.3, 0.4);
                stars += SpaceSky_StarLayer(dir, grid, 7.0, 0.45, true, 4.5, 19.9, 0.4);
                return stars * _StarParams.y;
            }

            // ---- Bodies ----

            struct SkyBodyHit
            {
                float coverage; // 0-1, anti-aliased disc
                float t;        // distance along the ray to the near surface (body centre at distance 1)
                float angle;    // angle from the body's centre, radians
                float3 normal;  // sphere normal at the hit (the limb's, just outside)
            };

            // The body as a sphere of radius sin(r) at distance 1, so it covers exactly r radians of sky.
            SkyBodyHit SpaceSky_HitBody(float3 dir, float3 centre, float angularRadius, float pixelAngle)
            {
                SkyBodyHit hit;
                float radius = sin(angularRadius);
                float along = dot(dir, centre);
                float disc = along * along - (1.0 - radius * radius);
                hit.angle = acos(clamp(along, -1.0, 1.0));
                hit.coverage = along > 0.0 ? saturate(0.5 - (hit.angle - angularRadius) / pixelAngle) : 0.0;
                hit.t = along - sqrt(max(disc, 0.0));
                hit.normal = normalize(dir * hit.t - centre);
                return hit;
            }

            // Four colours in a loop, each holding for a quarter and blending into the next over `softness`.
            float3 SpaceSky_Palette(float t, float softness)
            {
                t = frac(t) * 4.0;
                float index = floor(t);
                float blend = smoothstep(0.5 - softness, 0.5 + softness, t - index);
                float3 from = index < 1.0 ? _BodyColor0.rgb : (index < 2.0 ? _BodyColor1.rgb : (index < 3.0 ? _BodyColor2.rgb : _BodyColor3.rgb));
                float3 to = index < 1.0 ? _BodyColor1.rgb : (index < 2.0 ? _BodyColor2.rgb : (index < 3.0 ? _BodyColor3.rgb : _BodyColor0.rgb));
                return lerp(from, to, blend);
            }

            float3 SpaceSky_GasGiantAlbedo(float3 local)
            {
                float frequency = _BodyParams.x;
                float3 streaks = float3(local.x * 1.3, local.y * 6.0, local.z * 1.3) * _BodyParams.y + _SkySeed;
                float turbulence = SpaceSky_Fbm4(streaks) - 0.5;
                float bands = local.y * frequency + turbulence * _BodyParams.z
                    + 0.4 * sin(local.y * frequency * 1.7 + _SkySeed);
                float3 albedo = SpaceSky_Palette(bands * 0.25, 0.16);

                // One oval storm, wider than tall, in a lighter shade of the palette's last colour.
                if (_StormParams.w > 0.0)
                {
                    float3 delta = local - _StormParams.xyz;
                    float across = delta.y / _StormParams.w;
                    float along = length(delta.xz) / (_StormParams.w * 1.9);
                    float distance = sqrt(across * across + along * along);
                    float spot = 1.0 - smoothstep(0.75, 1.0, distance);
                    float eye = 1.0 - smoothstep(0.3, 0.55, distance);
                    albedo = lerp(albedo, _BodyColor3.rgb * 1.15, spot * 0.85);
                    albedo = lerp(albedo, _BodyColor2.rgb, eye * 0.5);
                }

                return albedo;
            }

            float3 SpaceSky_RockyAlbedo(float3 local, out float3 glow)
            {
                float3 p = local * _BodyParams.y + _SkySeed;
                float height = SpaceSky_Fbm4(p);
                float3 albedo = lerp(_BodyColor0.rgb, _BodyColor1.rgb, smoothstep(0.44, 0.48, height));
                albedo = lerp(albedo, _BodyColor2.rgb, smoothstep(0.58, 0.62, height));

                float cap = smoothstep(_BodyCap - 0.03, _BodyCap, abs(local.y) + (height - 0.5) * 0.2);
                albedo = lerp(albedo, float3(0.82, 0.86, 0.9), cap);

                // Glowing cracks (a lava world): thin lines where a second noise crosses its middle.
                float cracks = SpaceSky_Fbm2(p * 1.7 + 9.1);
                float crack = 1.0 - smoothstep(0.0, 0.03, abs(cracks - 0.5));
                glow = _BodyColor3.rgb * (crack * _BodyParams.w);
                return albedo;
            }

            // Lit sphere in the station's half-toon read: a soft but defined terminator, a dim night side, a little
            // limb darkening and an atmosphere rim on the lit edge.
            float3 SpaceSky_ShadeSphere(float3 albedo, float3 normal, float3 dir)
            {
                float lit = dot(normal, _KeyLightDir.xyz);
                float day = smoothstep(-0.06, 0.3, lit);
                float facing = saturate(dot(normal, -dir));
                float3 colour = albedo * lerp(0.75, 1.0, facing) * (day * _BodyLight.rgb + _BodyNight);
                float rim = pow(1.0 - facing, 3.0) * saturate(lit + 0.35);
                colour += _AtmosphereColor.rgb * rim;
                return colour;
            }

            // The ring plane through the body's centre. rgb colour, a opacity; t is the distance to the plane.
            // No derivatives here (it runs inside the body branch): the edge width is one pixel's angle carried out
            // to the plane, wider where the view grazes it.
            float4 SpaceSky_Ring(float3 dir, float3 centre, float radius, float pixelAngle, out float t)
            {
                float3 ringNormal = _RingNormal.xyz;
                float facing = dot(dir, ringNormal);
                t = dot(centre, ringNormal) / (abs(facing) > 1e-4 ? facing : 1e-4);
                if (t <= 0.0)
                {
                    return 0.0;
                }

                float3 p = dir * t;
                float rho = length(p - centre) / radius;
                float aa = pixelAngle * t / (radius * max(abs(facing), 0.02)) + 1e-4;
                float inside = saturate((rho - _RingParams.x) / aa) * saturate((_RingParams.y - rho) / aa);
                if (inside <= 0.0)
                {
                    return 0.0;
                }

                float u = (rho - _RingParams.x) / (_RingParams.y - _RingParams.x);
                // The seed goes in as its own vector: written inside the float3(), HLSLcc copies the scalar uniform into a
                // float2 temp without a splat, which glslang rejects, and the sky then fails to compile on Vulkan.
                float3 seed = float3(0.0, _SkySeed, 0.0);
                float bands = SpaceSky_ValueNoise(float3(u * _RingParams.w, 0.0, 0.5) + seed);
                float fine = SpaceSky_ValueNoise(float3(u * _RingParams.w * 4.3, 3.0, 1.5) + seed);
                float density = saturate(0.5 + 0.8 * bands * (0.65 + 0.35 * fine));
                density *= smoothstep(0.015, 0.04, abs(u - _RingParams.z));
                density *= smoothstep(0.0, 0.08, u) * smoothstep(1.0, 0.85, u);

                // The planet's shadow across the ring.
                float3 toLight = _KeyLightDir.xyz;
                float along = dot(centre - p, toLight);
                float3 closest = p + toLight * max(along, 0.0);
                float shadow = along > 0.0 ? lerp(0.12, 1.0, smoothstep(radius * 0.96, radius * 1.04, length(closest - centre))) : 1.0;

                float lit = 0.3 + 0.7 * abs(dot(ringNormal, toLight));
                float3 colour = _RingColor.rgb * (_BodyLight.rgb * (lit * shadow) + _BodyNight);
                return float4(colour, inside * density * _RingColor.a);
            }

            float3 SpaceSky_DrawPlanet(float3 colour, float3 dir, float pixelAngle, bool rocky)
            {
                float3 centre = _BodyDir.xyz;
                float angularRadius = _BodyDir.w;
                SkyBodyHit hit = SpaceSky_HitBody(dir, centre, angularRadius, pixelAngle);

                float ringT = 0.0;
                float4 ring = 0.0;
                if (_RingNormal.w > 0.5)
                {
                    ring = SpaceSky_Ring(dir, centre, sin(angularRadius), pixelAngle, ringT);
                }
                bool ringInFront = hit.coverage > 0.0 && ringT < hit.t;
                if (!ringInFront)
                {
                    colour = lerp(colour, ring.rgb, ring.a);
                }

                // Thin atmosphere glow just outside the lit limb.
                float outside = max(hit.angle - angularRadius, 0.0);
                float halo = exp(-outside / (angularRadius * 0.035)) * saturate(dot(hit.normal, _KeyLightDir.xyz) + 0.3);
                colour += _AtmosphereColor.rgb * (halo * (1.0 - hit.coverage) * 0.6);

                UNITY_BRANCH
                if (hit.coverage > 0.0)
                {
                    float3 local = float3(dot(hit.normal, _BodyAxisX.xyz), dot(hit.normal, _BodyAxisY.xyz),
                        dot(hit.normal, _BodyAxisZ.xyz));
                    float3 glow = 0.0;
                    float3 albedo = rocky ? SpaceSky_RockyAlbedo(local, glow) : SpaceSky_GasGiantAlbedo(local);
                    float3 surface = SpaceSky_ShadeSphere(albedo, hit.normal, dir) + glow;
                    colour = lerp(colour, surface, hit.coverage);
                }

                if (ringInFront)
                {
                    colour = lerp(colour, ring.rgb, ring.a);
                }

                return colour;
            }

            float3 SpaceSky_DrawStar(float3 colour, float3 dir, float pixelAngle)
            {
                float3 centre = _BodyDir.xyz;
                float angularRadius = _BodyDir.w;
                SkyBodyHit hit = SpaceSky_HitBody(dir, centre, angularRadius, pixelAngle);

                // Corona: a tight glow and a wide faint one, both outside the disc.
                float outside = max(hit.angle - angularRadius, 0.0) / angularRadius;
                float3 corona = _BodyColor0.rgb * (0.45 * exp(-outside * 5.0) + 0.1 * exp(-outside * 0.9));
                colour += corona * (1.0 - hit.coverage);

                UNITY_BRANCH
                if (hit.coverage > 0.0)
                {
                    float edge = saturate(hit.angle / angularRadius);
                    float limb = sqrt(saturate(1.0 - edge * edge));
                    float grain = SpaceSky_ValueNoise(hit.normal * 38.0 + _SkySeed) - 0.5;
                    float3 disc = lerp(_BodyColor1.rgb, _BodyColor0.rgb, pow(limb, 0.5)) * (_BodyParams.x * (1.0 + 0.08 * grain));
                    colour = lerp(colour, disc, hit.coverage);
                }

                return colour;
            }

            float3 SpaceSky_DrawMoon(float3 colour, float3 dir, float pixelAngle)
            {
                SkyBodyHit hit = SpaceSky_HitBody(dir, _MoonDir.xyz, _MoonDir.w, pixelAngle);
                UNITY_BRANCH
                if (hit.coverage > 0.0)
                {
                    float spots = SpaceSky_Fbm2(hit.normal * 5.0 + _SkySeed + 21.0);
                    float3 albedo = _MoonColor.rgb * lerp(0.7, 1.1, smoothstep(0.35, 0.65, spots));
                    colour = lerp(colour, SpaceSky_ShadeSphere(albedo, hit.normal, dir), hit.coverage);
                }

                return colour;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.direction);
                float pixelAngle = max(length(fwidth(dir)), 1e-5);

                float starDim;
                float band;
                float3 colour = SpaceSky_Background(dir, starDim, band);
                colour += SpaceSky_Stars(dir, input.positionCS.xy) * starDim;

                UNITY_BRANCH
                if (_BodyKind > 0.5 && _BodyKind < 1.5)
                {
                    colour = SpaceSky_DrawPlanet(colour, dir, pixelAngle, false);
                }
                else if (_BodyKind > 1.5 && _BodyKind < 2.5)
                {
                    colour = SpaceSky_DrawStar(colour, dir, pixelAngle);
                }
                else if (_BodyKind > 2.5)
                {
                    colour = SpaceSky_DrawPlanet(colour, dir, pixelAngle, true);
                }

                UNITY_BRANCH
                if (_MoonDir.w > 0.0)
                {
                    colour = SpaceSky_DrawMoon(colour, dir, pixelAngle);
                }

                return half4(colour * _SkyExposure, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
