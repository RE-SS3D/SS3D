using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Marks an item somebody's mind may still be in, on its own prefab: a brain, or a head with one in it. A recycler stops for
    /// it as for a body (/tg/ <c>living_detected</c>). A new kind of brain has this on its prefab, and no list anywhere names it
    /// (TECH_DEBT §1.33). It must not require the <see cref="Item"/>: a body's own head has that taken off, and Unity would
    /// keep it, a loose head falling out of everybody.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MayHoldMind : MonoBehaviour
    {
    }
}
