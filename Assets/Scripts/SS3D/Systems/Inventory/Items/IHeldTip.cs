using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>An item used on a body with its tip (an injector's needle): the holder's hand points it at the spot and stops short by its length.</summary>
    public interface IHeldTip
    {
        /// <summary>The tip in the item's own space.</summary>
        Vector3 TipLocal { get; }
    }
}
