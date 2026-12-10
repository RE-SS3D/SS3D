using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>What an item weighs with everything stored in it: what a body carries, and what a throw sends.</summary>
    public static class ItemWeight
    {
        /// <summary>The item's own weight (times its stack) plus the contents of its own containers.</summary>
        public static float WithContents(Item item)
        {
            if (item == null)
            {
                return 0f;
            }

            float total = item.Weight * Mathf.Max(1, item.StackCount);
            foreach (AttachedContainer container in item.GetComponentsInChildren<AttachedContainer>())
            {
                // Stored items are parented under their container, so the search also finds theirs. Each of
                // those is already counted in its own container's weight.
                if (container.GetComponentInParent<Item>(true) == item)
                {
                    total += container.Weight;
                }
            }

            return total;
        }
    }
}
