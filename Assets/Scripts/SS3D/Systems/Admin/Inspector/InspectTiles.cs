using System;
using System.Collections.Generic;
using System.Globalization;
using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: the Tile kind's changes to what stands on a tile, through the construction service as the map editor makes
    /// them. Each records what it took away (<see cref="TileMap.RecordRemovals"/>), with its setup, and returns an undo that
    /// puts it back.
    /// </summary>
    public static class InspectTiles
    {
        /// <summary>The tile object <paramref name="assetName"/> names, from the client's search; refuses when there is none.</summary>
        public static TileObjectSo Resolve(string assetName)
        {
            if (!string.IsNullOrEmpty(assetName) && SubSystems.TryGet(out TileSubSystem tiles) && tiles.Loader != null)
            {
                foreach (GenericObjectSo asset in tiles.Loader.Assets)
                {
                    if (asset is TileObjectSo tile && string.Equals(tile.NameString, assetName, StringComparison.OrdinalIgnoreCase))
                    {
                        return tile;
                    }
                }
            }

            throw new InspectRefusedException(string.Concat("No tile object \"", assetName, "\""));
        }

        /// <summary>A tile object's name as the map editor's palette writes it.</summary>
        public static string NameOf(TileObjectSo tile) => tile != null ? MapEditorCatalog.PaletteLabel(tile.NameString) : "nothing";

        /// <summary>
        /// Places <paramref name="tile"/> at <paramref name="origin"/>, replacing what stands on its layer when
        /// <paramref name="replace"/>. Refuses with the build check's reason (no plating under a floor, say).
        /// </summary>
        public static InspectDone Place(TileObjectSo tile, Vector3 origin, Direction direction, bool replace)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PreviewResult preview = tiles.Construction.TryPreviewTile(tile, origin, direction, replace);
            if (!preview.CanBuild)
            {
                throw new InspectRefusedException(string.Concat(NameOf(tile), ": ", preview.PrimaryMessage));
            }

            List<RemovedTileRecord> removed = new();
            PlaceResult placed;
            using (tiles.CurrentMap.RecordRemovals(removed))
            {
                placed = tiles.Construction.TryPlaceTile(tile, origin, direction, replace);
            }

            PlacedTileObject instance = placed.Success && placed.Instance != null ? placed.Instance.GetComponent<PlacedTileObject>() : null;
            if (instance == null)
            {
                throw new InspectRefusedException(string.Concat(NameOf(tile), " couldn't be placed"));
            }

            string words = removed.Count == 0
                ? string.Concat("Placed ", NameOf(tile))
                : string.Concat("Swapped ", NameOf(removed[0].Tile), " for ", NameOf(tile), Also(removed.Count - 1));
            return new InspectDone(words, () => PutBack(removed, instance));
        }

        /// <summary>Removes <paramref name="placed"/>, and what can't stand without it.</summary>
        public static InspectDone Remove(PlacedTileObject placed)
        {
            string name = NameOf(placed.tileObjectSO);
            List<RemovedTileRecord> removed = new();
            Clear(removed, new[] { placed });
            if (removed.Count == 0)
            {
                throw new InspectRefusedException(string.Concat(name, " couldn't be removed"));
            }

            return new InspectDone(string.Concat("Removed ", name, Also(removed.Count - 1)), () => PutBack(removed, null));
        }

        /// <summary>Removes everything standing on <paramref name="placed"/>'s tile, top layer first.</summary>
        public static InspectDone ClearAll(IReadOnlyList<PlacedTileObject> placed)
        {
            List<RemovedTileRecord> removed = new();
            Clear(removed, placed);
            if (removed.Count == 0)
            {
                throw new InspectRefusedException("Nothing stands here");
            }

            return new InspectDone(string.Concat("Cleared the tile (", Count(removed.Count), ")"), () => PutBack(removed, null));
        }

        private static void Clear(List<RemovedTileRecord> removed, IReadOnlyList<PlacedTileObject> placed)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            using (tiles.CurrentMap.RecordRemovals(removed))
            {
                foreach (PlacedTileObject each in placed)
                {
                    // One a lower clear cascaded away is already gone.
                    if (each != null && each.tileObjectSO != null)
                    {
                        tiles.Construction.TryClearTile(OriginOf(each), each.Layer, each.Direction);
                    }
                }
            }
        }

        /// <summary>
        /// The undo: takes away what the change placed (<paramref name="placed"/>, null for a removal), then puts back each
        /// object it removed, lowest layer first, where its slot is free or still holds what the change placed. Refuses when
        /// something else stands in every slot.
        /// </summary>
        private static string PutBack(List<RemovedTileRecord> removed, PlacedTileObject placed)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (removed.Count == 0)
            {
                if (placed == null)
                {
                    throw new InspectRefusedException("It is gone already");
                }

                tiles.Construction.TryClearTile(OriginOf(placed), placed.Layer, placed.Direction);
                return string.Concat("removed ", NameOf(placed.tileObjectSO));
            }

            List<RemovedTileRecord> order = new(removed);
            order.Sort((a, b) => a.Tile.layer.CompareTo(b.Tile.layer));
            int back = 0;
            foreach (RemovedTileRecord record in order)
            {
                TileCoord coord = TileCoord.At(record.Origin, tiles.CurrentMap.MapId);
                if (tiles.QueryService.TryGetOccupant(coord, record.Tile.layer, record.Direction, out ITileOccupant there)
                    && !ReferenceEquals(there, placed))
                {
                    continue;
                }

                // Standing where it stood before, it passes the build check; a replace takes the change's own object away.
                if (tiles.Construction.TryPlaceTile(record.Tile, record.Origin, record.Direction, true, true, record.Setup, record.Yaw).Success)
                {
                    back++;
                }
            }

            if (back == 0)
            {
                throw new InspectRefusedException("Something else stands there now");
            }

            return back < order.Count
                ? string.Concat("put back ", Count(back), " of ", order.Count.ToString(CultureInfo.InvariantCulture))
                : string.Concat("put back ", NameOf(order[0].Tile), Also(back - 1));
        }

        public static Vector3 OriginOf(PlacedTileObject placed) => new(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y);

        private static string Also(int more) =>
            more > 0 ? string.Concat(" and ", more.ToString(CultureInfo.InvariantCulture), " on it") : string.Empty;

        private static string Count(int n) => string.Concat(n.ToString(CultureInfo.InvariantCulture), n == 1 ? " object" : " objects");
    }
}
