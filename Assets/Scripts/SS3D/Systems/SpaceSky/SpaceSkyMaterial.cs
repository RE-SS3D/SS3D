using UnityEngine;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>Writes a <see cref="SpaceSkyLook"/> into a <c>SS3D/Space Sky</c> material (SpaceSky.shader).</summary>
    public static class SpaceSkyMaterial
    {
        /// <summary>Resources path of the sky shader.</summary>
        public const string ShaderResource = "SpaceSky/SpaceSky";

        private static readonly int SkySeedId = Shader.PropertyToID("_SkySeed");
        private static readonly int SkyExposureId = Shader.PropertyToID("_SkyExposure");
        private static readonly int SpaceColorId = Shader.PropertyToID("_SpaceColor");
        private static readonly int NebulaColorAId = Shader.PropertyToID("_NebulaColorA");
        private static readonly int NebulaColorBId = Shader.PropertyToID("_NebulaColorB");
        private static readonly int NebulaParamsId = Shader.PropertyToID("_NebulaParams");
        private static readonly int BandNormalId = Shader.PropertyToID("_BandNormal");
        private static readonly int BandColorId = Shader.PropertyToID("_BandColor");
        private static readonly int StarParamsId = Shader.PropertyToID("_StarParams");
        private static readonly int StarFlickerId = Shader.PropertyToID("_StarFlicker");
        private static readonly int BodyKindId = Shader.PropertyToID("_BodyKind");
        private static readonly int BodyDirId = Shader.PropertyToID("_BodyDir");
        private static readonly int BodyAxisXId = Shader.PropertyToID("_BodyAxisX");
        private static readonly int BodyAxisYId = Shader.PropertyToID("_BodyAxisY");
        private static readonly int BodyAxisZId = Shader.PropertyToID("_BodyAxisZ");
        private static readonly int BodyColor0Id = Shader.PropertyToID("_BodyColor0");
        private static readonly int BodyColor1Id = Shader.PropertyToID("_BodyColor1");
        private static readonly int BodyColor2Id = Shader.PropertyToID("_BodyColor2");
        private static readonly int BodyColor3Id = Shader.PropertyToID("_BodyColor3");
        private static readonly int BodyParamsId = Shader.PropertyToID("_BodyParams");
        private static readonly int BodyCapId = Shader.PropertyToID("_BodyCap");
        private static readonly int StormParamsId = Shader.PropertyToID("_StormParams");
        private static readonly int AtmosphereColorId = Shader.PropertyToID("_AtmosphereColor");
        private static readonly int BodyLightId = Shader.PropertyToID("_BodyLight");
        private static readonly int BodyNightId = Shader.PropertyToID("_BodyNight");
        private static readonly int KeyLightDirId = Shader.PropertyToID("_KeyLightDir");
        private static readonly int RingNormalId = Shader.PropertyToID("_RingNormal");
        private static readonly int RingParamsId = Shader.PropertyToID("_RingParams");
        private static readonly int RingColorId = Shader.PropertyToID("_RingColor");
        private static readonly int MoonDirId = Shader.PropertyToID("_MoonDir");
        private static readonly int MoonColorId = Shader.PropertyToID("_MoonColor");
        private static readonly int HyperspaceId = Shader.PropertyToID("_Hyperspace");

        private static readonly int SkyPlainId = Shader.PropertyToID("_SkyPlain");

        /// <summary>Draws only the space colour, with no nebula, stars or body.</summary>
        public static void SetPlain(Material material, bool plain) => material.SetFloat(SkyPlainId, plain ? 1f : 0f);

        /// <summary>A new sky material, or null when the shader is missing from the build.</summary>
        public static Material Create()
        {
            Shader shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null || !shader.isSupported)
            {
                return null;
            }

            return new Material(shader)
            {
                name = "Space Sky (runtime)",
                hideFlags = HideFlags.DontSave,
            };
        }

        public static void Apply(Material material, SpaceSkyLook look)
        {
            material.SetFloat(SkySeedId, look.NoiseOffset);
            material.SetFloat(SkyExposureId, look.SkyExposure);
            material.SetVector(SpaceColorId, ToVector(look.SpaceColor));
            material.SetVector(NebulaColorAId, ToVector(look.NebulaA));
            material.SetVector(NebulaColorBId, ToVector(look.NebulaB));
            material.SetVector(NebulaParamsId, look.NebulaParams);
            material.SetVector(BandNormalId, WithW(look.BandNormal, look.BandWidth));
            material.SetVector(BandColorId, ToVector(look.BandColor));
            material.SetVector(StarParamsId, new Vector4(1f, look.StarBrightness, look.StarSize, 0.8f));
            material.SetVector(StarFlickerId, new Vector4(look.StarFlickerDepth, look.StarFlickerSpeed, look.StarFlickerShare, 0f));

            material.SetFloat(BodyKindId, (float)look.Body);
            material.SetVector(BodyDirId, WithW(look.BodyDirection, look.BodyAngularRadius));
            material.SetVector(BodyAxisXId, look.BodyAxisX);
            material.SetVector(BodyAxisYId, look.BodyAxisY);
            material.SetVector(BodyAxisZId, look.BodyAxisZ);
            material.SetVector(BodyColor0Id, ToVector(look.BodyColor0));
            material.SetVector(BodyColor1Id, ToVector(look.BodyColor1));
            material.SetVector(BodyColor2Id, ToVector(look.BodyColor2));
            material.SetVector(BodyColor3Id, ToVector(look.BodyColor3));
            material.SetVector(BodyParamsId, look.BodyParams);
            material.SetFloat(BodyCapId, look.BodyCapLatitude > 0f ? look.BodyCapLatitude : 2f);
            material.SetVector(StormParamsId, look.Storm);
            material.SetVector(AtmosphereColorId, ToVector(look.Atmosphere));
            material.SetVector(BodyLightId, ToVector(look.KeyLightColor * look.BodyLightIntensity));
            material.SetFloat(BodyNightId, 0.03f);
            material.SetVector(KeyLightDirId, look.KeyLightDirection);

            material.SetVector(RingNormalId, WithW(look.BodyAxisY, look.HasRing ? 1f : 0f));
            material.SetVector(RingParamsId, look.RingParams);
            material.SetVector(RingColorId, new Vector4(look.RingColor.r, look.RingColor.g, look.RingColor.b, look.RingColor.a));
            material.SetVector(MoonDirId, WithW(look.MoonDirection, look.HasMoon ? look.MoonAngularRadius : 0f));
            material.SetVector(MoonColorId, ToVector(look.MoonColor));
        }

        /// <summary>How much of the sky is hyperspace (0–1), rushing past on the way to <paramref name="heading"/>.</summary>
        public static void SetHyperspace(Material material, float amount, Vector3 heading) =>
            material.SetVector(HyperspaceId, new Vector4(heading.x, 0f, heading.z, amount));

        private static Vector4 ToVector(Color colour) => new(colour.r, colour.g, colour.b, 0f);

        private static Vector4 WithW(Vector3 xyz, float w) => new(xyz.x, xyz.y, xyz.z, w);
    }
}
