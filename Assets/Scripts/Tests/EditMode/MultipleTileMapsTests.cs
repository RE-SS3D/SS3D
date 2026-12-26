using EditorTests;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A shuttle is a tile map of its own beside the station's: the same coordinates on the two are two tiles, and its
    /// objects stand where its root is, turned with it.
    /// </summary>
    public sealed class MultipleTileMapsTests
    {
        private const int ShuttleId = 4;

        private static readonly Vector3 Cell = new(3f, 0f, 5f);
        private static readonly TileCoord StationCell = new(TileMapRegistry.StationId, 3, 5);
        private static readonly TileCoord ShuttleCell = new(ShuttleId, 3, 5);

        private readonly List<Object> _created = new();
        private TileMapRegistry _maps;
        private Transform _root;
        private TileMap _station;
        private TileMap _shuttle;
        private TileQueryService _query;

        [SetUp]
        public void SetUp()
        {
            _root = Track(new GameObject("ShuttleRoot")).transform;
            _root.SetPositionAndRotation(new Vector3(100.25f, 0f, -40.5f), Quaternion.Euler(0f, 33f, 0f));
            _station = Track(TileMap.Create("station").gameObject).GetComponent<TileMap>();
            _shuttle = Track(TileMap.Create("shuttle", ShuttleId, new MapFrame(_root)).gameObject).GetComponent<TileMap>();

            _maps = new TileMapRegistry();
            _maps.Add(_station);
            _maps.Add(_shuttle);
            _query = new TileQueryService(_station, _maps);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object obj in _created)
            {
                if (obj != null)
                    Object.DestroyImmediate(obj);
            }

            _created.Clear();
        }

        [Test]
        public void SameCoordinates_AreTwoTiles()
        {
            var stationSeen = new TileMapTestUtilities.RecordingMutationObserver();
            var shuttleSeen = new TileMapTestUtilities.RecordingMutationObserver();
            _station.RegisterMutationObserver(stationSeen);
            _shuttle.RegisterMutationObserver(shuttleSeen);

            PlacedTileObject onShuttle = Place(_shuttle, Cell);

            Assert.IsFalse(Occupied(StationCell), "the station sees the shuttle's tile");
            Assert.IsTrue(Occupied(ShuttleCell));
            Assert.AreEqual(0, stationSeen.PlacedCount);
            Assert.AreEqual(ShuttleCell, shuttleSeen.LastPlacedCoord);

            PlacedTileObject onStation = Place(_station, Cell);
            Assert.AreSame(onStation, Occupant(StationCell));
            Assert.AreSame(onShuttle, Occupant(ShuttleCell));

            _station.ClearTileObject(Cell, TileLayer.Plenum, Direction.North);
            Assert.IsFalse(Occupied(StationCell));
            Assert.IsTrue(Occupied(ShuttleCell), "clearing the station's tile took the shuttle's");
        }

        /// <summary>What is kept until a tile changes compares the version: one that went back could match an old one.</summary>
        [Test]
        public void TheStructureVersion_OnlyGoesUp_AlsoWhenAMapGoes()
        {
            Place(_station, Cell);
            Place(_shuttle, Cell);
            int before = _maps.StructureVersion;

            _maps.Remove(ShuttleId);
            int gone = _maps.StructureVersion;
            _maps.Add(_shuttle);

            Assert.Greater(gone, before);
            Assert.GreaterOrEqual(_maps.StructureVersion, gone);
        }

        [Test]
        public void ShuttleTile_StandsInTheRootsFrame()
        {
            PlacedTileObject placed = Place(_shuttle, Cell);

            Assert.AreSame(_root, placed.transform.parent);
            AssertNear(_root.TransformPoint(Cell), placed.transform.position);
            Assert.Less(Quaternion.Angle(_root.rotation, placed.transform.rotation), 0.05f);
            Assert.AreEqual(new Vector2Int(3, 5), placed.WorldOrigin);
            Assert.AreEqual(ShuttleId, placed.MapId);
        }

        [Test]
        public void MovingTheRoot_KeepsEveryTileWhereItIsOnTheMap()
        {
            PlacedTileObject placed = Place(_shuttle, Cell);
            _root.SetPositionAndRotation(new Vector3(-7.3f, 0f, 512.8f), Quaternion.Euler(0f, 201f, 0f));

            Assert.AreSame(placed, Occupant(ShuttleCell));
            Assert.AreEqual(ShuttleCell, _query.WorldToTile(placed.transform.position, ShuttleId));
            AssertNear(placed.transform.position, _query.TileToWorld(ShuttleCell));
        }

        [Test]
        public void StationPositions_AreExactlyTheWorlds()
        {
            var odd = new Vector3(1234.567f, 0.123f, -98.7654f);

            Assert.IsTrue(_station.Frame.ToMap(odd).Equals(odd));
            Assert.IsTrue(_station.Frame.ToWorld(odd).Equals(odd));
            Assert.IsTrue(_query.TileToWorld(StationCell).Equals(Cell));
            Assert.IsTrue(Place(_station, Cell).transform.position.Equals(Cell));
        }

        [Test]
        public void UnknownMap_AnswersNothing()
        {
            Place(_station, Cell);

            Assert.IsFalse(Occupied(new TileCoord(9, 3, 5)));
            Assert.IsFalse(_query.TryGetOccupancy(new TileCoord(9, 3, 5), out _));
        }

        [Test]
        public void WorldPosition_FindsTheGridUnderIt()
        {
            Place(_shuttle, Cell);
            Vector3 onDeck = _root.TransformPoint(Cell + new Vector3(0.3f, 1f, -0.3f));
            Vector3 besideDeck = _root.TransformPoint(Cell + new Vector3(2f, 0f, 0f));

            Assert.AreEqual(ShuttleCell, _query.WorldToTile(onDeck));
            Assert.AreEqual(TileCoord.At(besideDeck, TileMapRegistry.StationId), _query.WorldToTile(besideDeck),
                "a tile the shuttle has no plating on is the station's");
            Assert.AreEqual(StationCell, _query.WorldToTile(Cell), "the shuttle's coordinates aren't world positions");
        }

        [Test]
        public void Hull_IsThePlating_AndAHoleInItIsNoFloor()
        {
            GridHull hull = new(default);
            hull.SetMap(_shuttle);
            Place(_shuttle, new Vector3(3f, 0f, 5f));
            Place(_shuttle, new Vector3(5f, 0f, 5f));

            Assert.IsTrue(hull.HasFloor(new Vector3(3.4f, 1f, 4.6f)));
            Assert.IsFalse(hull.HasFloor(new Vector3(4f, 0f, 5f)), "the hole between the two");
            Assert.AreEqual(0f, hull.DistanceTo(new Vector3(4f, 0f, 5f)));
            Assert.AreEqual(10f, hull.DistanceTo(new Vector3(-7.5f, 0f, 5f)), 1e-4f);
            Assert.AreEqual(10f, hull.DistanceTo(new Vector3(15.5f, 0f, 5f)), 1e-4f);

            // It grows as it is built on.
            Place(_shuttle, new Vector3(20f, 0f, 5f));
            Assert.AreEqual(0f, hull.DistanceTo(new Vector3(15.5f, 0f, 5f)));
        }

        [Test]
        public void SolidDeck_IsFloorWithoutTiles()
        {
            GridHull hull = new(new Rect(-7f, -7f, 14f, 14f));
            hull.SetMap(_shuttle);

            Assert.IsTrue(hull.HasFloor(new Vector3(-6.9f, 0f, 6.9f)));
            Assert.IsFalse(hull.HasFloor(new Vector3(7.1f, 0f, 0f)));
            Assert.AreEqual(5f, hull.DistanceTo(new Vector3(10f, 0f, 11f)), 1e-4f);
        }

        [Test]
        public void BuiltPart_IsOnTheMapItHangsUnder()
        {
            Transform mount = Track(new GameObject("Mount")).transform;
            Assert.IsFalse(_maps.TryGetHolding(mount, out _));

            mount.SetParent(_root);
            Assert.IsTrue(_maps.TryGetHolding(mount, out TileMap holding), "no plating has arrived yet, but its parent says enough");
            Assert.AreSame(_shuttle, holding);
        }

        [Test]
        public void MapPosition_IsTheCellOnATurnedMap()
        {
            PlacedTileObject placed = Place(_shuttle, Cell);
            var odd = new Vector3(12.34f, 0.5f, -6.78f);

            Assert.AreEqual(Cell, TileFootprint.MapPosition(_shuttle, placed.transform.position));
            Assert.IsTrue(TileFootprint.MapPosition(_station, odd).Equals(odd));
        }

        [Test]
        public void ShuttleItem_IsKeptInMapCoordinates()
        {
            // An item with no NetworkObject reports itself to the TileSubSystem, which isn't here either.
            LogAssert.ignoreFailingMessages = true;
            var at = new Vector3(3.25f, 0.5f, 5.1f);
            ItemObjectSo so = CreateItemSo("TestCrate");
            GameObject item = Track(new GameObject(so.NameString));
            _shuttle.PlaceItemObject(at, Quaternion.identity, so, item);

            AssertNear(_root.TransformPoint(at), item.transform.position);

            _root.position += new Vector3(60f, 0f, 9f);
            Assert.IsFalse(_station.ClearItemObject(at, so));
            Assert.IsTrue(_shuttle.ClearItemObject(at, so), "the shuttle lost its item when it moved");
        }

        [Test]
        public void ClientObject_WaitsForTheMapItNames()
        {
            const int lateId = 7;
            Transform lateRoot = Track(new GameObject("LateRoot")).transform;
            TileMap server = Track(TileMap.Create("late, server's", lateId, new MapFrame(lateRoot)).gameObject).GetComponent<TileMap>();
            PlacedTileObject placed = Place(server, Cell);

            _maps.AddClientPlaced(placed);
            Assert.IsFalse(Occupied(StationCell), "a shuttle's tile went into the station");
            Assert.IsFalse(Occupied(ShuttleCell));

            TileMap client = Track(TileMap.Create("late, client's", lateId, new MapFrame(lateRoot)).gameObject).GetComponent<TileMap>();
            _maps.Add(client);
            _maps.FlushClientPlaced(client);
            Assert.AreSame(placed, Occupant(new TileCoord(lateId, 3, 5)));

            _maps.RemoveClientPlaced(placed);
            Assert.IsFalse(Occupied(new TileCoord(lateId, 3, 5)));
        }

        [Test]
        public void TakenId_IsRefused()
        {
            TileMap other = Track(TileMap.Create("other", ShuttleId).gameObject).GetComponent<TileMap>();

            Assert.Throws<InvalidOperationException>(() => _maps.Add(other));
            _maps.Remove(ShuttleId);
            Assert.DoesNotThrow(() => _maps.Add(other));
        }

        private PlacedTileObject Place(TileMap map, Vector3 position)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Plenum, "TestPlenum");
            Assert.IsTrue(map.PlaceTileObject(so, position, Direction.North, true, false, false, out GameObject placed));
            Track(placed);
            return placed.GetComponent<PlacedTileObject>();
        }

        private bool Occupied(TileCoord coord) => _query.TryGetOccupant(coord, TileLayer.Plenum, Direction.North, out _);

        private PlacedTileObject Occupant(TileCoord coord)
        {
            Assert.IsTrue(_query.TryGetOccupant(coord, TileLayer.Plenum, Direction.North, out ITileOccupant occupant), $"nothing at {coord}");
            return (PlacedTileObject)occupant;
        }

        private static void AssertNear(Vector3 expected, Vector3 actual) =>
            Assert.Less(Vector3.Distance(expected, actual), 0.001f, $"expected {expected}, got {actual}");

        private ItemObjectSo CreateItemSo(string name)
        {
            ObjectAssetReference prefabRef = Track(ScriptableObject.CreateInstance<ObjectAssetReference>());
            prefabRef.name = name;
            ItemObjectSo so = Track(ScriptableObject.CreateInstance<ItemObjectSo>());
            so.PrefabAsset = prefabRef;
            return so;
        }

        private T Track<T>(T obj) where T : Object
        {
            _created.Add(obj);
            return obj;
        }
    }
}
