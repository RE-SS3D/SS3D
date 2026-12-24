using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// What may share a tile across the two furniture layers, and how high the upper piece stands. A tabletop machine
    /// (<see cref="TileObjectSo.tabletop"/>: microwave, blender, cell charger, booze dispenser) stands on a table
    /// (<see cref="TileObjectSo.surfaceHeight"/>), or on the floor when there is none: built there from a machine frame,
    /// or left behind when its table broke. The height is never saved or synced. Server and clients each work it out from
    /// their own map, so it follows the table being placed, broken or swapped.
    /// </summary>
    public static class FurnitureStacking
    {
        public static bool IsFurnitureLayer(TileLayer layer) => layer is TileLayer.FurnitureBase or TileLayer.FurnitureTop;

        /// <summary>
        /// Whether <paramref name="top"/> may stand on the tile of <paramref name="under"/>: a tabletop machine only on a
        /// table; anything else (the supply crate) unless both are solid, so it stands on a cargo pad, never in a locker.
        /// </summary>
        public static bool CanShare(TileObjectSo under, TileObjectSo top)
        {
            if (under == null || top == null)
                return true;

            return top.tabletop ? under.surfaceHeight > 0f : !(under.blocksWalkers && top.blocksWalkers);
        }

        /// <summary>Whether what stands on the other furniture layer can't share the tile with <paramref name="placing"/>.</summary>
        public static bool IsInTheWay(ITileLocation[] locations, TileObjectSo placing) =>
            placing.layer == TileLayer.FurnitureBase
                ? !CanShare(placing, On(locations, TileLayer.FurnitureTop))
                : !CanShare(On(locations, TileLayer.FurnitureBase), placing);

        /// <summary>Whether the two furniture layers of a tile hold pieces that can't share it.</summary>
        public static bool Clashes(ITileLocation[] locations) =>
            !CanShare(On(locations, TileLayer.FurnitureBase), On(locations, TileLayer.FurnitureTop));

        /// <summary>How high above the floor <paramref name="tile"/> stands at <paramref name="position"/>: the table's top, or 0.</summary>
        public static float HeightAt(TileMap map, TileObjectSo tile, Vector3 position)
        {
            if (map == null || tile == null || !tile.tabletop
                || !map.TryGetTileLocation(TileLayer.FurnitureBase, position, out ITileLocation location))
                return 0f;

            TileObjectSo under = On(location);
            return under != null ? under.surfaceHeight : 0f;
        }

        /// <summary>The grid position to place <paramref name="tile"/> at, raised onto the table there if it goes on one.</summary>
        public static Vector3 StandingPosition(TileMap map, TileObjectSo tile, Vector3 position) =>
            tile.tabletop ? new Vector3(position.x, HeightAt(map, tile, position), position.z) : position;

        /// <summary>The tabletop machine standing at <paramref name="position"/>, on a table or on the floor.</summary>
        public static bool TryGetTabletop(TileMap map, Vector3 position, out PlacedTileObject machine)
        {
            machine = null;
            return map != null
                && map.TryGetTileLocation(TileLayer.FurnitureTop, position, out ITileLocation location)
                && location.TryGetPlacedObject(out machine)
                && machine != null && machine.tileObjectSO != null && machine.tileObjectSO.tabletop;
        }

        /// <summary>
        /// Stands the tabletop machine on a tile at its new height after <paramref name="changed"/> changed there. Runs
        /// wherever the map's registration changes, on the server and on remote clients alike.
        /// </summary>
        public static void Settle(TileMap map, TileLayer changed, Vector3 position)
        {
            if (changed == TileLayer.GlassPane)
            {
                // Not furniture, but settled at the same moments: each pane takes the corners its neighbours leave it.
                GlassPaneShape.RefreshCell(map, position);
                return;
            }

            if (changed != TileLayer.FurnitureBase || !TryGetTabletop(map, position, out PlacedTileObject machine))
                return;

            Transform standing = machine.transform;
            Vector3 at = standing.position;
            at.y = machine.tileObjectSO.GetPlacedWorldPosition(Vector3.zero).y + HeightAt(map, machine.tileObjectSO, position);
            standing.position = at;
        }

        private static TileObjectSo On(ITileLocation[] locations, TileLayer layer) => On(locations[(int)layer]);

        private static TileObjectSo On(ITileLocation location) =>
            location != null && location.TryGetPlacedObject(out PlacedTileObject placed) && placed != null ? placed.tileObjectSO : null;
    }
}
