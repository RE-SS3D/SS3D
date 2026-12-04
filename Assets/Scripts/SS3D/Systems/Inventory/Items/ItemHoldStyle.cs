using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Optional on an item: which of Eiko's hold guide poses a hand uses for it. New items set this rather than
    /// joining the table in <see cref="HoldStyles"/>; items without it get the table's hold, else one by size.
    /// </summary>
    public sealed class ItemHoldStyle : MonoBehaviour
    {
        [Tooltip("How a hand holds this item. Auto: by the hold table, else by size.")]
        [SerializeField] private HoldStyle _style = HoldStyle.Auto;

        public HoldStyle Style => _style;

        /// <summary>
        /// Changes the hold at runtime, on every peer: a sheet of paper takes the Pinch while flat and lets its size
        /// pick once crumpled or folded. Presentation only; the hand notices the change.
        /// </summary>
        public void SetStyle(HoldStyle style) => _style = style;
    }
}
