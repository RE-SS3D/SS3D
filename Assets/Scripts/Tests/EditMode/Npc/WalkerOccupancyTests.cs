using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Npc
{
    /// <summary>
    /// Walkers and furniture (npcs.md §8): <see cref="TileObjectSo.blocksWalkers"/> furniture blocks the tile, except a
    /// Draggable piece, which the NPCs read from where it stands; and a diagonal step needs both tiles beside it.
    /// </summary>
    public class WalkerOccupancyTests
    {
        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void Cleanup()
        {
            foreach (GameObject go in _objects)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }

            _objects.Clear();
        }

        [Test]
        public void SolidFurnitureBlocksWalkers_ATableDoesNot()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            Vector3 counter = Vector3.zero;
            Vector3 table = new(2, 0, 0);
            TileMapTestUtilities.PlacePlenum(context, counter);
            TileMapTestUtilities.PlacePlenum(context, table);
            Place(context, Furniture("TestCounter", blocksWalkers: true), counter);
            Place(context, Furniture("TestTable", blocksWalkers: false), table);

            Assert.IsTrue(context.Query.TryGetOccupancy(context.Query.WorldToTile(counter), out TileOccupancy solid));
            Assert.IsTrue(solid.BlocksWalker, "a counter stops a walker");
            Assert.IsTrue(context.Query.TryGetOccupancy(context.Query.WorldToTile(table), out TileOccupancy open));
            Assert.IsFalse(open.BlocksWalker, "a walker goes under a table");
        }

        [Test]
        public void ADraggablePieceIsLeftToTheFootprints()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Vector3.zero);
            GameObject placed = Place(context, Furniture("TestLocker", blocksWalkers: true), Vector3.zero);
            placed.AddComponent<Draggable>();

            Assert.IsTrue(context.Query.TryGetOccupancy(context.Query.WorldToTile(Vector3.zero), out TileOccupancy occupancy));
            Assert.IsFalse(occupancy.BlocksWalker, "a dragged locker may stand elsewhere: NpcFootprints reads it");
        }

        [Test]
        public void ADiagonalStepNeedsBothSidesFree()
        {
            OpenFloor area = new();
            Vector2Int from = Vector2Int.zero;
            Vector2Int to = new(1, 1);
            Assert.IsTrue(NpcLocalStep.CanStep(area, from, to), "open floor");

            area.Blocked.Add(new Vector2Int(1, 0));
            Assert.IsFalse(NpcLocalStep.CanStep(area, from, to), "one side blocked: no cutting the corner");
            Assert.IsTrue(NpcLocalStep.CanStep(area, from, new Vector2Int(0, 1)), "straight steps still go");
        }

        private static TileObjectSo Furniture(string name, bool blocksWalkers)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, name);
            so.blocksWalkers = blocksWalkers;
            return so;
        }

        private static GameObject Place(TileMapTestUtilities.MapContext context, TileObjectSo so, Vector3 position)
        {
            Assert.IsTrue(context.Map.PlaceTileObject(so, position, Direction.North, true, false, false, out GameObject go));
            return go;
        }

        private sealed class OpenFloor : INpcArea
        {
            public HashSet<Vector2Int> Blocked { get; } = new();

            public bool CanStand(Vector2Int cell) => !Blocked.Contains(cell);

            public bool IsDoor(Vector2Int cell) => false;
        }
    }
}
