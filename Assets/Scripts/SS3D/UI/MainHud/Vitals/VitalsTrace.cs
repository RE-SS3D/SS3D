using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// The health icon's heartbeat traces and timings (UI bible <c>GpVitals.TRACE</c> and <c>BANDS</c>): a heartbeat, and a
    /// racing, ragged one for /tg/'s two worst bands, in a 56 × 24 box with the baseline 14 px down and the spike on the
    /// centre. Every trace runs left to right, so a stretch of it is cut by x.
    /// </summary>
    public static class VitalsTrace
    {
        public const float BoxWidth = 56f;
        public const float BoxHeight = 24f;
        public const float Baseline = 14f;

        /// <summary>The line's thickness, the same in every state, so the icon's middle never moves (owner, 2026-12-14).</summary>
        public const float Thickness = 4f;

        /// <summary>The lighter stretch that sweeps the trace: its peak's path, as a share of a period, is −28 to 84 px.</summary>
        public const float SweepFrom = -28f;
        public const float SweepTo = 84f;

        /// <summary>Half the sweep's width: it ramps from the tone to the light colour and back over this many px each side.</summary>
        public const float SweepHalfWidth = 16.8f;

        /// <summary>M0 14H15.5L18 11L20.5 14H24L25.5 16.5L28 4L30.5 22L32 14H35.5L38 10H41.5L44 14H56.</summary>
        public static readonly Vector2[] Sinus =
        {
            new(0f, 14f), new(15.5f, 14f), new(18f, 11f), new(20.5f, 14f), new(24f, 14f), new(25.5f, 16.5f), new(28f, 4f),
            new(30.5f, 22f), new(32f, 14f), new(35.5f, 14f), new(38f, 10f), new(41.5f, 10f), new(44f, 14f), new(56f, 14f),
        };

        /// <summary>M0 14H16.5L18.5 7L20.5 19L23 4L25 21L27 6L29 20L31.5 4L34 21L36 8L38 18L39.5 14H56.</summary>
        public static readonly Vector2[] Racing =
        {
            new(0f, 14f), new(16.5f, 14f), new(18.5f, 7f), new(20.5f, 19f), new(23f, 4f), new(25f, 21f), new(27f, 6f),
            new(29f, 20f), new(31.5f, 4f), new(34f, 21f), new(36f, 8f), new(38f, 18f), new(39.5f, 14f), new(56f, 14f),
        };

        /// <summary>The trace a living band draws: the racing one in the two worst, as /tg/'s beat races there.</summary>
        public static Vector2[] For(VitalsHealthBand band) => band is VitalsHealthBand.Bad or VitalsHealthBand.Worst ? Racing : Sinus;

        /// <summary>One run of the sweep along the trace, or of the pulse along crit's and death's bar, in seconds.</summary>
        public static float Period(VitalsHealthBand band) => band switch
        {
            VitalsHealthBand.Sore => 1.25f,
            VitalsHealthBand.Hurt => 1.1f,
            VitalsHealthBand.Bad => 0.9f,
            VitalsHealthBand.Worst => 0.8f,
            VitalsHealthBand.Crit => 1.2f,
            VitalsHealthBand.Dead => 4f,
            _ => 1.4f,
        };

        /// <summary>Where the sweep's peak is, in the box's x, at <paramref name="phase"/> (0–1) of its period.</summary>
        public static float SweepPeak(float phase) => Mathf.Lerp(SweepFrom, SweepTo, Mathf.Clamp01(phase));

        /// <summary>How far toward the light colour the sweep lifts the trace at <paramref name="x"/>, 0–1.</summary>
        public static float SweepLight(float x, float peak) => Mathf.Clamp01(1f - (Mathf.Abs(x - peak) / SweepHalfWidth));

        /// <summary>The trace's y at <paramref name="x"/>, clamped to its ends.</summary>
        public static float YAt(IReadOnlyList<Vector2> points, float x)
        {
            if (x <= points[0].x)
            {
                return points[0].y;
            }

            for (int i = 1; i < points.Count; i++)
            {
                if (x <= points[i].x)
                {
                    Vector2 a = points[i - 1];
                    Vector2 b = points[i];
                    float span = b.x - a.x;
                    return span <= 0f ? b.y : Mathf.Lerp(a.y, b.y, (x - a.x) / span);
                }
            }

            return points[points.Count - 1].y;
        }

        /// <summary>
        /// The stretch of the trace between <paramref name="from"/> and <paramref name="to"/> (box x), its ends cut on the
        /// trace, into <paramref name="stretch"/>. Empty when the two miss the box.
        /// </summary>
        public static void Slice(IReadOnlyList<Vector2> points, float from, float to, List<Vector2> stretch)
        {
            stretch.Clear();
            float start = Mathf.Max(from, points[0].x);
            float end = Mathf.Min(to, points[points.Count - 1].x);
            if (end <= start)
            {
                return;
            }

            stretch.Add(new Vector2(start, YAt(points, start)));
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i].x > start && points[i].x < end)
                {
                    stretch.Add(points[i]);
                }
            }

            stretch.Add(new Vector2(end, YAt(points, end)));
        }

        /// <summary>
        /// Where crit's and death's pulse starts along a bar <paramref name="barWidth"/> wide at <paramref name="phase"/> of
        /// its period: it enters from the left and leaves at the right, as the bible's run does.
        /// </summary>
        public static float PulseStart(float phase, float barWidth, float pulseWidth)
        {
            float p = Mathf.Clamp01(phase);
            return (p * barWidth) - ((1f - p) * pulseWidth);
        }
    }
}
