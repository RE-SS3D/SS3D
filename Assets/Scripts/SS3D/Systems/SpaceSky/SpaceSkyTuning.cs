using System;
using UnityEngine;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>The big body a round's sky shows, if any (rendering-lighting.md §9).</summary>
    public enum SpaceBodyKind
    {
        /// <summary>No body: a denser nebula instead.</summary>
        None = 0,
        GasGiant = 1,
        Star = 2,
        Rocky = 3,
    }

    /// <summary>Four sRGB colours a gas giant's bands cycle through.</summary>
    [Serializable]
    public struct GasGiantPalette
    {
        public Color A;
        public Color B;
        public Color C;
        public Color D;

        public GasGiantPalette(Color a, Color b, Color c, Color d)
        {
            A = a;
            B = b;
            C = c;
            D = d;
        }
    }

    /// <summary>A rocky world: low, mid and high ground, optional ice caps and glowing cracks (sRGB).</summary>
    [Serializable]
    public struct RockyPalette
    {
        public Color Low;
        public Color Mid;
        public Color High;
        public Color Glow;

        [Tooltip("Strength of the glowing cracks; 0 for none.")]
        public float GlowStrength;

        [Tooltip("Ice caps from this |latitude| (0-1) up; 2 for none.")]
        public float CapLatitude;

        public RockyPalette(Color low, Color mid, Color high, Color glow, float glowStrength, float capLatitude)
        {
            Low = low;
            Mid = mid;
            High = high;
            Glow = glow;
            GlowStrength = glowStrength;
            CapLatitude = capLatitude;
        }
    }

    /// <summary>Two sRGB nebula colours the round's gas blends between.</summary>
    [Serializable]
    public struct NebulaPalette
    {
        public Color A;
        public Color B;

        public NebulaPalette(Color a, Color b)
        {
            A = a;
            B = b;
        }
    }

    /// <summary>
    /// Every number the space sky is rolled from, and the strength of the space light on the station. Lives on
    /// <see cref="SpaceSkySettings"/> (Project Settings › SS3D › Rendering › Space Sky); the defaults here are the values the
    /// asset was created with. A plain class so the recipe and its tests need no asset.
    /// </summary>
    [Serializable]
    public sealed class SpaceSkyTuning
    {
        [Header("Which body (weights, like /tg/'s random parallax layer)")]
        public float NoneWeight = 15f;
        public float GasGiantWeight = 40f;
        public float StarWeight = 20f;
        public float RockyWeight = 25f;

        [Header("Where it sits: below the deck, never overhead (degrees below the horizon)")]
        public float MinDepression = 25f;
        public float MaxDepression = 62f;

        [Header("Size (angular radius, degrees)")]
        public Vector2 GasGiantRadius = new(15f, 28f);
        public Vector2 StarRadius = new(3f, 7f);
        public Vector2 RockyRadius = new(9f, 18f);
        public Vector2 MoonRadius = new(1.6f, 3.2f);

        [Header("Extras (chance 0-1)")]
        public float RingChance = 0.45f;
        public float StormChance = 0.5f;
        public float MoonChance = 0.4f;

        [Header("Sky brightness")]
        [Tooltip("Multiplies the whole sky.")]
        public float SkyExposure = 1f;

        [Tooltip("Brightness of a star body's disc; above 1 it blooms.")]
        public float StarDiscIntensity = 1.8f;

        [Tooltip("Light falling on planets and rings in the sky.")]
        public float BodyLightIntensity = 0.9f;

        [Tooltip("Nebula strength on rounds with a body / with none.")]
        public Vector2 NebulaStrength = new(0.12f, 0.26f);

        public float StarBrightness = 1f;

        [Tooltip("Size of the stars' art pixels: at 1 they are 2 screen pixels wide at 1080p. Above about 1.5 the big sparkles can get cut off.")]
        public float StarSize = 1f;

        [Tooltip("How far a flickering star dims (0: no flicker, 1: goes out).")]
        [Range(0f, 1f)]
        public float StarFlickerDepth = 0.75f;

        [Tooltip("Flicker pace; at 1 a star dips every 1.5 to 4 seconds.")]
        public float StarFlickerSpeed = 1f;

        [Tooltip("Share of the stars that flicker.")]
        [Range(0f, 1f)]
        public float StarFlickerShare = 0.5f;

        [Header("Space light on the station (pre-rolloff, like fixture light)")]
        [Tooltip("The star's light on surfaces open to space (lattices, hull, airlock faces).")]
        public float StarlightStrength = 1.1f;

        [Tooltip("The big body's reflected light, from its direction, on faces turned toward it.")]
        public float PlanetshineStrength = 0.55f;

        [Tooltip("Direction-free starlight every exposed surface gets, tinted by the nebula.")]
        public float AmbientStrength = 0.16f;

        [Tooltip("How far starlight spills off open space through windows, breaches and open doors, in tiles (/tg/: 2).")]
        public int SpillRange = 2;

        [Tooltip("Share of the light kept per tile of spill.")]
        public float SpillFalloff = 0.45f;

        [Tooltip("/tg/'s COLOR_STARLIGHT, softened: the base colour of the ambient starlight.")]
        public Color StarlightColor = Hex(0xb4bafc);

        [Header("Palettes (sRGB)")]
        public GasGiantPalette[] GasGiants =
        {
            new(Hex(0xe9c9a0), Hex(0xc98f5e), Hex(0xf2e2c4), Hex(0xa86a48)),
            new(Hex(0x9fd8d3), Hex(0x6fb3c2), Hex(0xd6f0ea), Hex(0x4f8fa8)),
            new(Hex(0xc7b3e6), Hex(0x9c88c9), Hex(0xe8ddf5), Hex(0x7e6aae)),
            new(Hex(0xe8b4b8), Hex(0xc98a99), Hex(0xf6dcd9), Hex(0xa86f7e)),
            new(Hex(0xc8d9a5), Hex(0x9db47a), Hex(0xe6efcf), Hex(0x7d9460)),
            new(Hex(0x8fa8d8), Hex(0x6c84be), Hex(0xc9d6f0), Hex(0x4e66a0)),
        };

        public RockyPalette[] RockyWorlds =
        {
            new(Hex(0xb88a5e), Hex(0xd4a878), Hex(0x8c6446), Color.black, 0f, 2f),
            new(Hex(0x7f9fb3), Hex(0xa9c4d4), Hex(0xd9e8f0), Color.black, 0f, 0.55f),
            new(Hex(0x3a2a28), Hex(0x55392f), Hex(0x2a1e1e), Hex(0xff7a2e), 1.4f, 2f),
            new(Hex(0x3f6e8c), Hex(0x6e9a5a), Hex(0xa8b87a), Color.black, 0f, 0.7f),
            new(Hex(0x8c8a88), Hex(0xa9a6a2), Hex(0x6e6c6a), Color.black, 0f, 2f),
        };

        [Tooltip("Star colours, coolest to hottest.")]
        public Color[] Stars =
        {
            Hex(0xff9a6a),
            Hex(0xffc08a),
            Hex(0xffe8c0),
            Hex(0xf2f4ff),
            Hex(0xa8c4ff),
        };

        [Tooltip("/tg/'s space gas colours (teal, green, silver, yellow, cyan, orange, purple), in pairs.")]
        public NebulaPalette[] Nebulae =
        {
            new(Hex(0x3fa7a0), Hex(0x3f6fb0)),
            new(Hex(0x5ab070), Hex(0x3a8a9a)),
            new(Hex(0x9aa4b8), Hex(0x6a7488)),
            new(Hex(0xd0b050), Hex(0xc07840)),
            new(Hex(0x40b8d0), Hex(0x4a6ad0)),
            new(Hex(0xd88a4a), Hex(0xb04a5a)),
            new(Hex(0x8a5ac8), Hex(0xc85a9a)),
        };

        public static Color Hex(int rgb) =>
            new(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}
