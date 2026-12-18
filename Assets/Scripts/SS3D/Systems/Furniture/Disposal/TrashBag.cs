using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>A bag that empties into a disposal unit when used on it, and stays in the hand (cleaning.md §5).</summary>
    public sealed class TrashBag : MonoBehaviour
    {
        [SerializeField] private AttachedContainer _contents;

        public AttachedContainer Contents => _contents != null ? _contents : _contents = GetComponentInChildren<AttachedContainer>();
    }
}
