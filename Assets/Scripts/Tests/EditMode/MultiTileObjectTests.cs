using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// Tile objects wider than one cell (a 2×2 cryotube): the footprint turns with the model around the
    /// anchor cell, every cell holds the object, and removing it through any cell frees them all.
    /// </summary>
    public class MultiTileObjectTests
    {
        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void Cleanup()
        {
            foreach (GameObject go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        private static TileObjectSo Furniture(int width, int height, string name = "TestCryotube")
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, name);
            so.genericType = TileObjectGenericType.None;
            so.width = width;
            so.height = height;
            return so;
        }

        private static Vector2Int[] Offsets(TileObjectSo so, Direction dir) =>
            so.GetGridOffsetList(dir).OrderBy(o => o.x).ThenBy(o => o.y).ToArray();

        private static Vector2Int[] Sorted(params Vector2Int[] cells) =>
            cells.OrderBy(o => o.x).ThenBy(o => o.y).ToArray();

        [TestCase(Direction.North, 0, 0, -1, 0)]
        [TestCase(Direction.East, 0, 0, 0, 1)]
        [TestCase(Direction.South, 0, 0, 1, 0)]
        [TestCase(Direction.West, 0, 0, 0, -1)]
        public void Footprint_TurnsWithTheModel(Direction dir, int ax, int ay, int bx, int by)
        {
            CollectionAssert.AreEqual(Sorted(new Vector2Int(ax, ay), new Vector2Int(bx, by)), Offsets(Furniture(2, 1), dir));
        }

        [Test]
        public void Footprint_MatchesTheModelRotation_ForEveryCardinal()
        {
            TileObjectSo so = Furniture(2, 3);
            foreach (Direction dir in new[] { Direction.North, Direction.East, Direction.South, Direction.West })
            {
                // The model extends from the anchor cell toward its local -X and -Z.
                Quaternion rotation = Quaternion.Euler(0, TileHelper.GetRotationAngle(dir), 0);
                var expected = new List<Vector2Int>();
                for (int x = 0; x < so.width; x++)
                {
                    for (int z = 0; z < so.height; z++)
                    {
                        Vector3 world = rotation * new Vector3(-x, 0, -z);
                        expected.Add(new Vector2Int(Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z)));
                    }
                }

                CollectionAssert.AreEqual(Sorted(expected.ToArray()), Offsets(so, dir), dir.ToString());
            }
        }

        [Test]
        public void Footprint_Diagonal_IsTheAnchorOnce()
        {
            CollectionAssert.AreEqual(new[] { Vector2Int.zero }, Offsets(Furniture(2, 2), Direction.NorthEast));
        }

        [Test]
        public void Place_FillsEveryCell_AndNothingElse()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            Assert.True(context.Map.PlaceTileObject(Furniture(2, 2), Vector3.zero, Direction.North, true, false, false, out GameObject go));
            PlacedTileObject placed = go.GetComponent<PlacedTileObject>();

            foreach (Vector3 cell in new[] { new Vector3(0, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 0, -1), new Vector3(-1, 0, -1) })
            {
                Assert.True(context.Map.TryGetTileLocation(TileLayer.FurnitureBase, cell, out ITileLocation location), cell.ToString());
                Assert.True(location.TryGetPlacedObject(out PlacedTileObject there), cell.ToString());
                Assert.AreSame(placed, there, cell.ToString());
            }

            context.Map.TryGetTileLocation(TileLayer.FurnitureBase, new Vector3(1, 0, 0), out ITileLocation outside);
            Assert.True(outside.IsEmpty());
        }

        [Test]
        public void CanBuild_FailsWhenAnyFootprintCellIsTaken()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    TileMapTestUtilities.PlacePlenum(context, new Vector3(x, 0, z));

            TileObjectSo cryotube = Furniture(2, 2);
            Assert.True(context.Map.CanBuild(cryotube, Vector3.zero, Direction.North, false), "Free footprint");

            Assert.True(context.Map.PlaceTileObject(Furniture(1, 1, "TestChair"), new Vector3(-1, 0, -1), Direction.North,
                true, false, false, out _));

            Assert.False(context.Map.CanBuild(cryotube, Vector3.zero, Direction.North, false), "Far corner is taken");
            Assert.True(context.Map.CanBuild(cryotube, Vector3.zero, Direction.South, false), "Turned the other way it fits");
        }

        [TestCase(0, 0)]
        [TestCase(-1, -1)]
        public void Clear_ThroughAnyCell_FreesTheWholeFootprint(int x, int z)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            Assert.True(context.Map.PlaceTileObject(Furniture(2, 2), Vector3.zero, Direction.North, true, false, false, out _));

            context.Map.ClearTileObject(new Vector3(x, 0, z), TileLayer.FurnitureBase, Direction.North);

            AssertFootprintEmpty(context.Map);
        }

        [Test]
        public void Clear_CascadeFromOneCell_FreesTheWholeFootprint()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            foreach (Vector3 cell in new[] { new Vector3(0, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 0, -1), new Vector3(-1, 0, -1) })
                TileMapTestUtilities.PlacePlenum(context, cell);
            Assert.True(context.Map.PlaceTileObject(Furniture(2, 2), Vector3.zero, Direction.North, true, false, false, out _));

            // Pulling the plenum under one corner takes the object on it, and so every cell it covered.
            context.Map.ClearTileObject(new Vector3(-1, 0, 0), TileLayer.Plenum, Direction.North);

            AssertFootprintEmpty(context.Map);
        }

        [Test]
        public void Save_WritesTheObjectOnceAtItsAnchor()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            // Anchor on a chunk edge so the footprint spans four chunks.
            Assert.True(context.Map.PlaceTileObject(Furniture(2, 2), new Vector3(16, 0, 16), Direction.North, true, false, false, out _));

            SavedTileMap saved = context.Map.Save();
            ISavedTileLocation[] tiles = saved.savedChunkList.SelectMany(chunk => chunk.savedTiles).ToArray();

            Assert.That(tiles, Has.None.Null, "Footprint cells other than the anchor are skipped, not saved as null");
            SavedPlacedTileObject[] objects = tiles.SelectMany(tile => tile.GetPlacedObjects()).ToArray();
            Assert.AreEqual(1, objects.Length);
        }

        [Test]
        public void DragStride_KeepsCopiesOneFootprintApart()
        {
            TileObjectSo cryotube = Furniture(2, 2);
            Vector2Int start = new(3, 3);

            Assert.True(MapEditorPlacementRules.IsOnFootprintStride(cryotube, Direction.North, start, new Vector2Int(3, 3)));
            Assert.False(MapEditorPlacementRules.IsOnFootprintStride(cryotube, Direction.North, start, new Vector2Int(4, 3)));
            Assert.True(MapEditorPlacementRules.IsOnFootprintStride(cryotube, Direction.North, start, new Vector2Int(5, 3)));
            Assert.True(MapEditorPlacementRules.IsOnFootprintStride(cryotube, Direction.North, start, new Vector2Int(1, 5)));
            Assert.False(MapEditorPlacementRules.IsOnFootprintStride(cryotube, Direction.North, start, new Vector2Int(1, 4)));

            TileObjectSo bench = Furniture(2, 1);
            Assert.True(MapEditorPlacementRules.IsOnFootprintStride(bench, Direction.North, start, new Vector2Int(3, 4)), "1 deep: every row");
            Assert.False(MapEditorPlacementRules.IsOnFootprintStride(bench, Direction.East, start, new Vector2Int(3, 4)), "Turned: 2 deep");
            Assert.True(MapEditorPlacementRules.IsOnFootprintStride(Furniture(1, 1), Direction.North, start, new Vector2Int(4, 3)));
        }

        private static void AssertFootprintEmpty(TileMap map)
        {
            foreach (Vector3 cell in new[] { new Vector3(0, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 0, -1), new Vector3(-1, 0, -1) })
            {
                map.TryGetTileLocation(TileLayer.FurnitureBase, cell, out ITileLocation location);
                Assert.True(location.IsEmpty(), $"{cell} still holds the object");
            }
        }
    }
}
