using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// How the crystal looks and sounds at a given power, /tg/'s light and hum formulas (digest §8.2, §5.5).
    /// </summary>
    public static class SupermatterVisuals
    {
        /// <summary>Synced power resolution (MeV per band step).</summary>
        public const float MeVPerBand = 250f;

        /// <summary>/tg/ glows red above this share of heat power generation.</summary>
        public const float GlowHeatPower = 0.8f;

        public static readonly Color CalmColour = new Color32(0xff, 0xd0, 0x4f, 0xff);
        public static readonly Color GlowColour = new Color32(0xaa, 0x2c, 0x16, 0xff);

        public static byte PowerBand(float mev) => (byte)Mathf.Clamp(Mathf.FloorToInt(mev / MeVPerBand), 0, byte.MaxValue);

        public static float PowerFromBand(byte band) => band * MeVPerBand;

        /// <summary>Light reach in tiles: ceil(clamp(P / 500, 4, 10)).</summary>
        public static float LightRange(float mev) => Mathf.Ceil(Mathf.Clamp(mev / 500f, 4f, 10f));

        /// <summary>/tg/ light power 1–5: ceil(clamp(P / 1000, 1, 5)).</summary>
        public static float LightPower(float mev) => Mathf.Ceil(Mathf.Clamp(mev / 1000f, 1f, 5f));

        /// <summary>Hum volume 0.5–1: /tg/'s clamp(50 + P / 50, 50, 100) out of 100.</summary>
        public static float HumVolume(float mev) => Mathf.Clamp(50f + mev / 50f, 50f, 100f) / 100f;

        /// <summary>/tg/ plays the arc's <c>emitter2.ogg</c> at 70 of 100.</summary>
        public const float ZapVolume = 0.7f;

        /// <summary>
        /// /tg/ swaps the hum for the delamming loop at damage 300 of its 900 explosion point; on SS3D's 0–100 damage
        /// that is integrity below two thirds.
        /// </summary>
        public static bool Delamming(float integrityPercent) => integrityPercent < 100f - 100f * 300f / 900f;

        public static Color LightColour(bool glowing) => glowing ? GlowColour : CalmColour;
    }
}
