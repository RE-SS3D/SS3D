using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Marks a wearable item that is physically part of another garment (such as a hardsuit's
    /// integrated helmet). It cannot be removed from its slot directly — by the wearer or by
    /// someone stripping them — cannot be dropped into the world, and cannot be spawned on its own.
    /// The owning garment deploys and retracts it on the server.
    /// </summary>
    public sealed class SuitBoundItem : MonoBehaviour
    {
        /// <summary>True when <paramref name="item"/> is bound to an owning garment.</summary>
        public static bool IsBound(Item item) => item != null && item.TryGetComponent(out SuitBoundItem _);
    }
}
