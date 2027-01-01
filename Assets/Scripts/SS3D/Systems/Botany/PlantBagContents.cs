using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>A plant bag's container takes what comes off a plant, by hand or by gathering, and nothing else.</summary>
    public sealed class PlantBagContents : MonoBehaviour, IStorageCondition
    {
        public bool CanStore(AttachedContainer container, Item item) => item == null || PlantBag.IsFromPlant(item);

        public bool CanRemove(AttachedContainer container, Item item) => true;
    }
}
