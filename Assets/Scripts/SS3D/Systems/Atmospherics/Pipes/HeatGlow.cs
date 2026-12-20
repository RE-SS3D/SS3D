#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// How a heat-exchange pipe glows at the temperature of its gas, after /tg/'s <c>he_pipes.dm process()</c>: from 500 K,
    /// full at 2,000 K, in the colour of hot metal (<c>heat2colour</c>), red to orange. The range is cut into
    /// <see cref="MaxLevel"/> steps, each one shared material, so glowing pipes still batch.
    /// </summary>
    public static class HeatGlow
    {
        /// <summary>Where the glow starts (K).</summary>
        public const float StartKelvin = 500f;

        /// <summary>Where it is at its brightest (K).</summary>
        public const float FullKelvin = 2000f;

        public const byte MaxLevel = 32;

        /// <summary>Emission at the brightest, above 1 so it blooms.</summary>
        private const float FullEmission = 4f;

        /// <summary>How many steps the temperature must be off the shown one to change it, so a steady line doesn't flicker.</summary>
        private const float Deadband = 0.75f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");

        // By the pipe's own material; index 0 is that material.
        private static readonly Dictionary<Material, Material[]> Sets = new();

        /// <summary>The glow at a temperature, 0 for none.</summary>
        public static byte LevelOf(float kelvin) => (byte)Mathf.RoundToInt(Steps(kelvin));

        /// <summary>The glow at a temperature for a pipe that shows <paramref name="shown"/> now.</summary>
        public static byte LevelAfter(byte shown, float kelvin) =>
            Mathf.Abs(Steps(kelvin) - shown) < Deadband ? shown : LevelOf(kelvin);

        public static Color EmissionOf(byte level)
        {
            if (level == 0)
                return Color.black;

            float share = Mathf.Min(level, MaxLevel) / (float)MaxLevel;
            float kelvin = Mathf.Lerp(StartKelvin, FullKelvin, share);

            // /tg/ heat2colour below 6,600 K; there is no blue to speak of under 2,000 K.
            float green = Mathf.Clamp01((99.4708f * Mathf.Log(kelvin / 100f) - 161.1196f) / 255f);
            return new Color(1f, green, 0f).linear * (FullEmission * share);
        }

        /// <summary>The material for a pipe whose own is <paramref name="cold"/>.</summary>
        public static Material MaterialFor(Material cold, byte level)
        {
            if (level == 0 || cold == null)
                return cold;

            if (!Sets.TryGetValue(cold, out Material[] set))
                Sets[cold] = set = new Material[MaxLevel + 1];

            level = (byte)Mathf.Min(level, MaxLevel);
            if (set[level] == null)
                set[level] = Create(cold, level);

            return set[level];
        }

        /// <summary>Whether <paramref name="material"/> is <paramref name="cold"/> or one of its glowing copies.</summary>
        public static bool IsOf(Material cold, Material material) =>
            material == cold || (cold != null && material != null && Sets.TryGetValue(cold, out Material[] set)
                && System.Array.IndexOf(set, material) >= 0);

        private static float Steps(float kelvin) => Mathf.InverseLerp(StartKelvin, FullKelvin, kelvin) * MaxLevel;

        private static Material Create(Material cold, byte level)
        {
            var material = new Material(cold)
            {
                name = $"{cold.name}HeatGlow{level}",
                hideFlags = HideFlags.HideAndDontSave,
                enableInstancing = true,
            };
            if (material.HasProperty(EmissionMapId))
                material.SetTexture(EmissionMapId, Texture2D.whiteTexture);
            if (material.HasProperty(EmissionColorId))
                material.SetColor(EmissionColorId, EmissionOf(level));
            return material;
        }
    }
}
