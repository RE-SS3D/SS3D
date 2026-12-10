using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Server: pulls a dragged item along every physics step (<see cref="ItemDrag.Pull"/>). Added to an item the first time
    /// it is dragged, and on only while it is: a station holds hundreds of loose items, and a FixedUpdate on every one of
    /// them cost more than the drags.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class ItemDragPull : MonoBehaviour
    {
        private Item _item;
        private ItemDrag _drag;
        private Rigidbody _rigidbody;

        public static void Begin(Item item, ItemDrag drag, Rigidbody rigidbody)
        {
            if (!item.TryGetComponent(out ItemDragPull pull))
            {
                pull = item.gameObject.AddComponent<ItemDragPull>();
            }

            pull._item = item;
            pull._drag = drag;
            pull._rigidbody = rigidbody;
            pull.enabled = true;
        }

        private void FixedUpdate()
        {
            if (_drag == null || !_drag.InProgress)
            {
                enabled = false;
                return;
            }

            _drag.Pull(_item, _rigidbody);
        }
    }
}
