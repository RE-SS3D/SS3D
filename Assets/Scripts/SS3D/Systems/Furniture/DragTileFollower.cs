using SS3D.Core;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server: registers a draggable tile object on the tile it is left on, so the tile it came from is free again (a
    /// cargo pad, for the next crate) and a saved map keeps it where it was put. The object itself doesn't move. If
    /// that tile is taken, it stays registered where it was. Furniture with <see cref="FloorBolts"/> does this when
    /// secured instead.
    /// </summary>
    [RequireComponent(typeof(Draggable), typeof(PlacedTileObject))]
    public sealed class DragTileFollower : MonoBehaviour
    {
        private void OnEnable() => GetComponent<Draggable>().ServerCameToRest += Register;

        private void OnDisable() => GetComponent<Draggable>().ServerCameToRest -= Register;

        private void Register() => TileRelocation.TryRegister(
            SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap,
            GetComponent<PlacedTileObject>(),
            TileRelocation.CellAt(transform.position));
    }
}
