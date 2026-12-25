using SS3D.Core.Behaviours;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// A slot that hangs on the jumpsuit, the belt and the two pockets: it takes nothing without one worn, and
    /// <see cref="DependentSlots"/> drops what it holds when the jumpsuit comes off (inventory-storage.md §3).
    /// </summary>
    public class JumpsuitStorageCondition : Actor, IStorageCondition
    {
        [SerializeField]
        private AttachedContainer _jumpsuitContainer;

        public bool CanRemove(AttachedContainer container, Item item)
        {
            return true;
        }

        public bool CanStore(AttachedContainer container, Item item)
        {
            return !_jumpsuitContainer.Empty;
        }
    }
}
