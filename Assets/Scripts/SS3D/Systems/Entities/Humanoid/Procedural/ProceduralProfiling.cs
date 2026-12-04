using Unity.Profiling;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The procedural humanoid's Profiler markers, one per group of scripts, summed over all bodies each frame. The
    /// performance run reads them back (Testing/performance/README.md). They compile out of release players.
    /// </summary>
    public static class ProceduralProfiling
    {
        public const string PoseName = "SS3D.Procedural.Pose";
        public const string BridgeName = "SS3D.Procedural.Bridge";
        public const string HoldPosesName = "SS3D.Procedural.HoldPoses";
        public const string OverlaysName = "SS3D.Procedural.Overlays";

        /// <summary>The procedural animator posing a body (<see cref="ProceduralHumanoidAnimator"/>).</summary>
        public static readonly ProfilerMarker Pose = new(ProfilerCategory.Scripts, PoseName);

        /// <summary>The game's state turned into the animator's inputs, and the held item placed (<see cref="ProceduralGameBody"/>).</summary>
        public static readonly ProfilerMarker Bridge = new(ProfilerCategory.Scripts, BridgeName);

        /// <summary>Hands posed for what they hold (<see cref="HumanoidHoldPoses"/>), with or without the procedural body.</summary>
        public static readonly ProfilerMarker HoldPoses = new(ProfilerCategory.Scripts, HoldPosesName);

        /// <summary>What poses over the body: reach, drag hold, drop point, hand release and an item flying into the hand.</summary>
        public static readonly ProfilerMarker Overlays = new(ProfilerCategory.Scripts, OverlaysName);
    }
}
