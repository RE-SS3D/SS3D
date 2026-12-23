using FishNet.Connection;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    internal static class MachineInterfaceOperatorResolver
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

        /// <summary>
        /// The viewer, if they can still work <paramref name="machine"/>: their selected hand usable and in reach of it, and
        /// they aren't inside anything. A panel keeps its viewers, so check it on each press and drop whoever fails.
        /// </summary>
        public static bool TryResolveOperator(NetworkConnection conn, GameObject machine, out HumanInventory inventory)
        {
            if (!TryResolveInventory(conn, out inventory) || inventory.Hands == null || inventory.Hands.SelectedHand == null)
            {
                return false;
            }

            Hand hand = inventory.Hands.SelectedHand;
            return hand.CanUseHand && hand.CanInteract(machine) && !StowRegistry.IsStowed(inventory.gameObject);
        }
    }
}
