using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// The slow turning of still air, which curls smoke: two sizes of eddies made of sines. No air gathers or thins anywhere in it
    /// (it has no divergence), so smoke folds and never clumps.
    /// </summary>
    internal static class SmokeAir
    {
        // Radians a metre: eddies of about 0.8 m and 0.35 m.
        private const float Wide = 7.5f;
        private const float Narrow = 17f;

        /// <summary>The air's way at <paramref name="at"/>, at most about 1 long.</summary>
        public static Vector3 Eddy(Vector3 at, float time) =>
            (Turn(at * Wide, time * 0.55f) * 0.42f) + (Turn((at * Narrow) + new Vector3(3.1f, 7.7f, 1.9f), time * -0.9f) * 0.2f);

        // The Arnold-Beltrami-Childress flow.
        private static Vector3 Turn(Vector3 p, float time) => new(
            Mathf.Sin(p.z + time) + (0.8f * Mathf.Cos(p.y - time)),
            (0.9f * Mathf.Sin(p.x + time)) + Mathf.Cos(p.z - (time * 0.7f)),
            (0.8f * Mathf.Sin(p.y + (time * 0.6f))) + (0.9f * Mathf.Cos(p.x - time)));
    }
}
