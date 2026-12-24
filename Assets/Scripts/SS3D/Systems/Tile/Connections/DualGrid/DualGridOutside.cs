using System;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// Which corners of a hull wall face outside the shuttle, where it draws its straight outer pieces
    /// (<see cref="DualGridWallKit.FrameOf(DualGridQuarter, bool)"/>; owner, 2026-12-24). A cell is outside when it is open
    /// space (no plating, or only lattice) or holds a station wall, which the hull doesn't join
    /// (<see cref="ShuttleHullRules"/>). The server works it out and <see cref="DualGridWallConnector"/> syncs it, since a
    /// client may not have the plating beside a wall yet.
    /// </summary>
    public static class DualGridOutside
    {
        /// <summary>A bit per corner of <paramref name="wall"/> that faces outside.</summary>
        public static byte CornersOf(TileMap map, PlacedTileObject wall, byte connections, bool loneEastWest)
        {
            Vector3 position = wall.transform.position;
            byte outside = 0;
            for (Direction direction = Direction.North; direction <= Direction.NorthWest; direction++)
            {
                Tuple<int, int> step = TileHelper.ToCardinalVector(direction);
                if (IsOutside(map, position + new Vector3(step.Item1, 0f, step.Item2)))
                    outside |= (byte)(1 << (int)direction);
            }

            return Corners(connections, outside, loneEastWest);
        }

        /// <summary>
        /// The corners that face outside, from the joined neighbours and the cells that are outside (a bit per
        /// <see cref="Direction"/> each). A straight corner looks at the cell beside its face, an inside corner at the cell
        /// it wraps, and an outside corner at both its sides, which must agree.
        /// </summary>
        public static byte Corners(byte connections, byte outsideCells, bool loneEastWest)
        {
            bool lone = (connections & Sides) == 0;
            byte corners = 0;
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                bool north = Has(outsideCells, corner, Direction.North);
                bool east = Has(outsideCells, corner, Direction.East);
                DualGridQuarter quarter = lone
                    ? DualGridQuarterPicker.LoneEnd(loneEastWest, corner)
                    : DualGridQuarterPicker.Pick(connections, 0, corner);
                bool outside = quarter switch
                {
                    DualGridQuarter.EdgeE or DualGridQuarter.EndE => north,
                    DualGridQuarter.EdgeN or DualGridQuarter.EndN => east,
                    DualGridQuarter.Outer => north && east,
                    DualGridQuarter.Inner => Has(outsideCells, corner, Direction.NorthEast),
                    _ => false,
                };
                if (outside)
                    corners |= (byte)(1 << corner);
            }

            return corners;
        }

        private const byte Sides = (1 << (int)Direction.North) | (1 << (int)Direction.East) | (1 << (int)Direction.South)
            | (1 << (int)Direction.West);

        private static bool Has(byte cells, int corner, Direction local) =>
            (cells & (1 << (int)DualGridQuarterPicker.Turn(corner, local))) != 0;

        private static bool IsOutside(TileMap map, Vector3 cell)
        {
            if (!map.TryGetTileLocation(TileLayer.Plenum, cell, out ITileLocation plating)
                || !plating.TryGetPlacedObject(out PlacedTileObject plenum) || plenum == null
                || BuildChecker.IsGrating(plenum.NameString))
                return true;

            return map.TryGetTileLocation(TileLayer.Turf, cell, out ITileLocation turf)
                && turf.TryGetPlacedObject(out PlacedTileObject standing) && standing != null
                && standing.GenericType == TileObjectGenericType.Wall && !ShuttleHullRules.IsHull(standing.NameString);
        }
    }
}
