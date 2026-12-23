#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Audio;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Eases and draws the floor liquid (<see cref="FloorLiquidView"/>) once a frame, stirs it round wading bodies
    /// (<see cref="FloorLiquidStir"/>) and plays its splashes (<see cref="FloorLiquidAudio"/>). Made by the first liquid the
    /// server sends, kept across scenes, and frees the view's native memory when play ends. Nothing in a scene holds it.
    /// </summary>
    [ProcessScoped("per-frame driver; the liquid state it ticks has its own resets")]
    [AddComponentMenu("")]
    public sealed class FloorLiquidRunner : MonoBehaviour
    {
        /// <summary>The marker on a frame's easing and drawing, read by the performance run (Testing/performance/).</summary>
        internal const string FrameMarkerName = "SS3D.Liquid.Frame";

        /// <summary>A hovering pool's shadow and underside, and its drops (liquids-zero-g.md), inside the frame's marker.</summary>
        internal const string FloatMarkerName = "FloorLiquidFloat.Draw";

        private static readonly ProfilerMarker FrameMarker = new(ProfilerCategory.Scripts, FrameMarkerName);
        private static readonly ProfilerMarker StirMarker = new("FloorLiquidStir.Tick");
        private static readonly ProfilerMarker AudioMarker = new("FloorLiquidAudio.Tick");
        private static readonly ProfilerMarker MarksMarker = new("FloorMarkView.Draw");
        private static readonly ProfilerMarker FloatMarker = new(FloatMarkerName);

        private static FloorLiquidRunner Running;

        private readonly FloorLiquidFloat _float = new();

        internal static void Ensure()
        {
            if (Running != null || !UnityEngine.Application.isPlaying)
            {
                return;
            }

            GameObject runner = new(nameof(FloorLiquidRunner)) { hideFlags = HideFlags.HideInHierarchy };
            SessionScope.KeepAcrossScenes(runner, typeof(FloorLiquidRunner));
            Running = runner.AddComponent<FloorLiquidRunner>();
            FootstepAudio.Underfoot = FloorLiquidAudio.StepIn;
        }

        private void Update()
        {
            using ProfilerMarker.AutoScope scope = FrameMarker.Auto();
            FloorLiquidView.Tick(Time.deltaTime);
            using (StirMarker.Auto())
            {
                FloorLiquidStir.Tick(Time.deltaTime);
            }

            using (AudioMarker.Auto())
            {
                FloorLiquidAudio.Tick();
            }

            _float.Tick(Time.deltaTime);
            using (FloatMarker.Auto())
            {
                _float.Draw();
            }

            FloorLiquidView.Draw(_float.Lift > 0f ? FloorLiquidFloat.Headroom : 0f);
            using (MarksMarker.Auto())
            {
                FloorMarkView.Draw();
            }
        }

        private void OnDestroy()
        {
            if (Running == this)
            {
                Running = null;
            }

            _float.Dispose();
            FloorLiquidView.Dispose();
            FloorMarkView.Dispose();
            FloorLiquidAudio.Clear();
            FloorLiquidWaves.Dispose();
            FootstepAudio.Underfoot = null;
        }
    }
}
