using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// The item's own scale, from its prefab. Hands sit under the character's armature, which the height morph scales by
    /// 0.88-1.12. Attaching keeps the item's local scale (so held and worn gear scales with the body) and detaching keeps
    /// its world scale, so without a reset every pickup and drop multiplied the item by the holder's height.
    /// <see cref="Item"/> records it as it wakes and forwards <see cref="Item.ApplyRestScale"/> here.
    /// </summary>
    public sealed class ItemRestScale
    {
        private Vector3 _scale = Vector3.one;

        public void Record(Transform item) => _scale = item.localScale;

        /// <summary>For an item sized as it plays: the scale that is its own from now on.</summary>
        public void Set(Vector3 scale) => _scale = scale;

        /// <summary>Sets the local scale so the item's world scale is its own again, whatever its parent's scale.</summary>
        public void Apply(Transform item)
        {
            Transform parent = item.parent;
            if (parent == null)
            {
                item.localScale = _scale;
                return;
            }

            Vector3 parentScale = parent.lossyScale;
            item.localScale = new Vector3(
                SafeDivide(_scale.x, parentScale.x),
                SafeDivide(_scale.y, parentScale.y),
                SafeDivide(_scale.z, parentScale.z));
        }

        /// <summary>
        /// Applies it to an item that lies loose, which may still be growing back after falling out of a packed locker. On
        /// the server a loose item hangs from the map, so having a parent doesn't mean something holds it.
        /// </summary>
        public void ApplyIfLoose(Transform item)
        {
            if (item.parent == null || item.TryGetComponent(out PlacedItemObject _))
            {
                Apply(item);
            }
        }

        private static float SafeDivide(float value, float divisor) =>
            Mathf.Approximately(divisor, 0f) ? value : value / divisor;
    }
}
