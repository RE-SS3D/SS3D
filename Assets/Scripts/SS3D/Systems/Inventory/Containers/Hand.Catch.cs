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

        /// <summary>
        /// Server: <paramref name="item"/> goes into this hand from where it flies. What they hold of it now: the item, or the stack in
        /// the other hand that it joined; null when the hand won't take it.
        /// </summary>
        internal Item ServerCatch(Item item)
        {
            if (this.RefuseOnClient()) return null;
            Vector3 at = item.transform.position;
            NetworkObject thing = item.NetworkObject;
            Hand gathering = HandsController != null ? HandsController.GatheringHand(item) : null;
            Item stack = gathering != null ? gathering.ItemInHand : null;
            Pickup(item);
            // A stack that joined the one in the other hand is gone.
            Item caught = ItemInHand == item ? item : thing == null || !thing.IsSpawned ? stack : null;
            if (caught != null)
            {
                RpcShowCatch(at);
            }

            return caught;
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
