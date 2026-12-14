using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Marks a stackable item whose total carried weight stays equal to a single <see cref="Item.Weight"/>
    /// regardless of <see cref="Item.StackCount"/> (e.g. a cable coil weighs 0.3 at any length, decision 26).
    /// Plain MonoBehaviour: carries no network state and keeps <see cref="Item"/>'s class size unchanged.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Item))]
    public sealed class FixedStackWeight : MonoBehaviour
    {
    }
}
