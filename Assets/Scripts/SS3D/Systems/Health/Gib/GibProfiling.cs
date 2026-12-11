using Unity.Profiling;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Profiler markers on the gib's work, read by the performance run in a player build (Testing/performance/README.md,
    /// Gibbing). A marker's time is summed over all its calls in a frame. Spatter runs inside Burst, so its time is
    /// part of Burst's too.
    /// </summary>
    public static class GibProfiling
    {
        public const string ServerGibName = "SS3D.Gib.ServerGib";
        public const string BurstName = "SS3D.Gib.Burst";
        public const string SpatterName = "SS3D.Gib.Spatter";
        public const string SplatsName = "SS3D.Gib.Splats";
        public const string ChunksName = "SS3D.Gib.Chunks";
        public const string RopesName = "SS3D.Gib.Ropes";
        public const string SootName = "SS3D.Soot.Draw";

        /// <summary>
        /// Server: <see cref="HumanGibbing.TryServerGib"/>, the body parts spawned and thrown, the pools poured; and the organs
        /// in the frames after (<see cref="GibOrgans"/>).
        /// </summary>
        public static readonly ProfilerMarker ServerGib = new(ProfilerCategory.Scripts, ServerGibName);

        /// <summary>Client: <see cref="GibRemains.Burst"/>, the body copied in blood and hidden, the drops and chunks thrown, the spatter.</summary>
        public static readonly ProfilerMarker Burst = new(ProfilerCategory.Scripts, BurstName);

        /// <summary>Client: <see cref="GibSpatter.Spray"/>, inside <see cref="Burst"/>.</summary>
        public static readonly ProfilerMarker Spatter = new(ProfilerCategory.Scripts, SpatterName);

        /// <summary>Client, each frame: <see cref="BloodSplats"/> brought up to date and drawn.</summary>
        public static readonly ProfilerMarker Splats = new(ProfilerCategory.Scripts, SplatsName);

        /// <summary>Client, each frame: the blood falling in a body's shape (<see cref="BloodFall"/>) and the chunks (<see cref="GibChunks"/>), moved and drawn.</summary>
        public static readonly ProfilerMarker Chunks = new(ProfilerCategory.Scripts, ChunksName);

        /// <summary>Client, each frame: every gut rope's tube, rebuilt while its links move.</summary>
        public static readonly ProfilerMarker Ropes = new(ProfilerCategory.Scripts, RopesName);

        /// <summary>Client, each frame: every body's soot and blood capsules (<see cref="CharacterSootView.Draw"/>).</summary>
        public static readonly ProfilerMarker Soot = new(ProfilerCategory.Scripts, SootName);
    }
}
