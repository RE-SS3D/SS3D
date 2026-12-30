using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Where an arriving shuttle puts what is in its way (<c>round-end.md</c> §3): never through a wall.</summary>
    public class ReachableFloorTests
    {
        private static readonly TileCoord Start = new(0, 1, 1);

        /// <summary>Floor '.', wall '#', door 'D', crate 'c'; the first row is z = 0.</summary>
        private static Tiles Map(params string[] rows) => new(rows);

        private static Vector2Int[] From(Tiles map, bool throughDoors = false) =>
            ReachableFloor.From(map, Start, 8, throughDoors ? _ => true : null).Select(tile => tile.Grid).ToArray();

        [Test]
        public void StopsAtWalls_ThoughTheRoomBehindIsNearer()
        {
            Vector2Int[] found = From(Map("#####", "#.#.#", "#.#.#", "#####"));
            CollectionAssert.AreEqual(new Vector2Int[] { new(1, 1), new(1, 2) }, found);
        }

        [Test]
        public void GoesThroughADoor_OnlyWhenTold()
        {
            Tiles map = Map("#####", "#.D.#", "#####");
            CollectionAssert.AreEqual(new Vector2Int[] { new(1, 1) }, From(map));
            CollectionAssert.AreEqual(new Vector2Int[] { new(1, 1), new(3, 1) }, From(map, throughDoors: true));
        }

        [Test]
        public void StartsFromATakenTile() =>
            CollectionAssert.AreEqual(new Vector2Int[] { new(2, 1) }, From(Map("####", "#c.#", "####")));

        [Test]
        public void StaysWithinTheRadius() => Assert.AreEqual(9, From(Map("############", "#..............", "############")).Length);

        private sealed class Tiles : ITileQueryService
        {
            private readonly string[] _rows;

            public Tiles(string[] rows) => _rows = rows;

            public bool TryGetOccupancy(TileCoord coord, out TileOccupancy occupancy)
            {
                occupancy = default;
                if (coord.Grid.y < 0 || coord.Grid.y >= _rows.Length || coord.Grid.x < 0 || coord.Grid.x >= _rows[coord.Grid.y].Length)
                    return false;

                char tile = _rows[coord.Grid.y][coord.Grid.x];
                occupancy = new TileOccupancy { HasPlenum = true, HasWall = tile == '#', IsDoor = tile == 'D', BlocksWalker = tile == 'c' };
                return true;
            }

            public bool TryGetOccupant(TileCoord coord, TileLayer layer, Direction dir, out ITileOccupant occupant)
            {
                occupant = null;
                return false;
            }

            public IReadOnlyList<ITileOccupant> GetNeighbours(TileCoord coord, TileLayer layer) => new List<ITileOccupant>();

            public bool TryFindFreeTile(TileCoord near, TileLayer layer, out TileCoord free)
            {
                free = near;
                return false;
            }

            public TileCoord WorldToTile(Vector3 world) => WorldToTile(world, 0);

            public TileCoord WorldToTile(Vector3 world, int mapId) => TileCoord.At(world, mapId);

            public Vector3 TileToWorld(TileCoord coord) => coord.Centre;

            public bool TryGetAreaId(TileCoord coord, out AreaId areaId)
            {
                areaId = default;
                return false;
            }
        }
    }
}
