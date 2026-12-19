using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Marks the floor of a tile whose object is not itself a floor: an airlock's two floor halves, a glass panel's floor
    /// quad. Meson vision shows these and nothing else of the object, since /tg/ shows the floor turf under a door or a
    /// window, never the door or the window (<c>fov.md</c> §6a). Added by the airlock and window recipes; every renderer
    /// under it counts.
    /// </summary>
    public sealed class MesonFloorPart : MonoBehaviour
    {
    }
}
