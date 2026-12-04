using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Small math the procedural body's layers share.</summary>
    internal static class ProceduralMath
    {
        /// <summary>0 at <paramref name="from"/> and below, 1 at <paramref name="to"/> and above, eased between.</summary>
        public static float SmoothStep(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / Mathf.Max(1e-5f, to - from));
            return t * t * (3f - (2f * t));
        }

        /// <summary>How high a foot's stride step is in its swing, 0 to 1; 0 for a planted foot or a correction step.</summary>
        public static float SwingArc(FootState foot)
        {
            return foot.IsSwinging && foot.IsGaitStep ? Mathf.Sin(foot.SwingProgress * Mathf.PI) : 0f;
        }
    }
}
