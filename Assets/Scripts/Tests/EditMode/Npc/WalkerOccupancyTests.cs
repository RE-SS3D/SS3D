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
            TileObjectSo tableSo = Furniture("TestTable", blocksWalkers: false);
            tableSo.blocksRollers = true;
            Place(context, tableSo, table);

            Assert.IsTrue(context.Query.TryGetOccupancy(context.Query.WorldToTile(counter), out TileOccupancy solid));
            Assert.IsTrue(solid.BlocksWalker, "a counter stops a walker");
            Assert.IsTrue(solid.BlocksRoller, "and a MULEbot");
            Assert.IsTrue(context.Query.TryGetOccupancy(context.Query.WorldToTile(table), out TileOccupancy open));
            Assert.IsFalse(open.BlocksWalker, "a walker goes under a table");
            Assert.IsTrue(open.BlocksRoller, "a MULEbot doesn't");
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

        // Guards: footprints are kept between asks, so each way one changes has to be noticed: a move, a part that moves by itself, a piece that goes.
        [Test]
        public void KeptFootprints_FollowAMoveAtOnce_AndAPartOrARemovalSoon()
        {
            GameObject locker = new("Locker");
            GameObject other = new("Crate");
            _objects.Add(locker);
            _objects.Add(other);
            BoxCollider body = locker.AddComponent<BoxCollider>();
            body.size = new Vector3(0.8f, 1.8f, 0.6f);
            other.AddComponent<BoxCollider>().size = Vector3.one * 0.6f;
            locker.transform.position = new Vector3(100f, 0f, 100f);
            other.transform.position = new Vector3(110f, 0f, 100f);
            Physics.SyncTransforms();
            NpcFootprints.Keeper keeper = new();
            List<Draggable> pieces = new() { locker.AddComponent<Draggable>(), other.AddComponent<Draggable>() };

            keeper.Refresh(pieces);
            Assert.IsTrue(keeper.Covers(new TileCoord(0, 100, 100)), "where it stands");
            Assert.IsTrue(keeper.Covers(new TileCoord(0, 110, 100)), "and the other one");

            // No sync here: whoever moves a piece seldom does one, and its colliders stay behind until the next physics step.
            locker.transform.position = new Vector3(103f, 0f, 100f);
            keeper.Refresh(pieces);
            Assert.IsFalse(keeper.Covers(new TileCoord(0, 100, 100)), "dragged away");
            Assert.IsTrue(keeper.Covers(new TileCoord(0, 103, 100)), "to here, at once");

            body.center = new Vector3(0f, 0f, 1f);
            Physics.SyncTransforms();
            for (int i = 0; i < NpcFootprints.Keeper.AsksPerRound; i++)
                keeper.Refresh(pieces);
            Assert.IsTrue(keeper.Covers(new TileCoord(0, 103, 101)), "a part of it moved, and was seen within a round");

            pieces.RemoveAt(0);
            keeper.Refresh(pieces);
            Assert.IsFalse(keeper.Covers(new TileCoord(0, 103, 101)), "gone");
            Assert.IsTrue(keeper.Covers(new TileCoord(0, 110, 100)), "the other one still stands");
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
