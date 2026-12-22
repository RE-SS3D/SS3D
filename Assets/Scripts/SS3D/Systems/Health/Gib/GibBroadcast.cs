using FishNet.Broadcast;
using FishNet.Object;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server → every client that sees the body: it was gibbed, so burst it there (<see cref="GibRemains"/>). The organs,
    /// limbs and what it carried are networked items the server throws; this carries only what the look needs.
    /// </summary>
    public struct GibBroadcast : IBroadcast
    {
        /// <summary>The body, to hide at once; null where it is already gone.</summary>
        public NetworkObject Body;

        /// <summary>The middle of the body and how far it reached to each side, in metres.</summary>
        public Vector3 Centre;
        public Vector3 Extents;

        /// <summary>Makes the burst the same on every machine.</summary>
        public int Seed;

        /// <summary>How big the body was next to a person's, 0 to 1: a rat's burst is a few drops and chunks. 0 reads as 1.</summary>
        public float Share;
    }
}
