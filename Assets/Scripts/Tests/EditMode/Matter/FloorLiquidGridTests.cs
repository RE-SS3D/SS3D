using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using Unity.Collections;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Floor liquid's cells (phase 4 of 2026-12_matter-model.md, Decisions 46 and 47): atmos's index read through
    /// <see cref="AtmosFloorLiquidGrid"/> round-trips every tile and only grows, and liquid and atmos agree on which floor
    /// sides are open, doors opening and shutting included, over one tilemap.
    /// </summary>
    public sealed class FloorLiquidGridTests
    {
        private const byte AllEdges = 0b1111;

        private FakeTiles _tiles;
        private AtmosSimulation _simulation;

        [SetUp]
        public void SetUp()
        {
            _tiles = new FakeTiles();
        }

        [TearDown]
        public void TearDown()
        {
            _simulation?.Dispose();
        }

        [Test]
        public void AtmosGrid_RoundTripsEveryCell_AndFindsTheCellOnEachSide()
        {
            _tiles.Floor(0, 0);
            Simulate(new Vector2Int(0, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1));
            var grid = new AtmosFloorLiquidGrid(_simulation, null);

            Assert.That(grid.CellCount, Is.EqualTo(3 * AtmosConstants.CellsPerChunk));
            Assert.That(grid.Source, Is.SameAs(_simulation));
            int checkedCells = 0;
            _simulation.ForEachCell((coord, index) =>
            {
                Assert.That(grid.CoordOf(index), Is.EqualTo(coord));
                Assert.That(grid.TryGetIndex(coord, out int found), Is.True);
                Assert.That(found, Is.EqualTo(index));
                for (int side = 0; side < 4; side++)
                {
                    bool has = _simulation.TryGetCellIndex(FloorLiquidTiles.Beside(coord, side), out int next);
                    Assert.That(grid.Beside(index, side), Is.EqualTo(has ? next : -1), $"{coord} side {side}");
                }

                checkedCells++;
            });

            Assert.That(checkedCells, Is.EqualTo(grid.CellCount));
        }

        [Test]
        public void AtmosGrid_OnlyGrows_WhenAChunkIsAdded()
        {
            _tiles.Floor(3, 3);
            Simulate(new Vector2Int(0, 0));
            var grid = new AtmosFloorLiquidGrid(_simulation, null);
            var before = new Dictionary<TileCoord, int>();
            _simulation.ForEachCell((coord, index) => before[coord] = index);

            _simulation.CreateChunk(Chunk(new Vector2Int(-1, -1)));

            Assert.That(grid.CellCount, Is.EqualTo(2 * AtmosConstants.CellsPerChunk));
            foreach (KeyValuePair<TileCoord, int> cell in before)
            {
                Assert.That(grid.TryGetIndex(cell.Key, out int index), Is.True);
                Assert.That(index, Is.EqualTo(cell.Value), "a cell kept its index");
            }

            Assert.That(grid.CoordOf(AtmosConstants.CellsPerChunk), Is.EqualTo(new TileCoord(0, -AtmosConstants.ChunkSize, -AtmosConstants.ChunkSize)));
        }

        // A room with a shut door to a hall, an open door into a closet, a window in its wall and a floor tile whose east
        // edge alone is shut: liquid's open floor sides are exactly atmos's links between floor cells, before and after the
        // doors swap.
        [Test]
        public void LiquidAndAtmos_AgreeOnWhichFloorSidesAreOpen()
        {
            for (int x = -1; x <= 9; x++)
            {
                for (int y = -1; y <= 5; y++)
                {
                    _tiles.Wall(x, y);
                }
            }

            for (int x = 0; x <= 3; x++)
            {
                for (int y = 0; y <= 3; y++)
                {
                    _tiles.Floor(x, y);
                }
            }

            for (int x = 5; x <= 8; x++)
            {
                _tiles.Floor(x, 1);
            }

            _tiles.Door(4, 1, false);
            _tiles.Floor(1, 4);
            _tiles.Door(2, 4, true);
            _tiles.Floor(3, 4);
            _tiles.Window(0, -1);
            _tiles.Floor(2, 2, 1 << 1);
            Simulate(new Vector2Int(-1, -1), new Vector2Int(0, -1), new Vector2Int(-1, 0), new Vector2Int(0, 0));
            for (int x = -1; x <= 9; x++)
            {
                for (int y = -1; y <= 5; y++)
                {
                    _simulation.UpdateCell(new TileCoord(0, x, y));
                }
            }

            AssertAgree();

            _tiles.Door(4, 1, true);
            _tiles.Door(2, 4, false);
            _simulation.UpdateCell(new TileCoord(0, 4, 1));
            _simulation.UpdateCell(new TileCoord(0, 2, 4));

            AssertAgree();
        }

        // The step's wind (Decision 49) is atmos's own, cell for cell, in a room blowing out through a hole.
        [Test]
        public void AtmosGrid_FillsTheWindAtmosSamples()
        {
            for (int x = 0; x <= 6; x++)
            {
                for (int y = 0; y <= 4; y++)
                {
                    _tiles.Floor(x, y);
                }
            }

            _tiles.Space(7, 2);
            Simulate(new Vector2Int(0, 0));
            for (int tick = 0; tick < 10; tick++)
            {
                _simulation.Tick(AtmosConstants.TickInterval);
            }

            var grid = new AtmosFloorLiquidGrid(_simulation, null);
            using var cells = new NativeList<int>(Allocator.TempJob);
            using var wind = new NativeArray<Vector2>(grid.CellCount, Allocator.TempJob);
            for (int cell = 0; cell < grid.CellCount; cell++)
            {
                cells.Add(cell);
            }

            grid.FillWind(cells, wind);

            float strongest = 0f;
            for (int cell = 0; cell < grid.CellCount; cell++)
            {
                Vector3 sampled = AtmosWind.SampleCell(_simulation, cell);
                Assert.That(wind[cell].x, Is.EqualTo(sampled.x).Within(1e-4f), $"cell {cell}");
                Assert.That(wind[cell].y, Is.EqualTo(sampled.z).Within(1e-4f), $"cell {cell}");
                strongest = Mathf.Max(strongest, wind[cell].magnitude);
            }

            Assert.That(strongest, Is.GreaterThan(1f), "the hole blows");
        }

        [Test]
        public void TheFakeGrid_CoversWhatItsTerrainNames_AndOnlyGrows()
        {
            var terrain = new FakeFloorTerrain();
            var grid = new FakeFloorLiquidGrid(terrain);
            terrain.Floor(0, 0, 1, 0);

            Assert.That(grid.CellCount, Is.EqualTo(12), "two tiles and the ring round them");
            Assert.That(grid.TryGetIndex(new TileCoord(0, 1, 0), out int east), Is.True);
            Assert.That(grid.TryGetIndex(new TileCoord(0, 0, 0), out int west), Is.True);
            Assert.That(grid.Beside(west, 1), Is.EqualTo(east));
            Assert.That(grid.TryGetIndex(new TileCoord(0, 5, 5), out _), Is.False);

            terrain.Floor(5, 5, 5, 5);

            Assert.That(grid.CellCount, Is.EqualTo(21));
            Assert.That(grid.TryGetIndex(new TileCoord(0, 1, 0), out int still), Is.True);
            Assert.That(still, Is.EqualTo(east));
            Assert.That(grid.TryGetAir(east, out _, out _), Is.False, "no air unless the test gives some");
        }

        private void AssertAgree()
        {
            var terrain = new QueryTerrain(_tiles);
            int compared = 0;
            _simulation.ForEachCell((coord, index) =>
            {
                if (terrain.KindAt(coord) != FloorLiquidTileKind.Floor)
                {
                    return;
                }

                byte floors = FloorLiquidEdges.Of(terrain, coord).Floors;
                for (int side = 0; side < 4; side++)
                {
                    TileCoord beside = FloorLiquidTiles.Beside(coord, side);
                    if (terrain.KindAt(beside) != FloorLiquidTileKind.Floor || !_simulation.TryGetCellIndex(beside, out int next))
                    {
                        continue;
                    }

                    bool liquidOpen = (floors & (1 << side)) != 0;
                    bool atmosLinked = _simulation.Neighbours[index].Get(side) == next;
                    Assert.That(liquidOpen, Is.EqualTo(atmosLinked), $"{coord} side {side}");
                    compared++;
                }
            });

            Assert.That(compared, Is.GreaterThan(40));
        }

        private void Simulate(params Vector2Int[] chunks)
        {
            _simulation = new AtmosSimulation(_tiles, 0, AtmosConstants.DefaultGasCount);
            foreach (Vector2Int chunk in chunks)
            {
                _simulation.CreateChunk(Chunk(chunk));
            }
        }

        private static TileChunkRef Chunk(Vector2Int key) => new()
        {
            MapId = 0,
            ChunkKey = key,
            Origin = new Vector3(key.x * AtmosConstants.ChunkSize, 0f, key.y * AtmosConstants.ChunkSize),
        };

        // Liquid's own rules (FloorLiquidOccupancy) over the same tiles atmos reads.
        private sealed class QueryTerrain : IFloorLiquidTerrain
        {
            private readonly ITileQueryService _query;

            public QueryTerrain(ITileQueryService query)
            {
                _query = query;
            }

            public FloorLiquidTileKind KindAt(TileCoord tile)
            {
                bool found = _query.TryGetOccupancy(tile, out TileOccupancy occupancy);
                return FloorLiquidOccupancy.KindOf(found, occupancy);
            }

            public bool IsOpen(TileCoord tile, int side)
            {
                bool ownFound = _query.TryGetOccupancy(tile, out TileOccupancy own);
                bool nextFound = _query.TryGetOccupancy(FloorLiquidTiles.Beside(tile, side), out TileOccupancy next);
                return FloorLiquidOccupancy.IsOpen(ownFound, own, nextFound, next, side);
            }
        }

        private sealed class FakeTiles : ITileQueryService
        {
            private readonly Dictionary<TileCoord, TileOccupancy> _occupancy = new();

            public void Space(int x, int y) => Set(x, y, new TileOccupancy { HasTurf = true });

            public void Floor(int x, int y, byte blockedEdges = 0) =>
                Set(x, y, new TileOccupancy { HasPlenum = true, HasTurf = true, BlockedEdges = blockedEdges });

            public void Door(int x, int y, bool open) => Set(x, y, new TileOccupancy
            {
                HasPlenum = true, HasTurf = true, HasWall = true, IsDoor = true, IsAirtight = !open,
                BlockedEdges = open ? (byte)0 : AllEdges,
            });

            public void Wall(int x, int y) => Set(x, y, new TileOccupancy
            {
                HasPlenum = true, HasWall = true, IsAirtight = true, BlockedEdges = AllEdges,
            });

            public void Window(int x, int y) => Set(x, y, new TileOccupancy
            {
                HasPlenum = true, HasWall = true, IsWindow = true, IsAirtight = true, BlockedEdges = AllEdges,
            });

            public bool TryGetOccupancy(TileCoord coord, out TileOccupancy occupancy) =>
                _occupancy.TryGetValue(coord, out occupancy);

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

            public TileCoord WorldToTile(Vector3 world, int mapId) =>
                new(mapId, Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z));

            public Vector3 TileToWorld(TileCoord coord) => new(coord.Grid.x, 0f, coord.Grid.y);

            public bool TryGetAreaId(TileCoord coord, out AreaId areaId)
            {
                areaId = default;
                return false;
            }

            private void Set(int x, int y, TileOccupancy occupancy) => _occupancy[new TileCoord(0, x, y)] = occupancy;
        }
    }
}
