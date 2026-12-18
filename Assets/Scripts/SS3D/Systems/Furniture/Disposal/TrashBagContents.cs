using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>/tg/ <c>storage/bag/trash</c>: a trash bag won't take the nuke disk, by hand or by gathering.</summary>
    public sealed class TrashBagContents : MonoBehaviour, IStorageCondition
    {
        public bool CanStore(AttachedContainer container, Item item) => item == null || !item.TryGetComponent(out NukeCard _);

        public bool CanRemove(AttachedContainer container, Item item) => true;
    }
}
