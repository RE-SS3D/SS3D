using System;
using FishNet.Broadcast;

namespace SS3D.Systems.PlayerControl.Messages
{
    /// <summary>
    /// Client → server, when <see cref="HeapTripwire"/> trips (stage 1) and a minute later (stage 2): what the leaking
    /// client holds (<see cref="HeapCensus"/>). Stage 1 carries the largest entries, stage 2 the ones that grew since.
    /// </summary>
    [Serializable]
    public struct ClientHeapReport : IBroadcast
    {
        public int Stage;
        public string Reason;
        public float HeapMb;

        /// <summary>What the managed heap has reserved from the OS, which a collection does not give back.</summary>
        public float MonoReservedMb;

        /// <summary>Unity's native allocations: a leak of meshes, textures or render targets shows here.</summary>
        public float NativeMb;

        public float Fps;
        public string Context;
        public double CensusMs;
        public int ObjectsVisited;
        public bool Truncated;
        public string Top;
        public string Growth;
    }
}
