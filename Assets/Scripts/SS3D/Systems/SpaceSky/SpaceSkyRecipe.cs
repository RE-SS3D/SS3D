using System.Text;
using UnityEngine;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>
    /// Rolls a round's <see cref="SpaceSkyLook"/> from a seed (rendering-lighting.md §9). Pure and deterministic: every
    /// client derives the same sky from the same seed, so nothing about the sky is sent over the network. Each part (body,
    /// light, nebula, extras) draws from its own stream, so forcing the body from the console keeps the round's nebula.
    /// </summary>
    public static class SpaceSkyRecipe
    {
        private const uint BodyStream = 1;
        private const uint LightStream = 2;
        private const uint NebulaStream = 3;
        private const uint ExtrasStream = 4;

        /// <summary>
        /// The round's seed from what clients already share: when the server started and which round of it this is. Two
        /// rounds of one server, or round 1 of two servers, get different skies.
        /// </summary>
        public static int RoundSeed(long serverStartedUnix, int roundId)
        {
            unchecked
            {
                uint hash = (uint)serverStartedUnix ^ (uint)(serverStartedUnix >> 32);
                hash = hash * 0x9E3779B1u ^ ((uint)roundId * 0x85EBCA77u);
                hash ^= hash >> 15;
                hash *= 0x2C1B3C6Du;
                hash ^= hash >> 12;
                return (int)hash;
            }
        }

        public static SpaceSkyLook Roll(int seed, SpaceSkyTuning tuning, SpaceBodyKind? forcedBody = null)
        {
            tuning ??= new SpaceSkyTuning();
            SkyRandom bodyRandom = new(seed, BodyStream);
            SkyRandom lightRandom = new(seed, LightStream);
            SkyRandom nebulaRandom = new(seed, NebulaStream);
            SkyRandom extrasRandom = new(seed, ExtrasStream);

            SpaceSkyLook look = default;
            look.Seed = seed;
            look.NoiseOffset = nebulaRandom.Range(0f, 100f);
            look.SkyExposure = tuning.SkyExposure;
            look.BodyLightIntensity = tuning.BodyLightIntensity;
            look.StarBrightness = tuning.StarBrightness;
            look.StarSize = tuning.StarSize;
            look.StarFlickerDepth = tuning.StarFlickerDepth;
            look.StarFlickerSpeed = tuning.StarFlickerSpeed;
            look.StarFlickerShare = tuning.StarFlickerShare;
            // Rolled even when forced, so a forced body still sits where the round's would have.
            SpaceBodyKind rolled = PickBody(ref bodyRandom, tuning);
            look.Body = forcedBody ?? rolled;

            // The body sits below the deck plane, where the top-down camera sees past the station; never overhead.
            float azimuth = bodyRandom.Range(0f, 2f * Mathf.PI);
            float depression = bodyRandom.Range(tuning.MinDepression, tuning.MaxDepression) * Mathf.Deg2Rad;
            look.BodyDirection = FromAngles(azimuth, -depression);

            Color starColour = Pick(tuning.Stars, ref lightRandom, Color.white).linear;
            RollKeyLight(ref look, ref lightRandom, azimuth, starColour);
            RollNebula(ref look, ref nebulaRandom, tuning);

            switch (look.Body)
            {
                case SpaceBodyKind.GasGiant:
                    RollGasGiant(ref look, ref bodyRandom, ref extrasRandom, tuning);
                    break;
                case SpaceBodyKind.Star:
                    RollStar(ref look, ref bodyRandom, tuning, starColour);
                    break;
                case SpaceBodyKind.Rocky:
                    RollRocky(ref look, ref bodyRandom, tuning);
                    break;
            }

            if ((look.Body is SpaceBodyKind.GasGiant or SpaceBodyKind.Rocky) && extrasRandom.Chance(tuning.MoonChance))
            {
                RollMoon(ref look, ref extrasRandom, tuning);
            }

            look.FillColor = PlanetshineOf(look);
            look.AmbientColor = AmbientOf(look, tuning);
            look.Description = Describe(look);
            return look;
        }

        private static SpaceBodyKind PickBody(ref SkyRandom random, SpaceSkyTuning tuning)
        {
            float none = Mathf.Max(0f, tuning.NoneWeight);
            float gas = Mathf.Max(0f, tuning.GasGiantWeight);
            float star = Mathf.Max(0f, tuning.StarWeight);
            float rocky = Mathf.Max(0f, tuning.RockyWeight);
            float roll = random.Value() * (none + gas + star + rocky);
            if (roll < none)
            {
                return SpaceBodyKind.None;
            }

            if (roll < none + gas)
            {
                return SpaceBodyKind.GasGiant;
            }

            return roll < none + gas + star ? SpaceBodyKind.Star : SpaceBodyKind.Rocky;
        }

        /// <summary>
        /// The star that lights the station is above the deck. When the body is that star, its light keeps the star's
        /// side (azimuth) but comes from above, so the tops of lattices and hull that the camera sees are lit.
        /// </summary>
        private static void RollKeyLight(ref SpaceSkyLook look, ref SkyRandom random, float bodyAzimuth, Color starColour)
        {
            float azimuth = random.Range(0f, 2f * Mathf.PI);
            float elevation = random.Range(30f, 62f) * Mathf.Deg2Rad;
            Color colour = Color.Lerp(starColour, Color.white, 0.55f);
            if (look.Body == SpaceBodyKind.Star)
            {
                azimuth = bodyAzimuth;
                colour = starColour;
            }

            look.KeyLightDirection = FromAngles(azimuth, elevation);
            look.KeyLightColor = Normalised(colour);
        }

        private static void RollNebula(ref SpaceSkyLook look, ref SkyRandom random, SpaceSkyTuning tuning)
        {
            NebulaPalette palette = Pick(tuning.Nebulae, ref random, new NebulaPalette(Color.gray, Color.gray));
            Color a = palette.A.linear;
            Color b = palette.B.linear;
            if (random.Chance(0.5f))
            {
                (a, b) = (b, a);
            }

            bool rich = look.Body == SpaceBodyKind.None;
            float strength = (rich ? tuning.NebulaStrength.y : tuning.NebulaStrength.x) * random.Range(0.8f, 1.2f);
            float coverage = rich ? random.Range(0.36f, 0.44f) : random.Range(0.45f, 0.53f);
            look.NebulaA = a;
            look.NebulaB = b;
            look.NebulaParams = new Vector4(strength, random.Range(1.6f, 2.8f), random.Range(0.6f, 1.2f), coverage);
            look.SpaceColor = new Color(0.0025f, 0.003f, 0.006f) + Normalised(Color.Lerp(a, b, 0.5f)) * 0.0015f;
            look.BandNormal = RandomUnit(ref random);
            look.BandWidth = random.Range(0.18f, 0.32f);
            look.BandColor = Color.Lerp(Normalised(a), tuning.StarlightColor.linear, 0.5f) * 0.03f;
        }

        private static void RollGasGiant(ref SpaceSkyLook look, ref SkyRandom random, ref SkyRandom extras, SpaceSkyTuning tuning)
        {
            look.BodyAngularRadius = random.Range(tuning.GasGiantRadius.x, tuning.GasGiantRadius.y) * Mathf.Deg2Rad;
            GasGiantPalette palette = Pick(tuning.GasGiants,
                ref random, new GasGiantPalette(Color.gray, Color.gray, Color.white, Color.gray));
            look.BodyColor0 = palette.A.linear;
            look.BodyColor1 = palette.B.linear;
            look.BodyColor2 = palette.C.linear;
            look.BodyColor3 = palette.D.linear;
            look.BodyParams = new Vector4(random.Range(5f, 11f), random.Range(0.8f, 1.4f), random.Range(0.8f, 1.8f), 0f);
            look.Atmosphere = palette.C.linear * 0.35f;
            SetBodyFrame(ref look, ref random, 28f);

            if (extras.Chance(tuning.StormChance))
            {
                float latitude = extras.Range(-0.5f, 0.5f);
                float longitude = extras.Range(0f, 2f * Mathf.PI);
                look.Storm = FromAngles(longitude, latitude);
                look.Storm.w = extras.Range(0.12f, 0.22f);
            }

            if (extras.Chance(tuning.RingChance))
            {
                look.HasRing = true;
                look.RingParams = new Vector4(extras.Range(1.3f, 1.6f), extras.Range(2.0f, 2.6f), extras.Range(0.45f, 0.75f),
                    extras.Range(6f, 12f));
                Color ring = Color.Lerp(palette.C.linear, palette.A.linear, 0.4f);
                ring.a = extras.Range(0.8f, 0.95f);
                look.RingColor = ring;
            }
        }

        private static void RollStar(ref SpaceSkyLook look, ref SkyRandom random, SpaceSkyTuning tuning, Color starColour)
        {
            look.BodyAngularRadius = random.Range(tuning.StarRadius.x, tuning.StarRadius.y) * Mathf.Deg2Rad;
            Color disc = Normalised(starColour);
            look.BodyColor0 = disc;
            look.BodyColor1 = new Color(disc.r * 0.8f, disc.g * 0.55f, disc.b * 0.4f);
            look.BodyParams = new Vector4(tuning.StarDiscIntensity, 0f, 0f, 0f);
            SetBodyFrame(ref look, ref random, 0f);
        }

        private static void RollRocky(ref SpaceSkyLook look, ref SkyRandom random, SpaceSkyTuning tuning)
        {
            look.BodyAngularRadius = random.Range(tuning.RockyRadius.x, tuning.RockyRadius.y) * Mathf.Deg2Rad;
            RockyPalette palette = Pick(tuning.RockyWorlds,
                ref random, new RockyPalette(Color.gray, Color.gray, Color.gray, Color.black, 0f, 2f));
            look.BodyColor0 = palette.Low.linear;
            look.BodyColor1 = palette.Mid.linear;
            look.BodyColor2 = palette.High.linear;
            look.BodyColor3 = palette.Glow.linear;
            look.BodyParams = new Vector4(0f, random.Range(1.6f, 2.6f), 0f, palette.GlowStrength);
            look.BodyCapLatitude = palette.CapLatitude;
            look.Atmosphere = palette.Mid.linear * 0.12f;
            SetBodyFrame(ref look, ref random, 25f);
        }

        /// <summary>A small moon beside the body, clear of it and still below the horizon.</summary>
        private static void RollMoon(ref SpaceSkyLook look, ref SkyRandom random, SpaceSkyTuning tuning)
        {
            float radius = random.Range(tuning.MoonRadius.x, tuning.MoonRadius.y) * Mathf.Deg2Rad;
            float separation = look.BodyAngularRadius + radius + random.Range(3f, 12f) * Mathf.Deg2Rad;
            Vector3 tangent = Vector3.Cross(look.BodyDirection, RandomUnit(ref random)).normalized;
            Vector3 moon = Rotate(look.BodyDirection, tangent, separation);
            float lowest = -Mathf.Sin(tuning.MinDepression * 0.5f * Mathf.Deg2Rad);
            if (moon.y > lowest)
            {
                moon = Rotate(look.BodyDirection, -tangent, separation);
            }

            if (moon.y > lowest)
            {
                return;
            }

            look.HasMoon = true;
            look.MoonDirection = moon;
            look.MoonAngularRadius = radius;
            float grey = random.Range(0.32f, 0.5f);
            look.MoonColor = Color.Lerp(new Color(grey, grey * 0.97f, grey * 0.94f), look.BodyColor1, 0.2f);
        }

        /// <summary>
        /// The body's spin axis, tilted up to <paramref name="maxTilt"/> degrees off straight up, so bands and rings stay
        /// near the deck plane and a ring reads as an open ellipse from the station.
        /// </summary>
        private static void SetBodyFrame(ref SpaceSkyLook look, ref SkyRandom random, float maxTilt)
        {
            Vector3 tiltAxis = FromAngles(random.Range(0f, 2f * Mathf.PI), 0f);
            Vector3 axisY = Rotate(Vector3.up, tiltAxis, random.Range(0f, maxTilt) * Mathf.Deg2Rad);
            Vector3 axisX = Vector3.Cross(tiltAxis, axisY).normalized;
            axisX = Rotate(axisX, axisY, random.Range(0f, 2f * Mathf.PI));
            look.BodyAxisY = axisY;
            look.BodyAxisX = axisX;
            look.BodyAxisZ = Vector3.Cross(axisX, axisY);
        }

        /// <summary>
        /// What the body throws back on the station, from its direction: its colour under the star, times how much of its
        /// lit side faces the station and how big it is. A star body lights from there directly.
        /// </summary>
        private static Color PlanetshineOf(SpaceSkyLook look)
        {
            float size = Mathf.Clamp01(look.BodyAngularRadius / (25f * Mathf.Deg2Rad));
            switch (look.Body)
            {
                case SpaceBodyKind.Star:
                    return look.KeyLightColor * Mathf.Clamp01(look.BodyAngularRadius / (5f * Mathf.Deg2Rad));
                case SpaceBodyKind.GasGiant:
                case SpaceBodyKind.Rocky:
                    Color average = look.Body == SpaceBodyKind.GasGiant
                        ? (look.BodyColor0 + look.BodyColor1 + look.BodyColor2 + look.BodyColor3) * 0.25f
                        : (look.BodyColor0 + look.BodyColor1 + look.BodyColor2) * (1f / 3f);
                    float phase = 0.5f + 0.5f * Vector3.Dot(-look.BodyDirection, look.KeyLightDirection);
                    Color shine = average * look.KeyLightColor * (phase * size);
                    shine.a = 1f;
                    return shine;
                default:
                    return Color.black;
            }
        }

        /// <summary>The starlight colour (/tg/'s COLOR_STARLIGHT) pulled toward the round's nebula, as /tg/'s nebula traits tint it.</summary>
        private static Color AmbientOf(SpaceSkyLook look, SpaceSkyTuning tuning)
        {
            Color nebula = Normalised(look.NebulaA + look.NebulaB);
            float pull = look.Body == SpaceBodyKind.None ? 0.5f : 0.3f;
            return Normalised(Color.Lerp(Normalised(tuning.StarlightColor.linear), nebula, pull));
        }

        private static string Describe(SpaceSkyLook look)
        {
            StringBuilder text = new();
            switch (look.Body)
            {
                case SpaceBodyKind.None:
                    text.Append("open nebula");
                    break;
                case SpaceBodyKind.GasGiant:
                    text.Append(look.HasRing ? "ringed gas giant" : "gas giant");
                    if (look.Storm.w > 0f)
                    {
                        text.Append(" with a storm");
                    }

                    break;
                case SpaceBodyKind.Star:
                    text.Append("star");
                    break;
                case SpaceBodyKind.Rocky:
                    text.Append(look.BodyParams.w > 0f ? "molten world" : "rocky world");
                    break;
            }

            if (look.HasMoon)
            {
                text.Append(" and a moon");
            }

            if (look.Body != SpaceBodyKind.None)
            {
                float depression = -Mathf.Asin(look.BodyDirection.y) * Mathf.Rad2Deg;
                text.Append($", {depression:0}° below the deck");
            }

            text.Append($" (seed {look.Seed})");
            return text.ToString();
        }

        private static T Pick<T>(T[] options, ref SkyRandom random, T fallback)
        {
            if (options == null || options.Length == 0)
            {
                random.Value();
                return fallback;
            }

            return options[random.Index(options.Length)];
        }

        /// <summary>Azimuth around world up from +X toward +Z; elevation above the deck plane (negative below).</summary>
        private static Vector3 FromAngles(float azimuth, float elevation)
        {
            float flat = Mathf.Cos(elevation);
            return new Vector3(flat * Mathf.Cos(azimuth), Mathf.Sin(elevation), flat * Mathf.Sin(azimuth));
        }

        private static Vector3 RandomUnit(ref SkyRandom random)
        {
            float z = random.Range(-1f, 1f);
            float angle = random.Range(0f, 2f * Mathf.PI);
            float flat = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(flat * Mathf.Cos(angle), z, flat * Mathf.Sin(angle));
        }

        /// <summary>Rodrigues rotation of <paramref name="v"/> about the unit <paramref name="axis"/>.</summary>
        private static Vector3 Rotate(Vector3 v, Vector3 axis, float radians)
        {
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return v * cos + Vector3.Cross(axis, v) * sin + axis * (Vector3.Dot(axis, v) * (1f - cos));
        }

        /// <summary>Scaled so the brightest channel is 1: a colour at unit strength.</summary>
        private static Color Normalised(Color colour)
        {
            float peak = Mathf.Max(colour.r, Mathf.Max(colour.g, colour.b));
            if (peak <= 1e-5f)
            {
                return Color.white;
            }

            return new Color(colour.r / peak, colour.g / peak, colour.b / peak, 1f);
        }

        /// <summary>A small PCG stream, one per part of the sky, so parts don't reshuffle each other.</summary>
        private struct SkyRandom
        {
            private uint _state;

            public SkyRandom(int seed, uint stream)
            {
                unchecked
                {
                    _state = (uint)seed * 0x9E3779B1u + stream * 0x632BE5ABu + 0x2545F491u;
                }

                NextUInt();
            }

            public uint NextUInt()
            {
                unchecked
                {
                    _state = _state * 747796405u + 2891336453u;
                    uint word = ((_state >> (int)((_state >> 28) + 4u)) ^ _state) * 277803737u;
                    return (word >> 22) ^ word;
                }
            }

            public float Value() => (NextUInt() >> 8) * (1f / 16777216f);

            public float Range(float min, float max) => min + (max - min) * Value();

            public int Index(int count) => Mathf.Min((int)(Value() * count), count - 1);

            public bool Chance(float probability) => Value() < probability;
        }
    }
}
