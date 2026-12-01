using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.Connections.AdjacencyTypes;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// A two-tile door: walls at either end join it and give it a wall cap, the cells in front and behind either
    /// tile count as its front and back, and opening it changes the state of both tiles.
    /// Facing North at (5, 5) the door covers (5, 5) and (4, 5): its right is (6, 5), its left (3, 5).
    /// </summary>
    public class WideDoorTests : EditModeTest
    {
        private static readonly Vector2Int Anchor = new(5, 5);

        [Test]
        public void SideAndFrontChecks_SeeEveryTileOfTheDoor()
        {
            PlacedTileObject door = CreateWideDoor(Anchor, Direction.North);

            Assert.IsTrue(CreateWall(new Vector2Int(6, 5)).IsOnRight(door), "Beside the anchor");
            Assert.IsTrue(CreateWall(new Vector2Int(3, 5)).IsOnLeft(door), "Beside the far tile");
            Assert.IsFalse(CreateWall(new Vector2Int(3, 5)).IsOnRight(door));
            Assert.IsTrue(CreateWall(new Vector2Int(4, 6)).IsInFront(door), "In front of the far tile");
            Assert.IsTrue(CreateWall(new Vector2Int(4, 4)).IsBehind(door), "Behind the far tile");
            Assert.IsFalse(CreateWall(new Vector2Int(2, 5)).IsOnLeft(door), "Two tiles past the end");
        }

        [Test]
        public void WallAtTheFarEnd_JoinsTheDoor()
        {
            TileMap map = CreateMap();
            PlacedTileObject door = CreateWideDoor(Anchor, Direction.North);
            RegisterDoor(map, door);
            PlacedTileObject wall = CreateWall(new Vector2Int(3, 5));
            Register(map, wall);

            Assert.IsTrue(new WallConnectionRule(map).IsConnected(wall, door));
        }

        [Test]
        public void WallInFrontOfTheFarTile_DoesNotJoinAWallBesideIt()
        {
            TileMap map = CreateMap();
            PlacedTileObject door = CreateWideDoor(Anchor, Direction.North);
            RegisterDoor(map, door);
            PlacedTileObject endWall = CreateWall(new Vector2Int(3, 5));
            Register(map, endWall);
            PlacedTileObject frontWall = CreateWall(new Vector2Int(4, 6));
            Register(map, frontWall);

            // Diagonal neighbours: the end wall runs along the door, not to the wall in front of it
            // (the single door's guard, now at the far end too).
            Assert.IsFalse(new WallConnectionRule(map).IsConnected(endWall, frontWall));
        }

        [TestCase(Direction.North, 6, 5, 3, 5, Direction.East, Direction.West)]
        [TestCase(Direction.East, 5, 4, 5, 7, Direction.South, Direction.North)]
        public void DoorAdjacency_FindsTheWallAtEachEnd(Direction facing, int ax, int az, int bx, int bz,
            Direction towardA, Direction towardB)
        {
            TileMap map = CreateMap();
            PlacedTileObject door = CreateWideDoor(Anchor, facing);
            RegisterDoor(map, door);
            Register(map, CreateWall(new Vector2Int(ax, az)));
            Register(map, CreateWall(new Vector2Int(bx, bz)));

            AdjacencyMap adjacency = AdjacencyEngine.ComputeAdjacencyMap(door, new DoorConnectionRule(), map);

            Assert.IsTrue(adjacency.HasConnection(towardA), towardA + " end");
            Assert.IsTrue(adjacency.HasConnection(towardB), towardB + " end");
            Assert.IsFalse(adjacency.HasConnection(TileHelper.GetOpposite(facing)), "Nothing behind");
        }

        [Test]
        public void Neighbours_IncludeWhatSurroundsEveryTile()
        {
            TileMap map = CreateMap();
            PlacedTileObject door = CreateWideDoor(Anchor, Direction.North);
            RegisterDoor(map, door);
            PlacedTileObject farWall = CreateWall(new Vector2Int(3, 5));
            Register(map, farWall);
            PlacedTileObject nearWall = CreateWall(new Vector2Int(6, 5));
            Register(map, nearWall);

            List<PlacedTileObject> neighbours = TileFootprint.NeighbourObjects(map, door);

            CollectionAssert.Contains(neighbours, farWall);
            CollectionAssert.Contains(neighbours, nearWall);
            CollectionAssert.DoesNotContain(neighbours, door, "The door is not its own neighbour");
            Assert.AreEqual(2, neighbours.Count);
        }

        [Test]
        public void StateChange_ReachesEveryTile()
        {
            TileMap map = CreateMap();
            PlacedTileObject door = CreateWideDoor(Anchor, Direction.North);
            var observer = new StateRecorder();
            map.RegisterMutationObserver(observer);

            TileFootprint.NotifyStateChanged(map, door);

            CollectionAssert.AreEquivalent(
                new[] { new TileCoord(map.MapId, 5, 5), new TileCoord(map.MapId, 4, 5) },
                observer.Changed);
        }

        [Test]
        public void PlaceAndClearThroughTheFarTile_ReachEveryTile()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            TileObjectSo door = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "TestWideDoor");
            door.genericType = TileObjectGenericType.Door;
            door.width = 2;
            var observer = new StateRecorder();
            context.Map.RegisterMutationObserver(observer);
            TileCoord anchor = new(context.Map.MapId, 5, 5);
            TileCoord far = new(context.Map.MapId, 4, 5);

            Assert.IsTrue(context.Map.PlaceTileObject(door, new Vector3(5, 0, 5), Direction.North, true, false, true, out _));
            CollectionAssert.Contains(observer.Touched, far, "Atmos must see the far tile sealed as soon as the door is placed");

            observer.Touched.Clear();
            context.Map.ClearTileObject(new Vector3(4, 0, 5), TileLayer.Turf, Direction.North);
            CollectionAssert.Contains(observer.Touched, anchor, "Cleared through the far tile, the anchor tile opens too");
            context.Map.TryGetTileLocation(TileLayer.Turf, new Vector3(5, 0, 5), out ITileLocation anchorLocation);
            Assert.IsTrue(ReferenceEquals(((SingleTileLocation)anchorLocation).PlacedObject, null));
        }

        private sealed class StateRecorder : ITileMutationObserver
        {
            public readonly List<TileCoord> Changed = new();
            /// <summary>Every cell any notification named: placed, cleared or changed.</summary>
            public readonly List<TileCoord> Touched = new();
            public void OnTilePlaced(ITileOccupant occupant, TileCoord coord) => Touched.Add(coord);
            public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer) => Touched.Add(coord);
            public void OnChunkCreated(TileChunkRef chunk) { }

            public void OnTileStateChanged(TileCoord coord)
            {
                Changed.Add(coord);
                Touched.Add(coord);
            }
        }

        private TileMap CreateMap()
        {
            TileMap map = TileMap.Create("WideDoorTests");
            instantiated.Add(map.gameObject);
            return map;
        }

        private PlacedTileObject CreateWideDoor(Vector2Int origin, Direction direction)
        {
            PlacedTileObject placed = CreateBare(TileObjectGenericType.Door, origin, direction);
            placed.tileObjectSO.width = 2;
            placed.gameObject.AddComponent<DoorAdjacencyConnector>();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            return placed;
        }

        private PlacedTileObject CreateWall(Vector2Int origin)
        {
            PlacedTileObject placed = CreateBare(TileObjectGenericType.Wall, origin, Direction.North);
            placed.gameObject.AddComponent<WallAdjacencyConnector>();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            return placed;
        }

        private PlacedTileObject CreateBare(TileObjectGenericType type, Vector2Int origin, Direction direction)
        {
            CreateGameObject(out GameObject _, out PlacedTileObject placed);
            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = type;
            so.specificType = TileObjectSpecificType.Steel;
            so.layer = TileLayer.Turf;
            SetPrivateField(placed, "_tileObjectSo", so);
            SetPrivateField(placed, "_worldOrigin", origin);
            SetPrivateField(placed, "_dir", direction);
            placed.transform.position = new Vector3(origin.x, 0, origin.y);
            return placed;
        }

        private static void RegisterDoor(TileMap map, PlacedTileObject door)
        {
            foreach (Vector2Int offset in door.GridOffsetList)
            {
                Vector3 cell = new(door.WorldOrigin.x + offset.x, 0, door.WorldOrigin.y + offset.y);
                map.GetOrCreateTileLocation(TileLayer.Turf, cell).AddPlacedObject(door, Direction.North);
            }

            door.transform.SetParent(map.transform);
        }

        private static void Register(TileMap map, PlacedTileObject placed)
        {
            map.GetOrCreateTileLocation(TileLayer.Turf, placed.transform.position).AddPlacedObject(placed, Direction.North);
            placed.transform.SetParent(map.transform);
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(field, $"Field {fieldName} not found on {target.GetType().Name}");
            field.SetValue(target, value);
        }
    }
}
