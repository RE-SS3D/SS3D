using UnityEngine;

namespace SS3D.Systems.Inventory.Items.Generic
{
    /// <summary>
    /// Marks eyewear that gives meson vision while worn in the Glasses slot (<c>fov.md</c> §6a). It has no switch and no
    /// state: like /tg/'s optical meson scanner, it is on whenever worn (owner, 2026-12-19). The vision system reads it
    /// from the local body's Glasses slot.
    /// </summary>
    public sealed class MesonGoggles : MonoBehaviour
    {
    }
}
