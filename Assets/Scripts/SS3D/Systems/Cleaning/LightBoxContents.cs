using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>/tg/ <c>storage/box/lights</c>: a box of lights takes light bulbs and tubes, whole or broken, and nothing else.</summary>
    public sealed class LightBoxContents : MonoBehaviour, IStorageCondition
    {
        public bool CanStore(AttachedContainer container, Item item) => item == null || item.TryGetComponent(out LightBulbItem _);

        public bool CanRemove(AttachedContainer container, Item item) => true;
    }
}
