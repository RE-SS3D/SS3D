using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The measurements behind mppm:server-walking (Documents/architecture/2026-12_body-network-state.md Phase 4, P4.0): how
    /// far the owner's walk strays from the server's, and how far the server's copy of a body moved in a short window, the
    /// most an honest walker can. Pure, so EditMode tests them (<c>ServerWalkingCheckTests</c>).
    /// </summary>
    public static class ServerWalkingCheck
    {
        /// <summary>The window <see cref="FurthestIn"/> looks over for a root the server wouldn't reach (seconds).</summary>
        public const float JumpWindowSeconds = 0.2f;

        /// <summary>How much faster than a run the server's copy may look over <see cref="JumpWindowSeconds"/>: render smoothing.</summary>
        public const float SpeedSlack = 1.25f;

        /// <summary>Slack on top of <see cref="SpeedSlack"/> for a tick's rounding (metres).</summary>
        public const float JumpSlackMetres = 0.05f;

        /// <summary>A root position at a time on one peer.</summary>
        public struct Sample
        {
            public float Time;
            public Vector3 Position;

            public Sample(float time, Vector3 position)
            {
                Time = time;
                Position = position;
            }
        }

        /// <summary>
        /// The most an honest body running at <paramref name="runSpeed"/> can move in <see cref="JumpWindowSeconds"/>, with
        /// slack (metres).
        /// </summary>
        public static float HonestReach(float runSpeed) => runSpeed * JumpWindowSeconds * SpeedSlack + JumpSlackMetres;

        /// <summary>
        /// How far the two walks stray from each other's route, whatever their clocks: the furthest any sample of either is,
        /// on the floor, from the polyline through the other (metres). Infinity when either is empty.
        /// </summary>
        public static float WorstPathGap(IReadOnlyList<Sample> one, IReadOnlyList<Sample> other)
        {
            if (one.Count == 0 || other.Count == 0)
            {
                return float.PositiveInfinity;
            }

            return Mathf.Max(GapFrom(one, other), GapFrom(other, one));
        }

        private static float GapFrom(IReadOnlyList<Sample> samples, IReadOnlyList<Sample> path)
        {
            float worst = 0f;
            foreach (Sample sample in samples)
            {
                worst = Mathf.Max(worst, GapToPath(Flat(sample.Position), path));
            }

            return worst;
        }

        /// <summary>
        /// The furthest the root moved on the floor between two samples at most <paramref name="seconds"/> apart (metres).
        /// Samples must be in time order.
        /// </summary>
        public static float FurthestIn(IReadOnlyList<Sample> samples, float seconds)
        {
            float furthest = 0f;
            for (int i = 0; i < samples.Count; i++)
            {
                Vector3 from = Flat(samples[i].Position);
                for (int j = i + 1; j < samples.Count && samples[j].Time - samples[i].Time <= seconds; j++)
                {
                    furthest = Mathf.Max(furthest, Vector3.Distance(from, Flat(samples[j].Position)));
                }
            }

            return furthest;
        }

        private static float GapToPath(Vector3 point, IReadOnlyList<Sample> path)
        {
            if (path.Count == 1)
            {
                return Vector3.Distance(point, Flat(path[0].Position));
            }

            float gap = float.PositiveInfinity;
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 a = Flat(path[i - 1].Position);
                Vector3 b = Flat(path[i].Position);
                Vector3 ab = b - a;
                float t = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
                gap = Mathf.Min(gap, Vector3.Distance(point, a + ab * t));
            }

            return gap;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
