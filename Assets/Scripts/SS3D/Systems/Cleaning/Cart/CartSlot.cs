using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Assembly;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// One place on a cart (<see cref="JanitorialCart"/>, <see cref="Janicart"/>), beside the container that holds what is in it: it takes one kind of tool,
    /// which stands there in plain view, so a click takes it.
    /// </summary>
    [RequireComponent(typeof(AttachedContainer))]
    public sealed class CartSlot : MonoBehaviour, IOpenStorage, IStorageCondition
    {
        [SerializeField]
        [Tooltip("What goes here.")]
        private ObjectAssetReference _takes;

        [SerializeField]
        [Tooltip("What it looks like here, if not as it is: a sign hangs folded, a trash bag fills the bin and no more.")]
        private Mesh _shownAs;

        [SerializeField]
        [Tooltip("The shapes a trash bag has here as it fills, in the order of its own. Empty: the one above, however full.")]
        private Mesh[] _bagShapes;

        private Mesh _itsOwn;
        private AttachedContainer _container;

        public AttachedContainer Container => _container != null ? _container : _container = GetComponent<AttachedContainer>();

        /// <summary>The last thing put in it, or null.</summary>
        public Item Stored => Container.Items.LastOrDefault();

        /// <summary>It holds as many as it has room for.</summary>
        public bool IsFull => Container.ItemCount >= Container.Size.x * Container.Size.y;

        /// <summary>What goes here as the menu shows it: of its prefab, not of the item, which looks different here.</summary>
        public Sprite Picture => _takes != null ? AssemblyItemIconCache.GetOrCreate(_takes.name) : null;

        bool IOpenStorage.ItemsInReach => true;

        /// <summary>Whether <paramref name="item"/> is the kind of thing that goes here, room or not.</summary>
        public bool Takes(Item item) => item != null && _takes != null && item.Asset != null && item.Asset.Id == _takes.Id;

        private bool HasBagShapes => _bagShapes is { Length: > 0 };

        private void OnEnable() => Container.OnContentsChanged += HandleContentsChanged;

        private void OnDisable() => Container.OnContentsChanged -= HandleContentsChanged;

        private void HandleContentsChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType change)
        {
            if (_shownAs == null && !HasBagShapes)
            {
                return;
            }

            if (oldItem != null && !container.Items.Contains(oldItem))
            {
                Reshape(oldItem, false);
            }

            foreach (Item item in container.Items)
            {
                if (item != null)
                {
                    Reshape(item, true);
                }
            }
        }

        private void Reshape(Item item, bool here)
        {
            // A trash bag changes its own shape as it fills, on the cart too: there to one that fits the place.
            if (item.TryGetComponent(out TrashBag bag))
            {
                bag.ShowAs(!here ? null : HasBagShapes ? _bagShapes : new[] { _shownAs });
                return;
            }

            if (!item.TryGetComponent(out MeshFilter shown))
            {
                return;
            }

            if (here && shown.sharedMesh != _shownAs)
            {
                _itsOwn = shown.sharedMesh;
                shown.sharedMesh = _shownAs;
            }
            else if (!here && _itsOwn != null)
            {
                shown.sharedMesh = _itsOwn;
            }
        }

        bool IStorageCondition.CanStore(AttachedContainer container, Item item) => Takes(item);

        bool IStorageCondition.CanRemove(AttachedContainer container, Item item) => true;
    }
}
