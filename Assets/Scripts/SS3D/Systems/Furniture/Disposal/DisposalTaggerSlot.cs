using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// The hook on a disposal unit's side (<see cref="DisposalTaggerMount"/>): it holds a destination tagger and nothing
    /// else, in plain view, so a hand takes it straight off.
    /// </summary>
    public sealed class DisposalTaggerSlot : MonoBehaviour, IOpenStorage, IStorageCondition
    {
        bool IOpenStorage.ItemsInReach => true;

        public bool CanStore(AttachedContainer container, Item item) => item != null && item.TryGetComponent(out DestinationTagger _);

        public bool CanRemove(AttachedContainer container, Item item) => true;
    }
}
