using Unity.Profiling;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Profiler markers splitting the server's floor liquid step (<see cref="FloorLiquidSubSystem.StepMarkerName"/>) into its
    /// stages, so a capture of matter_perf.py names what a tick spends (Testing/performance/README.md, Matter budget).
    /// </summary>
    internal static class FloorLiquidMarkers
    {
        public static readonly ProfilerMarker Balls = new(ProfilerCategory.Scripts, "SS3D.Liquid.Balls");
        public static readonly ProfilerMarker Recheck = new(ProfilerCategory.Scripts, "SS3D.Liquid.Recheck");
        public static readonly ProfilerMarker Age = new(ProfilerCategory.Scripts, "SS3D.Liquid.Age");
        public static readonly ProfilerMarker Grid = new(ProfilerCategory.Scripts, "SS3D.Liquid.Grid");
        public static readonly ProfilerMarker Wind = new(ProfilerCategory.Scripts, "SS3D.Liquid.Wind");
        public static readonly ProfilerMarker Job = new(ProfilerCategory.Scripts, "SS3D.Liquid.Job");
        public static readonly ProfilerMarker Edges = new(ProfilerCategory.Scripts, "SS3D.Liquid.Edges");
        public static readonly ProfilerMarker Touched = new(ProfilerCategory.Scripts, "SS3D.Liquid.Touched");
        public static readonly ProfilerMarker Surge = new(ProfilerCategory.Scripts, "SS3D.Liquid.Surge");
        public static readonly ProfilerMarker Hazards = new(ProfilerCategory.Scripts, "SS3D.Liquid.Hazards");
        public static readonly ProfilerMarker Changes = new(ProfilerCategory.Scripts, "SS3D.Liquid.Changes");
        public static readonly ProfilerMarker Send = new(ProfilerCategory.Scripts, "SS3D.Liquid.Send");
    }
}
