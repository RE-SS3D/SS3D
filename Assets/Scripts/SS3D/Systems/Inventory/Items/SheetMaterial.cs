using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Marks a sheet of material on its own prefab (/tg/ <c>/obj/item/stack/sheet</c>): what a stacking machine takes in. A new
    /// kind of sheet has this on its prefab, and no list anywhere names it (TECH_DEBT §1.33).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Item))]
    public sealed class SheetMaterial : MonoBehaviour
    {
    }
}
