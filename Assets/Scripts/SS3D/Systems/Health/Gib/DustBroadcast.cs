using FishNet.Broadcast;
using FishNet.Object;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server → every client that sees the body: it was dusted, so it turns to ash there (<see cref="DustAway"/>). Sent before
    /// what the person wore is destroyed, so their clothes go with them.
    /// </summary>
    public struct DustBroadcast : IBroadcast
    {
        /// <summary>The person, to hide at once.</summary>
        public NetworkObject Body;

        /// <summary>What is left standing in them (<see cref="HumanSkeleton"/>); null where it isn't spawned yet.</summary>
        public NetworkObject Skeleton;

        /// <summary>Makes them crumble the same way on every machine.</summary>
        public int Seed;
    }
}
