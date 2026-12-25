using FishNet.Connection;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>Server: who is at a panel, and whether they can work it now. One rule for every panel (TECH_DEBT §1.39).</summary>
    public static class MachineInterfaceOperatorResolver
    {
        public static bool TryResolveInventory(NetworkConnection conn, out HumanInventory inventory)
        {
            inventory = null;
            if (conn == null || !conn.IsValid || conn.FirstObject == null)
            {
                return false;
            }

            Entity entity = conn.FirstObject.GetComponent<Entity>();
            inventory = entity != null
                ? entity.GetComponent<HumanInventory>()
                : conn.FirstObject.GetComponent<HumanInventory>();

            return inventory != null;
        }

        /// <summary>The viewer's own body and its selected hand, if it can act now: usable, and not stunned or staggered.</summary>
        public static bool TryResolveHand(NetworkConnection conn, out HumanInventory inventory, out Hand hand)
        {
            hand = TryResolveInventory(conn, out inventory) && inventory.Hands != null ? inventory.Hands.SelectedHand : null;
            return hand != null && hand.CanActNow();
        }

        /// <summary>
        /// The viewer, if they can still work <paramref name="machine"/>: their selected hand can act and is in reach of it, and
        /// they aren't inside anything. A panel keeps its viewers, so check it on each press and drop whoever fails.
        /// </summary>
        public static bool TryResolveOperator(NetworkConnection conn, GameObject machine, out HumanInventory inventory)
        {
            return TryResolveHand(conn, out inventory, out Hand hand) && CanReach(inventory, hand, machine);
        }

        /// <summary>Whether <paramref name="hand"/> reaches <paramref name="machine"/> from outside anything its body could be in.</summary>
        public static bool CanReach(HumanInventory inventory, Hand hand, GameObject machine) =>
            hand.CanInteract(machine) && !StowRegistry.IsStowed(inventory.gameObject);
    }
}
