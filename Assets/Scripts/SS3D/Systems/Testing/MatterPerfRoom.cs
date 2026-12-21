#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The matter budget's big room (2026-12_matter-model.md, Decision 58): a walled square of floor laid in space beside the
    /// station, so a 5,000-tile flood fits on any map. Walls go down first and the floor after, in one frame, so every new
    /// cell starts sealed with station air and no tick runs in between to leak it.
    /// </summary>
    internal static class MatterPerfRoom
    {
        private const string PlenumAsset = "Plenum";
        private const string FloorAsset = "TileWhite";
        private const string WallAsset = "SteelWall";

        // Open space between the station's last built tile and the room's wall.
        private const int Gap = 6;

        // How long the room's air may take to settle, and how few of its cells may still be active when it has.
        private const float SettleSeconds = 30f;
        private const float SettledShare = 0.02f;

        /// <summary>The room's floor tiles, centre first; empty until <see cref="Build"/>.</summary>
        public static readonly List<Vector3> Floor = new();

        /// <summary>The middle of the room's wall facing away from the station: where <c>matter_breach</c> opens it.</summary>
        public static Vector3 FarWall { get; private set; }

        public static bool IsBuilt => Floor.Count > 0;

        public static Vector3 Centre { get; private set; }

        /// <summary>Lays a <paramref name="side"/> × <paramref name="side"/> floor inside a wall east of the station.</summary>
        public static int Build(int side)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            ITileQueryService query = tiles.QueryService;
            int map = tiles.CurrentMap.MapId;
            RectInt station = StationBounds(query);
            var corner = new Vector2Int(station.xMax + Gap, station.y + (station.height / 2) - (side / 2) - 1);

            TileObjectSo plenum = Asset(tiles, PlenumAsset);
            TileObjectSo floor = Asset(tiles, FloorAsset);
            TileObjectSo wall = Asset(tiles, WallAsset);
            int last = side + 1;
            var interior = new List<Vector3>(side * side);

            // The ring first, so no floor ever stands beside open space.
            for (int x = 0; x <= last; x++)
            {
                for (int y = 0; y <= last; y++)
                {
                    if (x is 0 || y is 0 || x == last || y == last)
                    {
                        Vector3 at = query.TileToWorld(new TileCoord(map, corner + new Vector2Int(x, y)));
                        Place(tiles, plenum, at);
                        Place(tiles, wall, at);
                    }
                    else
                    {
                        interior.Add(query.TileToWorld(new TileCoord(map, corner + new Vector2Int(x, y))));
                    }
                }
            }

            foreach (Vector3 at in interior)
            {
                Place(tiles, plenum, at);
                Place(tiles, floor, at);
            }

            Centre = query.TileToWorld(new TileCoord(map, corner + new Vector2Int((last / 2) + 1, (last / 2) + 1)));
            FarWall = query.TileToWorld(new TileCoord(map, corner + new Vector2Int(last, last / 2)));
            Vector3 centre = Centre;
            interior.Sort((a, b) => (a - centre).sqrMagnitude.CompareTo((b - centre).sqrMagnitude));
            Floor.Clear();
            Floor.AddRange(interior);
            Debug.Log($"[matter-perf] laid a {side} x {side} room ({Floor.Count} floor tiles) at {corner}, "
                + $"{Gap} tiles east of the station's {station}");
            return Floor.Count;
        }

        /// <summary>Waits until the atmos has no more active cells than before the room, give or take a few, or a cap.</summary>
        public static IEnumerator Settle(int activeBefore, Action<float> settledAfter)
        {
            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            int allowed = activeBefore + Mathf.CeilToInt(Floor.Count * SettledShare);
            float start = Time.realtimeSinceStartup;
            while (simulation.ActiveCellCount > allowed && Time.realtimeSinceStartup - start < SettleSeconds)
            {
                yield return null;
            }

            float took = Time.realtimeSinceStartup - start;
            Debug.Log($"[matter-perf] room air settled to {simulation.ActiveCellCount} active cells "
                + $"(allowed {allowed}) after {took:F1} s");
            settledAfter(took);
        }

        // The grid rectangle of every built tile: a floor's plenum, a wall, a lattice.
        private static RectInt StationBounds(ITileQueryService query)
        {
            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            simulation.ForEachCoord(coord =>
            {
                if (!query.TryGetOccupancy(coord, out TileOccupancy occupancy) || !(occupancy.HasPlenum || occupancy.HasWall))
                {
                    return;
                }

                minX = Mathf.Min(minX, coord.Grid.x);
                minY = Mathf.Min(minY, coord.Grid.y);
                maxX = Mathf.Max(maxX, coord.Grid.x);
                maxY = Mathf.Max(maxY, coord.Grid.y);
            });

            if (maxX == int.MinValue)
            {
                throw new InvalidOperationException("matter_room: the map has no built tiles to lay the room beside");
            }

            return new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        private static TileObjectSo Asset(TileSubSystem tiles, string name) =>
            tiles.GetAsset(name) is TileObjectSo asset ? asset : throw new InvalidOperationException($"matter_room: no tile object {name}");

        private static void Place(TileSubSystem tiles, TileObjectSo asset, Vector3 at)
        {
            if (!tiles.Construction.TryPlaceTile(asset, at, Direction.North, replaceExisting: false, skipBuildCheck: true).Success)
            {
                throw new InvalidOperationException($"matter_room: could not place {asset.name} at {at}");
            }
        }
    }
}
