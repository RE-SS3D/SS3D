#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Data;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Which way the map editor's ghost of a <see cref="HeatExchangeJunction"/> faces, so it joins the pipes beside it: its
    /// heat-exchange end (its facing) toward the heat-exchange pipe with a plain pipe across from it, else toward the one
    /// heat-exchange pipe beside it, else away from the one plain pipe beside it. No answer when the cell is ambiguous.
    /// </summary>
    public static class HeatExchangeJunctionFacing
    {
        private static readonly Dictionary<string, bool> IsJunction = new(StringComparer.Ordinal);

        public static bool TryInfer(TileMap map, Vector3 position, TileObjectSo tile, out Direction facing)
        {
            facing = default;
            if (map == null || !IsJunctionTile(tile))
                return false;

            Vector3 cell = new(Mathf.RoundToInt(position.x), 0f, Mathf.RoundToInt(position.z));
            return TryInfer(map.GetNeighbourPlacedObjects(tile.layer, cell), out facing);
        }

        /// <param name="around">The cell's neighbours on the junction's layer, indexed by <see cref="Direction"/>.</param>
        public static bool TryInfer(PlacedTileObject[] around, out Direction facing)
        {
            facing = default;
            int exchangeSides = 0;
            int plainSides = 0;
            Direction exchange = Direction.North;
            Direction plain = Direction.North;
            for (Direction side = Direction.North; side <= Direction.NorthWest; side += 2)
            {
                switch (KindOf(around[(int)side]))
                {
                    case PipeKind.HeatExchange:
                        if (KindOf(around[(int)TileHelper.GetOpposite(side)]) == PipeKind.Plain)
                        {
                            facing = side;
                            return true;
                        }

                        exchangeSides++;
                        exchange = side;
                        break;
                    case PipeKind.Plain:
                        plainSides++;
                        plain = side;
                        break;
                }
            }

            if (exchangeSides == 1)
            {
                facing = exchange;
                return true;
            }

            if (exchangeSides == 0 && plainSides == 1)
            {
                facing = TileHelper.GetOpposite(plain);
                return true;
            }

            return false;
        }

        private enum PipeKind
        {
            None,
            Plain,
            HeatExchange,
        }

        private static PipeKind KindOf(PlacedTileObject placed)
        {
            if (placed == null || placed.GenericType != TileObjectGenericType.Pipe
                || placed.TryGetComponent(out HeatExchangeJunction _))
                return PipeKind.None;

            return placed.TryGetComponent(out HeatExchangePipe _) ? PipeKind.HeatExchange : PipeKind.Plain;
        }

        private static bool IsJunctionTile(TileObjectSo tile)
        {
            if (tile == null || tile.PrefabAsset == null)
                return false;

            if (IsJunction.TryGetValue(tile.NameString, out bool known))
                return known;

            GameObject prefab = Assets.Get<GameObject>(tile.PrefabAsset);
            bool junction = prefab != null && prefab.TryGetComponent(out HeatExchangeJunction _);
            IsJunction[tile.NameString] = junction;
            return junction;
        }
    }
}
