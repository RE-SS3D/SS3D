using System.Linq;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>Going into hyperspace or out of it throws everyone aboard who isn't in a seat off their feet, as in SS14.</summary>
    public static class HyperspaceJolt
    {
        /// <summary>SS14's <c>shuttle.hyperspace_knockdown_time</c>.</summary>
        public const float KnockdownSeconds = 5f;

        /// <summary>Server: throws them toward <paramref name="toward"/>, a direction in the world.</summary>
        public static void ServerApply(ShuttleGrid grid, Vector3 toward)
        {
            if (PeerGuard.RefuseOnClient(typeof(HyperspaceJolt))) return;
            foreach (GridRider rider in grid.Passengers.OfType<GridRider>().ToList())
            {
                bool seated = rider.TryGetComponent(out HumanoidBodyStateMachine body) && body.Snapshot.IsSeated;
                Ragdoll ragdoll = rider.GetComponentInChildren<Ragdoll>();
                if (!seated && ragdoll != null)
                {
                    ragdoll.ServerKnockdownAtLeast(KnockdownSeconds, rider.transform.position - toward);
                }
            }
        }
    }
}
