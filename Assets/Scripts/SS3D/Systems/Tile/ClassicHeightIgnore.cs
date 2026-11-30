using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Marks a child whose meshes follow <see cref="ClassicWallHeight"/> by their own means (wall panelling scales its
    /// holder), so the wall's squash leaves them alone.
    /// </summary>
    public sealed class ClassicHeightIgnore : MonoBehaviour
    {
    }
}
