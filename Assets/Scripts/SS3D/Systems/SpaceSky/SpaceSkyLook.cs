using UnityEngine;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>
    /// One round's sky and the light it throws on the station, as <see cref="SpaceSkyRecipe"/> rolled it. Directions are
    /// world-space unit vectors; colours are linear. Drawn by <c>SpaceSky.shader</c> (<see cref="SpaceSkyMaterial"/>) and
    /// lit onto the station by <see cref="SpaceLightGlobals"/>.
    /// </summary>
    public struct SpaceSkyLook
    {
        public int Seed;

        /// <summary>The seed reduced to 0-100, the shader's noise offset.</summary>
        public float NoiseOffset;

        public Color SpaceColor;
        public Color NebulaA;
        public Color NebulaB;

        /// <summary>x strength, y scale, z warp, w coverage threshold.</summary>
        public Vector4 NebulaParams;

        public Vector3 BandNormal;
        public float BandWidth;
        public Color BandColor;
        public float StarBrightness;
        public float StarSize;
        public float StarFlickerDepth;
        public float StarFlickerSpeed;
        public float StarFlickerShare;

        public SpaceBodyKind Body;

        /// <summary>From the station toward the body's centre; always below the horizon.</summary>
        public Vector3 BodyDirection;

        public float BodyAngularRadius;

        /// <summary>The body's own frame: Y is its spin axis (and a ring's normal).</summary>
        public Vector3 BodyAxisX;
        public Vector3 BodyAxisY;
        public Vector3 BodyAxisZ;

        public Color BodyColor0;
        public Color BodyColor1;
        public Color BodyColor2;
        public Color BodyColor3;

        /// <summary>x band frequency or disc intensity, y detail scale, z turbulence, w glow strength.</summary>
        public Vector4 BodyParams;

        public float BodyCapLatitude;

        /// <summary>xyz a direction in the body's frame, w its size; w = 0 for no storm.</summary>
        public Vector4 Storm;

        public Color Atmosphere;

        public bool HasRing;

        /// <summary>x inner, y outer (body radii), z gap (0-1 across), w band frequency.</summary>
        public Vector4 RingParams;

        /// <summary>rgb colour, a opacity.</summary>
        public Color RingColor;

        public bool HasMoon;
        public Vector3 MoonDirection;
        public float MoonAngularRadius;
        public Color MoonColor;

        /// <summary>Toward the star that lights the station and the sky's bodies; always above the horizon.</summary>
        public Vector3 KeyLightDirection;

        /// <summary>The star's colour at unit strength.</summary>
        public Color KeyLightColor;

        /// <summary>What the body reflects toward the station (its colour, lit share and size), at unit strength.</summary>
        public Color FillColor;

        /// <summary>The direction-free starlight, nebula-tinted, at unit strength.</summary>
        public Color AmbientColor;

        public float SkyExposure;
        public float BodyLightIntensity;

        /// <summary>A few words for the console: "ringed gas giant with a moon".</summary>
        public string Description;
    }
}
