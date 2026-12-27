using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    public class AtmosNeighbourTests
    {
        private List<GameObject> _instantiated;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void AdjacentPlenumCells_LinkEastNeighbour()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(0, 0, 0));
            TileMapTestUtilities.PlacePlenum(context, new Vector3(1, 0, 0));

            using var simulation = CreateSimulation(context);
            simulation.CreateChunk(CreateChunkRef(context.Map, Vector2Int.zero));
            simulation.UpdateCell(new TileCoord(context.Map.MapId, 0, 0));
            simulation.UpdateCell(new TileCoord(context.Map.MapId, 1, 0));

            Assert.IsTrue(simulation.TryGetCellDebugInfo(new TileCoord(context.Map.MapId, 0, 0), out AtmosCellDebugInfo west));
            Assert.Greater(west.Neighbours.East, -1);

            Assert.IsTrue(simulation.TryGetCellDebugInfo(new TileCoord(context.Map.MapId, 1, 0), out AtmosCellDebugInfo east));
            Assert.AreEqual(AtmosCellState.Active, east.State);
        }

        [Test]
        public void ChunksAddedTogether_MatchChunksAddedOneByOne()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 lastOfFirst = new(TileConstants.ChunkSize - 1, 0, 0);
            Vector3 firstOfNext = new(TileConstants.ChunkSize, 0, 0);
            TileMapTestUtilities.PlacePlenum(context, lastOfFirst);
            TileMapTestUtilities.PlacePlenum(context, firstOfNext);
            TileChunkRef[] chunks = { CreateChunkRef(context.Map, Vector2Int.zero), CreateChunkRef(context.Map, Vector2Int.right) };

            using var together = CreateSimulation(context);
            together.CreateChunks(chunks);
            together.CreateChunks(chunks);
            using var oneByOne = CreateSimulation(context);
            foreach (TileChunkRef chunk in chunks)
                oneByOne.CreateChunk(chunk);

            Assert.AreEqual(2 * AtmosConstants.CellsPerChunk, together.CellCount);
            Assert.AreEqual(together.CellCount, together.CellMeta.Length);
            foreach (Vector3 tile in new[] { lastOfFirst, firstOfNext })
            {
                TileCoord coord = new(context.Map.MapId, (int)tile.x, 0);
                Assert.IsTrue(together.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo cell));
                Assert.IsTrue(oneByOne.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo expected));
                Assert.AreEqual(AtmosCellState.Active, cell.State);
                Assert.AreEqual(expected.Neighbours.East, cell.Neighbours.East);
                Assert.AreEqual(expected.Neighbours.West, cell.Neighbours.West);
            }
        }

        [Test]
        public void SealedRoomCells_DoNotLinkThroughVacuum()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(0, 0, 0));

            using var simulation = CreateSimulation(context);
            simulation.CreateChunk(CreateChunkRef(context.Map, Vector2Int.zero));
            simulation.UpdateCell(new TileCoord(context.Map.MapId, 0, 0));

            Assert.IsTrue(simulation.TryGetCellDebugInfo(new TileCoord(context.Map.MapId, 0, 0), out AtmosCellDebugInfo center));
            Assert.Greater(center.Neighbours.East, -1);
            Assert.IsTrue(simulation.TryGetCellDebugInfo(new TileCoord(context.Map.MapId, 1, 0), out AtmosCellDebugInfo east));
            Assert.AreEqual(AtmosCellState.Vacuum, east.State);
            Assert.AreEqual(AtmosCellState.Active, center.State);
        }

        [Test]
        public void WindowWalls_BlockGasFlowLikeSolidWalls()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            const int interiorSize = 3;
            const int origin = 0;
            int outerSize = interiorSize + 2;

            for (int x = 0; x < outerSize; x++)
            {
                for (int z = 0; z < outerSize; z++)
                    TileMapTestUtilities.PlacePlenum(context, new Vector3(origin + x, 0, origin + z));
            }

            for (int x = 0; x < outerSize; x++)
            {
                for (int z = 0; z < outerSize; z++)
                {
                    bool isPerimeter = x == 0 || z == 0 || x == outerSize - 1 || z == outerSize - 1;
                    if (!isPerimeter)
                        continue;

                    Vector3 position = new Vector3(origin + x, 0, origin + z);
                    if (x == outerSize - 1 && z == outerSize / 2)
                        TileMapTestUtilities.PlaceWindow(context, position);
                    else
                        TileMapTestUtilities.PlaceAirtightWall(context, position);
                }
            }

            Assert.IsTrue(
                context.Query.TryGetOccupancy(new TileCoord(context.Map.MapId, origin + outerSize - 1, origin + outerSize / 2), out TileOccupancy windowOccupancy));
            Assert.IsTrue(windowOccupancy.IsWindow);
            Assert.IsTrue(windowOccupancy.IsAirtight);
            Assert.IsFalse(windowOccupancy.BlocksVision);
            Assert.AreNotEqual(0, windowOccupancy.BlockedEdges);

            using var simulation = CreateSimulation(context);
            simulation.CreateChunk(CreateChunkRef(context.Map, Vector2Int.zero));
            for (int x = 0; x < outerSize; x++)
            {
                for (int z = 0; z < outerSize; z++)
                    simulation.UpdateCell(new TileCoord(context.Map.MapId, origin + x, origin + z));
            }

            var interiorCoord = new TileCoord(context.Map.MapId, origin + outerSize - 2, origin + outerSize / 2);
            var windowCoord = new TileCoord(context.Map.MapId, origin + outerSize - 1, origin + outerSize / 2);
            var exteriorCoord = new TileCoord(context.Map.MapId, origin + outerSize, origin + outerSize / 2);

            Assert.IsTrue(simulation.TryGetCellDebugInfo(interiorCoord, out AtmosCellDebugInfo interior));
            Assert.IsTrue(simulation.TryGetCellDebugInfo(windowCoord, out AtmosCellDebugInfo window));
            Assert.IsTrue(simulation.TryGetCellDebugInfo(exteriorCoord, out AtmosCellDebugInfo exterior));
            Assert.AreEqual(AtmosCellState.Active, interior.State);
            Assert.AreEqual(AtmosCellState.Blocked, window.State);
            Assert.AreEqual(AtmosCellState.Vacuum, exterior.State);
            Assert.AreEqual(-1, interior.Neighbours.East);
        }

        private static AtmosSimulation CreateSimulation(TileMapTestUtilities.MapContext context)
        {
            return new AtmosSimulation(context.Query, context.Map.MapId, AtmosConstants.DefaultGasCount);
        }

        [TestCase(0, 1)]
        [TestCase(1, 0)]
        public void ChunkBorder_LinksBothWays_WhicheverChunkLoadsFirst(int first, int second)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            int border = AtmosConstants.ChunkSize - 1;
            TileMapTestUtilities.PlacePlenum(context, new Vector3(border, 0, 2));
            TileMapTestUtilities.PlacePlenum(context, new Vector3(border + 1, 0, 2));

            using var simulation = new AtmosSimulation(context.Query, context.Map.MapId, AtmosConstants.DefaultGasCount);
            simulation.CreateChunk(CreateChunkRef(context.Map, new Vector2Int(first, 0)));
            simulation.CreateChunk(CreateChunkRef(context.Map, new Vector2Int(second, 0)));

            var west = new TileCoord(context.Map.MapId, border, 2);
            var east = new TileCoord(context.Map.MapId, border + 1, 2);
            Assert.IsTrue(simulation.TryGetCellDebugInfo(west, out AtmosCellDebugInfo westInfo));
            Assert.IsTrue(simulation.TryGetCellDebugInfo(east, out AtmosCellDebugInfo eastInfo));
            Assert.That(westInfo.Neighbours.Get(1), Is.GreaterThanOrEqualTo(0), "West cell links east across the border");
            Assert.That(eastInfo.Neighbours.Get(3), Is.GreaterThanOrEqualTo(0), "East cell links west across the border");
        }

        [TestCase(0, 1, 2, 3)]
        [TestCase(3, 2, 1, 0)]
        [TestCase(1, 3, 0, 2)]
        public void EveryLink_NamesTheAdjacentCell_WhicheverOrderChunksLoad(int first, int second, int third, int fourth)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            int size = AtmosConstants.ChunkSize;
            Vector2Int[] keys = { new(-1, -1), new(0, -1), new(-1, 0), new(0, 0) };
            foreach (Vector2Int key in keys)
                TileMapTestUtilities.PlacePlenum(context, new Vector3(key.x * size, 0, key.y * size));

            using var simulation = CreateSimulation(context);
            foreach (int key in new[] { first, second, third, fourth })
                simulation.CreateChunk(CreateChunkRef(context.Map, keys[key]));

            // In the order AtmosNeighbours.Get counts them: north, east, south, west.
            Vector2Int[] steps = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
            for (int x = -size; x < size; x++)
            {
                for (int z = -size; z < size; z++)
                {
                    var coord = new TileCoord(context.Map.MapId, x, z);
                    Assert.IsTrue(simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info));

                    for (int direction = 0; direction < steps.Length; direction++)
                    {
                        var next = new TileCoord(context.Map.MapId, coord.Grid + steps[direction]);
                        int expected = simulation.TryGetCellIndex(next, out int index) ? index : AtmosNeighbours.Unlinked;
                        Assert.AreEqual(expected, info.Neighbours.Get(direction), $"{coord}, direction {direction}");
                    }
                }
            }
        }

        private static TileChunkRef CreateChunkRef(TileMap map, Vector2Int chunkKey)
        {
            return new TileChunkRef
            {
                MapId = map.MapId,
                ChunkKey = chunkKey,
                Origin = new Vector3(chunkKey.x * AtmosConstants.ChunkSize, 0, chunkKey.y * AtmosConstants.ChunkSize),
            };
        }
    }
}
