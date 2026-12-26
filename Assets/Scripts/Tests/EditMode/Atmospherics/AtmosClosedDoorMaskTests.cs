using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// The gas view hides a closed door's trapped gas, but a tile that its neighbours cut off (an airlock chamber,
    /// a walled-in closet) still shows its own.
    /// </summary>
    public class AtmosClosedDoorMaskTests
    {
        private const byte AllEdges = 0b1111;

        [Test]
        public void ClosedDoor_IsSealedByItsOwnEdges()
        {
            var tiles = new FakeTiles();
            tiles.Floor(0, 0);
            tiles.Door(1, 0);
            tiles.Floor(2, 0);
            tiles.Wall(1, 1);
            tiles.Wall(1, -1);

            Assert.IsTrue(AtmosCellVisualEncoding.IsSealed(tiles.Links(1, 0)), "a closed door hides its gas");
            Assert.IsFalse(AtmosCellVisualEncoding.IsSealed(tiles.Links(0, 0)), "the room beside it doesn't");
        }

        [Test]
        public void AirlockChamber_BetweenTwoShutDoors_StillShowsItsGas()
        {
            var tiles = new FakeTiles();
            tiles.Floor(0, 0);
            tiles.Door(1, 0);
            tiles.Floor(2, 0);
            tiles.Door(3, 0);
            tiles.Floor(4, 0);
            tiles.Wall(2, 1);
            tiles.Wall(2, -1);

            AtmosNeighbours chamber = tiles.Links(2, 0);
            Assert.That(new[] { chamber.North, chamber.East, chamber.South, chamber.West }, Has.All.LessThan(0),
                "the chamber is cut off on every side");
            Assert.IsFalse(AtmosCellVisualEncoding.IsSealed(chamber), "but by its neighbours, so its gas shows");
        }

        [Test]
        public void WalledInCloset_StillShowsItsGas()
        {
            var tiles = new FakeTiles();
            tiles.Floor(0, 0);
            tiles.Wall(1, 0);
            tiles.Wall(-1, 0);
            tiles.Wall(0, 1);
            tiles.Wall(0, -1);

            Assert.IsFalse(AtmosCellVisualEncoding.IsSealed(tiles.Links(0, 0)));
        }

        private sealed class FakeTiles : ITileQueryService
        {
            private readonly Dictionary<TileCoord, TileOccupancy> _occupancy = new();
            private readonly Dictionary<TileCoord, int> _index = new();

            public void Floor(int x, int z) => Add(x, z, new TileOccupancy { HasPlenum = true, HasTurf = true });

            public void Door(int x, int z) => Add(x, z, new TileOccupancy
            {
                HasPlenum = true, HasTurf = true, IsDoor = true, IsAirtight = true, BlockedEdges = AllEdges,
            });

            public void Wall(int x, int z) => Add(x, z, new TileOccupancy
            {
                HasPlenum = true, HasWall = true, IsAirtight = true, BlockedEdges = AllEdges,
            });

            public AtmosNeighbours Links(int x, int z)
            {
                var coord = new TileCoord(0, x, z);
                using var links = new NativeArray<AtmosNeighbours>(_index.Count, Allocator.Temp);
                AtmosNeighbourBuilder.RebuildNeighbours(_index[coord], coord, _index, this, new TileSeams(), links);
                return links[_index[coord]];
            }

            public bool TryGetOccupancy(TileCoord coord, out TileOccupancy occupancy) =>
                _occupancy.TryGetValue(coord, out occupancy);

            public bool TryGetOccupant(TileCoord coord, TileLayer layer, Direction dir, out ITileOccupant occupant)
            {
                occupant = null;
                return false;
            }

            public IReadOnlyList<ITileOccupant> GetNeighbours(TileCoord coord, TileLayer layer) =>
                new List<ITileOccupant>();

            public bool TryFindFreeTile(TileCoord near, TileLayer layer, out TileCoord free)
            {
                free = near;
                return false;
            }

            public TileCoord WorldToTile(Vector3 world) => WorldToTile(world, 0);

            public TileCoord WorldToTile(Vector3 world, int mapId) =>
                new(mapId, Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z));

            public Vector3 TileToWorld(TileCoord coord) => new(coord.Grid.x, 0f, coord.Grid.y);

            public bool TryGetAreaId(TileCoord coord, out AreaId areaId)
            {
                areaId = default;
                return false;
            }

            private void Add(int x, int z, TileOccupancy occupancy)
            {
                var coord = new TileCoord(0, x, z);
                _occupancy[coord] = occupancy;
                _index[coord] = _index.Count;
            }
        }
    }
}
