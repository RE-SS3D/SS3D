namespace SS3D.Systems.Assembly
{
    /// <summary>Named nodes in the assembly recipe graph.</summary>
    public static class AssemblyNodes
    {
        // Machine frame stages (stored on FrameAssembly).
        public const string FrameEmpty = "FrameEmpty";
        public const string FrameWired = "FrameWired";
        public const string FrameBoarded = "FrameBoarded";

        // Finished machine teardown host (MachineTeardown).
        public const string MachineFinished = "MachineFinished";

        // Item hosts (node matches the item's own catalog name).
        public const string SteelRod = AssemblyNames.SteelRod;
        public const string WiredRod = AssemblyNames.WiredRod;
    }
}
