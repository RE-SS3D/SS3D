using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Eases and draws the floor liquid (<see cref="FloorLiquidView"/>) once a frame, stirs it round wading bodies
    /// (<see cref="FloorLiquidStir"/>). Made by the first liquid the server sends, kept across scenes, and frees the view's
    /// native memory when play ends. Nothing in a scene holds it.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class FloorLiquidRunner : MonoBehaviour
    {
        /// <summary>The marker on a frame's easing and drawing, read by the performance run (Testing/performance/).</summary>
        internal const string FrameMarkerName = "SS3D.Liquid.Frame";

        private static readonly ProfilerMarker FrameMarker = new(ProfilerCategory.Scripts, FrameMarkerName);

        private static FloorLiquidRunner Running;

        internal static void Ensure()
        {
            if (Running != null || !UnityEngine.Application.isPlaying)
            {
                return;
            }

            GameObject runner = new(nameof(FloorLiquidRunner)) { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(runner);
            Running = runner.AddComponent<FloorLiquidRunner>();
        }

        private void Update()
        {
            using ProfilerMarker.AutoScope scope = FrameMarker.Auto();
            FloorLiquidView.Tick(Time.deltaTime);
            FloorLiquidStir.Tick(Time.deltaTime);
            FloorLiquidView.Draw();
            FloorMarkView.Draw();
        }

        private void OnDestroy()
        {
            if (Running == this)
            {
                Running = null;
            }

            FloorLiquidView.Dispose();
            FloorMarkView.Dispose();
        }
    }
}
