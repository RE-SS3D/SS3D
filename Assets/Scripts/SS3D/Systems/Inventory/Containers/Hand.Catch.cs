using FishNet.Object;
using SS3D.Core.Behaviours;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>The hand snatching a thrown item out of the air (<see cref="ThrownCatch"/>).</summary>
    public partial class Hand
    {
        /// <summary>The arm is out to the item this soon, seconds: it is already there.</summary>
        private const float CatchSeconds = 0.1f;

        /// <summary>Server: <paramref name="item"/> goes into this hand from where it flies. False when the hand won't take it.</summary>
        internal bool ServerCatch(Item item)
        {
            if (this.RefuseOnClient()) return false;
            Vector3 at = item.transform.position;
            NetworkObject thing = item.NetworkObject;
            Pickup(item);
            // A stack may have joined the one in the other hand instead, and is gone.
            if (ItemInHand != item && thing != null && thing.IsSpawned)
            {
                return false;
            }

            RpcShowCatch(at);
            return true;
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcShowCatch(Vector3 at)
        {
            Component body = HandsController != null ? HandsController : this;
            HumanoidReachIk reach = body.GetComponentInParent<HumanoidReachIk>();
            if (reach != null)
            {
                reach.Reach(at, Side == HandSide.Right, CatchSeconds);
            }

            // As in /tg/, so the next click uses what was caught instead of throwing it back.
            CombatInteractionNetwork combat = body.GetComponentInParent<CombatInteractionNetwork>();
            if (IsOwner && combat != null)
            {
                combat.SetThrowMode(false);
            }
        }
    }
}
