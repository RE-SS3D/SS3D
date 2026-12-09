using SS3D.Systems.Atmospherics;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Fire soot on people (<see cref="CharacterSoot"/>). The body's soot follows each zone's burn damage, so it heals
    /// with it (owner, 2026-12-09). A worn garment's soot builds with exposure, like the room's char
    /// (<see cref="AtmosScorch"/>), and stays on the item. Cosmetic: soot changes nothing about the garment.
    /// Levels are 0..1, packed one byte per <see cref="BodyZone"/> into a ulong (zone 0 in the lowest byte).
    /// </summary>
    public static class CharacterSootRules
    {
        /// <summary>Burn on a zone where its skin starts to blacken.</summary>
        public const float BodySootStartBurn = 5f;

        /// <summary>Burn on a zone where its skin is fully blackened (a severe burn is 50).</summary>
        public const float BodySootFullBurn = 45f;

        /// <summary>Seconds of a napalm coating on a zone that blacken its clothes completely.</summary>
        public const float SecondsToSootInNapalm = 3f;

        /// <summary>
        /// Fire burns from the floor up: how fast each zone's clothes soot in burning or hot air, against the room's char
        /// rate. Indexed by <see cref="BodyZone"/>.
        /// </summary>
        private static readonly float[] AirExposureByZone = { 0.7f, 0.8f, 0.8f, 0.8f, 1f, 1f, 0.9f };

        /// <summary>Soot shown on a zone of skin carrying <paramref name="burn"/> damage.</summary>
        public static float BodyLevel(float burn) =>
            Mathf.Clamp01((burn - BodySootStartBurn) / (BodySootFullBurn - BodySootStartBurn));

        /// <summary>
        /// Adds <paramref name="seconds"/> in air burning at <paramref name="burnIntensity"/> and <paramref name="kelvin"/>,
        /// plus <paramref name="napalmSeconds"/> of napalm on each zone (may be null), to a garment's per-zone soot.
        /// Kept as floats on the server: a slow heat char adds less than one byte step per tick.
        /// </summary>
        public static void Accumulate(float[] levels, float burnIntensity, float kelvin, float seconds, float[] napalmSeconds)
        {
            float airRate = AtmosScorch.CharRate(burnIntensity, kelvin);
            for (int zone = 0; zone < HealthConstants.ZoneCount; zone++)
            {
                float level = levels[zone] + airRate * AirExposureByZone[zone] * seconds;
                if (napalmSeconds != null)
                    level += napalmSeconds[zone] / SecondsToSootInNapalm;
                levels[zone] = Mathf.Clamp01(level);
            }
        }

        public static ulong Pack(float[] levels)
        {
            ulong packed = 0UL;
            for (int zone = 0; zone < HealthConstants.ZoneCount; zone++)
                packed = WithLevel(packed, zone, levels[zone]);
            return packed;
        }

        public static float Level(ulong packed, int zone) => ((packed >> (zone * 8)) & 0xFFUL) / 255f;

        public static ulong WithLevel(ulong packed, int zone, float level)
        {
            ulong code = (ulong)Mathf.Clamp(Mathf.RoundToInt(level * 255f), 0, 255);
            int shift = zone * 8;
            return (packed & ~(0xFFUL << shift)) | (code << shift);
        }
    }
}
