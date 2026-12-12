using System;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>How dangerous a pulse reads to a geiger counter (/tg/ <c>PERCEIVED_RADIATION_DANGER_*</c>).</summary>
    public enum RadiationDanger : byte
    {
        None = 0,
        Low = 1,
        Medium = 2,
        High = 3,
        Extreme = 4,
    }

    /// <summary>
    /// /tg/'s radiation pulse (<c>__HELPERS/radiation.dm</c>, <c>subsystem/radiation.dm</c> <c>pulse</c>): a source
    /// reaches every tile within its range, the line to each target multiplies the insulation of every tile on it
    /// past the source, and the pulse only lands where that product stays above its threshold. Past the threshold a
    /// target is hit by chance, weaker with distance and with what the line went through.
    /// </summary>
    public static class RadiationPulse
    {
        /// <summary>/tg/ <c>EXTREME_RADIATION_CHANCE</c> (percent).</summary>
        public const float ExtremeChancePercent = 30f;

        /// <summary>/tg/ <c>MEDIUM_RADIATION_THRESHOLD_RANGE</c>.</summary>
        public const float MediumThresholdRange = 0.5f;

        /// <summary>
        /// Insulation along the line from <paramref name="source"/> to <paramref name="target"/>, the source's own tile
        /// left out and the target's counted (/tg/ <c>get_line(source, target) - get_turf(source)</c>). Stops multiplying
        /// once it falls to <paramref name="threshold"/>, as /tg/ does.
        /// </summary>
        public static float LineInsulation(Vector2Int source, Vector2Int target, Func<Vector2Int, float> insulationAt,
            float threshold)
        {
            float insulation = 1f;
            if (source == target)
                return insulation;

            int dx = Mathf.Abs(target.x - source.x);
            int dy = -Mathf.Abs(target.y - source.y);
            int sx = source.x < target.x ? 1 : -1;
            int sy = source.y < target.y ? 1 : -1;
            int error = dx + dy;
            int x = source.x;
            int y = source.y;
            while (x != target.x || y != target.y)
            {
                int doubled = 2 * error;
                if (doubled >= dy)
                {
                    error += dy;
                    x += sx;
                }

                if (doubled <= dx)
                {
                    error += dx;
                    y += sy;
                }

                insulation *= insulationAt(new Vector2Int(x, y));
                if (insulation <= threshold)
                    break;
            }

            return insulation;
        }

        /// <summary>
        /// /tg/'s perceived chance (0–1) that a pulse with <paramref name="chancePercent"/> and
        /// <paramref name="maxRange"/> irradiates a target <paramref name="distance"/> tiles away: the pulse's own
        /// chance at half its range, falling with the square of distance and with the insulation it lost.
        /// </summary>
        public static float PerceivedChance(float chancePercent, int maxRange, float distance, float insulation, float threshold)
        {
            if (insulation <= threshold)
                return 0f;

            if (chancePercent >= 100f)
                return 1f;

            float intensity = -Mathf.Log(1f - chancePercent / 100f) * Square(1f + maxRange / 2f);
            float perceived = intensity / Square(1f + distance);
            perceived *= (insulation - threshold) / (1f - threshold);
            return 1f - Mathf.Exp(-perceived);
        }

        /// <summary>
        /// /tg/ <c>get_perceived_radiation_danger</c>, verbatim: below the threshold, a line that lost more than half of it
        /// reads Medium and one that lost less reads Low.
        /// </summary>
        public static RadiationDanger PerceivedDanger(float chancePercent, float insulation, float threshold)
        {
            if (insulation > threshold)
                return chancePercent >= ExtremeChancePercent ? RadiationDanger.Extreme : RadiationDanger.High;

            return threshold > 0f && insulation / threshold <= MediumThresholdRange
                ? RadiationDanger.Medium
                : RadiationDanger.Low;
        }

        private static float Square(float value) => value * value;
    }
}
