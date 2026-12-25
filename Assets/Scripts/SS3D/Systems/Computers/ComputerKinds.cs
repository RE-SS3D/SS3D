using System;

namespace SS3D.Systems.Computers
{
    /// <summary>The devices the app system runs on (pda.md §3), as /tg/'s <c>usage_flags</c>.</summary>
    [Flags]
    public enum ComputerKinds : byte
    {
        None = 0,
        Pda = 1 << 0,
        Computer = 1 << 1,
    }
}
