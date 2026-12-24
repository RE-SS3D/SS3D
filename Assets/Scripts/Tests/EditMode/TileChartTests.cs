using EditorTests;
using NUnit.Framework;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>The plane that holds every map's tiles: no two share a place, and a tile keeps its place while its shuttle flies.</summary>
    public sealed class TileChartTests
    {
        private const int First = 4;
        private const int Second = 9;

        private readonly List<GameObject> _created = new();
        private TileMapRegistry _maps;
        private TileMap _station;

        [SetUp]
        public void SetUp()
        {
            _maps = new TileMapRegistry();
            _station = AddMap(TileMapRegistry.StationId);
            Build(_station, 0, 0);
            Build(_station, 20, -20);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject obj in _created)
            {
                if (obj != null)
                    Object.DestroyImmediate(obj);
            }

            _created.Clear();
        }

        [Test]
        public void ABox_OnATurnedMap_IsWideEnoughBothWays()
        {
            GameObject root = new("Shuttle");
            _created.Add(root);
            root.transform.SetPositionAndRotation(new Vector3(10f, 0f, 5f), Quaternion.Euler(0f, 45f, 0f));
            MapFrame frame = new(root.transform);
            Bounds box = new(new Vector3(2f, 1f, 0f), new Vector3(4f, 2f, 1f));

            Bounds world = frame.ToWorld(box);
            Bounds back = frame.ToMap(world);

            Assert.IsTrue(world.Contains(frame.ToWorld(new Vector3(3.99f, 1f, 0.49f))));
            Assert.IsTrue(back.Contains(box.min) && back.Contains(box.max));
            Assert.AreEqual(2f, world.size.y, 1e-4f, "a map only turns about the vertical");
            Assert.AreEqual(box, default(MapFrame).ToWorld(box));
        }

        [Test]
        public void WithoutShuttles_TheChartIsTheStation()
        {
            Assert.AreEqual(int.MaxValue, _maps.Chart.Edge);
            Assert.AreEqual(new Vector3(500.5f, 0f, -3f), _maps.Chart.Place(TileMapRegistry.StationId, new Vector3(500.5f, 0f, -3f)));
        }

        [Test]
        public void Shuttles_LieRightOfTheStation_ApartFromEachOther()
        {
            Build(AddMap(Second), -5, 3);
            Build(AddMap(First), 0, 0);

            IReadOnlyList<TileChart.Block> blocks = _maps.Chart.Blocks;
            Assert.AreEqual(2, blocks.Count);
            Assert.AreEqual(First, blocks[0].MapId);
            Assert.IsFalse(blocks[0].Tiles.Overlaps(blocks[1].Tiles));
            foreach (TileChart.Block block in blocks)
            {
                Assert.AreEqual(Vector2Int.zero, new Vector2Int(block.Offset.x % TileConstants.ChunkSize, block.Offset.y % TileConstants.ChunkSize), "whole chunks");
                Assert.GreaterOrEqual(block.Tiles.xMin, 32 + TileConstants.ChunkSize, "past the station and an empty chunk");
                Assert.Greater(block.Tiles.xMin, _maps.Chart.Edge);
            }

            Vector3 placed = _maps.Chart.Place(Second, new Vector3(-5f, 0f, 3f));
            Assert.IsTrue(blocks[1].Tiles.Contains(new Vector2Int((int)placed.x, (int)placed.z)));
        }

        [Test]
        public void ItsLayout_ChangesWithTheMapsBounds_NotWithFlightOrTiles()
        {
            TileMap shuttle = AddMap(First);
            Build(shuttle, 0, 0);
            int version = _maps.Chart.Version;

            shuttle.Frame.Root.SetPositionAndRotation(new Vector3(-7f, 0f, 90f), Quaternion.Euler(0f, 200f, 0f));
            Build(shuttle, 1, 0);
            Build(_station, 1, 0);
            Assert.AreEqual(version, _maps.Chart.Version);

            Build(_station, 40, 0);
            int grown = _maps.Chart.Version;
            Assert.AreNotEqual(version, grown);

            _maps.Remove(First);
            Assert.AreNotEqual(grown, _maps.Chart.Version);
            Assert.IsFalse(_maps.Chart.TryGetOffset(First, out _));
        }

        [Test]
        public void StationSpace_WhereTheBlocksAre_IsNowhere()
        {
            Build(AddMap(First), 0, 0);
            RectInt block = _maps.Chart.Blocks[0].Tiles;

            Vector3 placed = _maps.Chart.Place(TileMapRegistry.StationId, new Vector3(block.xMin + 2f, 0f, block.yMin + 2f));
            Assert.IsFalse(block.Contains(new Vector2Int((int)placed.x, (int)placed.z)), "it would read the shuttle's air");
            Assert.IsFalse(_maps.Chart.TryPlaceChunk(TileMapRegistry.StationId, block.min, out _));
            Assert.IsFalse(_maps.Chart.TryPlaceChunk(First, new Vector2Int(64, 0), out _), "a chunk its map doesn't have");
        }

        private TileMap AddMap(int id)
        {
            MapFrame frame = default;
            if (id != TileMapRegistry.StationId)
            {
                GameObject root = new("ShuttleRoot");
                _created.Add(root);
                root.transform.SetPositionAndRotation(new Vector3(100.25f, 0f, -40.5f), Quaternion.Euler(0f, 33f, 0f));
                frame = new MapFrame(root.transform);
            }

            TileMap map = TileMap.Create($"map{id}", id, frame);
            _created.Add(map.gameObject);
            _maps.Add(map);
            return map;
        }

        private void Build(TileMap map, int x, int z)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Plenum, "TestPlenum");
            Assert.IsTrue(map.PlaceTileObject(so, new Vector3(x, 0f, z), Direction.North, true, false, false, out GameObject placed));
            _created.Add(placed);
        }
    }
}
