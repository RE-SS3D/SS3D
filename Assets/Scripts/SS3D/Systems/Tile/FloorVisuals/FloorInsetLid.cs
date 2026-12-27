using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Tile.FloorVisuals
{
    /// <summary>
    /// Marks the lid over a device that sits in the floor (a vent, a scrubber). It is drawn after the device and before the
    /// floors, in depth only, so the floor behind it isn't drawn (<c>StationFloorInset.shader</c>). A placement ghost, the hover
    /// outline and icons leave it out: in another material it is a plate over the device.
    /// </summary>
    public sealed class FloorInsetLid : MonoBehaviour, IHiddenInIcons
    {
    }
}
