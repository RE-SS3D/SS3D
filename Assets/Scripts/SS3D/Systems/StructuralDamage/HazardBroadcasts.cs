using FishNet.Broadcast;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>Server → every client: a rock flies in from space (<see cref="HazardSubSystem"/>).</summary>
    public struct MeteorBroadcast : IBroadcast
    {
        /// <summary>Where it comes from and what it hits, in the world.</summary>
        public Vector3 From;
        public Vector3 To;
        public float Seconds;
        public float Size;
    }

    /// <summary>Server → every client: something electrical spits sparks and smoke.</summary>
    public struct SparksBroadcast : IBroadcast
    {
        public Vector3 Position;
    }
}
