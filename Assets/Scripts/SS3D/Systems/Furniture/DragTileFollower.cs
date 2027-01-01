using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server: registers a draggable tile object on the tile it is left on, so the tile it came from is free again (a
    /// cargo shuttle's deck, for the next crate) and a saved map keeps it where it was put. The object itself doesn't move. If
    /// that tile is taken, it stays registered where it was. Furniture with <see cref="FloorBolts"/> does this when
    /// secured instead.
    /// </summary>
    [RequireComponent(typeof(Draggable), typeof(PlacedTileObject))]
    public sealed class DragTileFollower : MonoBehaviour
    {
        private void OnEnable() => GetComponent<Draggable>().ServerCameToRest += Register;

        private void OnDisable() => GetComponent<Draggable>().ServerCameToRest -= Register;

        private void Register()
        {
            PlacedTileObject placed = GetComponent<PlacedTileObject>();
            TileMap map = TileMaps.MapUnder(placed);
            TileRelocation.TryRegister(map, placed, TileRelocation.CellAt(map, transform.position));
        }
    }
}
