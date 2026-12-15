using UnityEngine;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>
    /// Publishes the space light to the station shaders (<c>StationFlatLighting.hlsl</c>, <c>Station_SpaceLight</c>):
    /// the round's star from above, the big body's reflected light from its direction and a nebula-tinted ambient,
    /// all scaled per pixel by the exposure field (<see cref="SpaceExposureField"/>), so only what is open to space is lit
    /// (rendering-lighting.md §9).
    /// </summary>
    public static class SpaceLightGlobals
    {
        private static readonly int ExposureId = Shader.PropertyToID("_SS3DSpaceExposure");
        private static readonly int ExposureRectId = Shader.PropertyToID("_SS3DSpaceExposureRect");
        private static readonly int KeyId = Shader.PropertyToID("_SS3DSpaceKey");
        private static readonly int KeyColorId = Shader.PropertyToID("_SS3DSpaceKeyColor");
        private static readonly int FillId = Shader.PropertyToID("_SS3DSpaceFill");
        private static readonly int FillColorId = Shader.PropertyToID("_SS3DSpaceFillColor");
        private static readonly int AmbientId = Shader.PropertyToID("_SS3DSpaceAmbient");

        public static void Publish(SpaceSkyLook look, SpaceSkyTuning tuning, Texture exposure, SpaceExposureField field)
        {
            Vector3 key = look.KeyLightDirection;
            Vector3 fill = look.BodyDirection;
            Shader.SetGlobalTexture(ExposureId, exposure);
            Shader.SetGlobalVector(ExposureRectId,
                new Vector4(field.OriginX, field.OriginZ, 1f / field.Width, 1f / field.Height));
            Shader.SetGlobalVector(KeyId, new Vector4(key.x, key.y, key.z, 1f));
            Shader.SetGlobalVector(KeyColorId, Strength(look.KeyLightColor, tuning.StarlightStrength));
            Shader.SetGlobalVector(FillId, new Vector4(fill.x, fill.y, fill.z, 0f));
            Shader.SetGlobalVector(FillColorId, Strength(look.FillColor, tuning.PlanetshineStrength));
            Shader.SetGlobalVector(AmbientId, Strength(look.AmbientColor, tuning.AmbientStrength));
        }

        /// <summary>No space light: the station is lit by its fixtures alone (no map loaded, or the system went away).</summary>
        public static void Clear()
        {
            Shader.SetGlobalVector(KeyId, Vector4.zero);
        }

        private static Vector4 Strength(Color colour, float strength) =>
            new(colour.r * strength, colour.g * strength, colour.b * strength, 0f);
    }
}
