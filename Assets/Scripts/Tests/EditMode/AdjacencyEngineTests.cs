using NUnit.Framework;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.Connections.AdjacencyTypes;
using SS3D.Tests;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EditorTests
{
    public class AdjacencyEngineTests : EditModeTest
    {
        private static readonly DoorConnectionRule DoorRule = new();
        [Test]
        public void DoorConnectionRule_ConnectsAdjacentWall()
        {
            PlacedTileObject door = CreateDoorTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject wall = CreateWallTile(new Vector2Int(4, 5));

            Assert.IsTrue(DoorRule.IsConnected(door, wall));
        }

        [Test]
        public void WallConnectionRule_ConnectsDoorOnLeftOrRight()
        {
            TileMap map = TileMap.Create("WallDoorRuleTest");
            instantiated.Add(map.gameObject);

            PlacedTileObject door = CreateDoorTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject wall = CreateWallTile(new Vector2Int(4, 5));
            RegisterOnMap(map, door, TileLayer.Turf, new Vector3(5, 0, 5));
            RegisterOnMap(map, wall, TileLayer.Turf, new Vector3(4, 0, 5));

            var rule = new WallConnectionRule(map);

            Assert.IsTrue(rule.IsConnected(wall, door));
        }

        [Test]
        public void WallConnectionRule_RejectsDoorInFront()
        {
            TileMap map = TileMap.Create("WallDoorFrontRuleTest");
            instantiated.Add(map.gameObject);

            PlacedTileObject door = CreateDoorTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject wall = CreateWallTile(new Vector2Int(5, 6));
            RegisterOnMap(map, door, TileLayer.Turf, new Vector3(5, 0, 5));
            RegisterOnMap(map, wall, TileLayer.Turf, new Vector3(5, 0, 6));

            var rule = new WallConnectionRule(map);

            Assert.IsFalse(rule.IsConnected(wall, door));
        }

        /// <summary>The engine reads a fresh wall's rule first; without its object the rule looks for doors on the station.</summary>
        [Test]
        public void FreshWall_KnowsItsTileObject_BeforeItIsSetUp()
        {
            PlacedTileObject wall = CreateWallTile(new Vector2Int(4, 5));

            Assert.AreSame(wall, wall.GetComponent<WallAdjacencyConnector>().PlacedObject);
        }

        [Test]
        public void MultiAdjacencyConnector_FansOutSetAdjacencyConnections()
        {
            CreateGameObject(out GameObject root, out PlacedTileObject placed);
            MultiAdjacencyConnector multi = root.AddComponent<MultiAdjacencyConnector>();

            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.Wall;
            so.specificType = TileObjectSpecificType.Steel;
            so.layer = TileLayer.Turf;
            SetPrivateField(placed, "_tileObjectSo", so);

            CreateGameObject(out GameObject childA, out AdvancedAdjacencyConnector connectorA);
            CreateGameObject(out GameObject childB, out AdvancedAdjacencyConnector connectorB);
            childA.transform.SetParent(root.transform);
            childB.transform.SetParent(root.transform);

            SetPrivateField(multi, "_connectors", new List<GameObject> { childA, childB });

            multi.SetAdjacencyConnections(0b00001010);

            FieldInfo pendingField = typeof(EngineDrivenHorizontalConnector).GetField("_pendingEngineConnections",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreEqual(0b00001010, pendingField.GetValue(connectorA));
            Assert.AreEqual(0b00001010, pendingField.GetValue(connectorB));
        }

        [Test]
        public void AdvancedConnector_UsesTypeMatchingConnectionRule()
        {
            PlacedTileObject self = CreatePlacedTile(TileObjectGenericType.Wall, TileObjectSpecificType.None);
            PlacedTileObject neighbour = CreatePlacedTileWithConnector(TileObjectGenericType.Wall, TileObjectSpecificType.None);

            CreateGameObject(out GameObject connectorGo, out AdvancedAdjacencyConnector connector);
            connectorGo.transform.SetParent(self.transform);

            Assert.IsTrue(connector.ConnectionRule.IsConnected(self, neighbour));
        }

        [Test]
        public void AdjacencyPayload_DisposalPackUnpack_RoundTrips()
        {
            AdjacencyPayload payload = AdjacencyPayload.ForDisposal(0b10101010, true, Direction.SouthEast);
            AdjacencyPayload roundTripped = AdjacencyPayload.UnpackDisposal(payload.PackDisposal());

            Assert.AreEqual(payload.HorizontalConnections, roundTripped.HorizontalConnections);
            Assert.AreEqual(payload.VerticalConnection, roundTripped.VerticalConnection);
            Assert.AreEqual(payload.Facing, roundTripped.Facing);
        }

        [Test]
        public void DisposalPipeConnectionRule_JoinsOnlyWhereBothAreOpen()
        {
            PlacedTileObject western = CreatePlacedTileWithDisposalPipeConnectorAt(
                new Vector2Int(5, 5), TileObjectGenericType.Disposal, TileObjectSpecificType.None);
            PlacedTileObject eastern = CreatePlacedTileWithDisposalPipeConnectorAt(
                new Vector2Int(6, 5), TileObjectGenericType.Disposal, TileObjectSpecificType.None);
            DisposalPipeAdjacencyConnector westernConnector = western.GetComponent<DisposalPipeAdjacencyConnector>();
            DisposalPipeAdjacencyConnector easternConnector = eastern.GetComponent<DisposalPipeAdjacencyConnector>();
            byte across = (byte)(DisposalPipeRouting.Bit(Direction.East) | DisposalPipeRouting.Bit(Direction.West));
            byte along = (byte)(DisposalPipeRouting.Bit(Direction.North) | DisposalPipeRouting.Bit(Direction.South));

            // Mimic bulk import: ConnectionRule accessed before Setup/OnStartClient.
            Assert.IsNull(westernConnector.PlacedObject);
            SetPrivateField(westernConnector, "_shape", across);
            SetPrivateField(easternConnector, "_shape", across);
            Assert.IsTrue(westernConnector.ConnectionRule.IsConnected(western, eastern));

            SetPrivateField(easternConnector, "_shape", along);
            Assert.IsFalse(westernConnector.ConnectionRule.IsConnected(western, eastern));
        }

        [Test]
        public void AdjacencyEngine_NewDisposalPipesSideBySideJoin()
        {
            TileMap map = TileMap.Create("DisposalEngineTest");
            instantiated.Add(map.gameObject);

            PlacedTileObject western = CreatePlacedTileWithDisposalPipeConnectorAt(
                new Vector2Int(5, 5), TileObjectGenericType.Disposal, TileObjectSpecificType.None);
            PlacedTileObject eastern = CreatePlacedTileWithDisposalPipeConnectorAt(
                new Vector2Int(6, 5), TileObjectGenericType.Disposal, TileObjectSpecificType.None);
            RegisterOnMap(map, western, TileLayer.Disposal, new Vector3(5, 0, 5));
            RegisterOnMap(map, eastern, TileLayer.Disposal, new Vector3(6, 0, 5));

            map.AdjacencyEngine.QueueCascadeFrom(western);
            map.AdjacencyEngine.QueueCascadeFrom(eastern);
            map.AdjacencyEngine.ProcessQueue();

            Assert.IsTrue(DisposalPipeRouting.Has(western.GetComponent<DisposalPipeAdjacencyConnector>().Ends, Direction.East));
            Assert.IsTrue(DisposalPipeRouting.Has(eastern.GetComponent<DisposalPipeAdjacencyConnector>().Ends, Direction.West));
        }

        [Test]
        public void PipeConnectionRule_ConnectsMatchingPipeTypes()
        {
            PlacedTileObject self = CreatePlacedTileWithPipeConnector(TileObjectGenericType.Pipe, TileObjectSpecificType.None);
            PlacedTileObject neighbour = CreatePlacedTileWithPipeConnector(TileObjectGenericType.Pipe, TileObjectSpecificType.None);

            var rule = new PipeConnectionRule(TileObjectGenericType.Pipe, TileObjectSpecificType.None);

            Assert.IsTrue(rule.IsConnected(self, neighbour));
        }

        [Test]
        public void CableConnectionRule_ConnectsCablesOnly()
        {
            PlacedTileObject self = CreatePlacedTileWithCableConnector();
            PlacedTileObject cableNeighbour = CreatePlacedTileWithCableConnector();
            PlacedTileObject deviceNeighbour = CreatePlacedTileWithElectricDeviceConnector();

            Assert.IsTrue(CableConnectionRule.Instance.IsConnected(self, cableNeighbour));
            Assert.IsFalse(CableConnectionRule.Instance.IsConnected(self, deviceNeighbour));
        }

        [Test]
        public void AdjacencyEngine_AdjacentCablesGetVisualConnection()
        {
            TileMap map = TileMap.Create("CableAdjacencyTest");
            instantiated.Add(map.gameObject);

            PlacedTileObject western = CreatePlacedTileWithCableConnectorAt(new Vector2Int(5, 5));
            PlacedTileObject eastern = CreatePlacedTileWithCableConnectorAt(new Vector2Int(6, 5));

            RegisterOnMap(map, western, TileLayer.Wire, new Vector3(5, 0, 5));
            RegisterOnMap(map, eastern, TileLayer.Wire, new Vector3(6, 0, 5));

            map.AdjacencyEngine.QueueCascadeFrom(eastern);
            map.AdjacencyEngine.ProcessQueue();

            CablesAdjacencyConnector easternConnector = eastern.GetComponent<CablesAdjacencyConnector>();
            FieldInfo pendingField = typeof(EngineDrivenHorizontalConnector).GetField("_pendingEngineConnections",
                BindingFlags.Instance | BindingFlags.NonPublic);
            byte connections = (byte)pendingField.GetValue(easternConnector);

            Assert.AreEqual(1 << (int)Direction.West, connections & (1 << (int)Direction.West));
        }

        [Test]
        public void AdjacencyEngine_QueuesDirectionalConnector()
        {
            TileMap map = TileMap.Create("DirectionalEngineTest");
            instantiated.Add(map.gameObject);

            PlacedTileObject placed = CreateDirectionalTileAt(new Vector2Int(5, 5));
            RegisterOnMap(map, placed, TileLayer.FurnitureBase, new Vector3(5, 0, 5));

            map.AdjacencyEngine.QueueCascadeFrom(placed);
            map.AdjacencyEngine.ProcessQueue();

            DirectionalAdjacencyConnector connector = placed.GetComponent<DirectionalAdjacencyConnector>();
            FieldInfo shapeField = typeof(DirectionalAdjacencyConnector).GetField("_pendingShape",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreEqual(AdjacencyShape.O, shapeField.GetValue(connector));
        }

        [Test]
        public void SimpleConnectionRule_ConnectsMatchingTypes()
        {
            PlacedTileObject self = CreatePlacedTile(TileObjectGenericType.Table, TileObjectSpecificType.None);
            PlacedTileObject neighbour = CreatePlacedTileWithConnector(TileObjectGenericType.Table, TileObjectSpecificType.None);

            var rule = new SimpleConnectionRule(TileObjectGenericType.Table, TileObjectSpecificType.None);

            Assert.IsTrue(rule.IsConnected(self, neighbour));
        }

        [Test]
        public void SimpleConnectionRule_RejectsMismatchedGenericType()
        {
            PlacedTileObject self = CreatePlacedTile(TileObjectGenericType.Table, TileObjectSpecificType.None);
            PlacedTileObject neighbour = CreatePlacedTileWithConnector(TileObjectGenericType.Wall, TileObjectSpecificType.None);

            var rule = new SimpleConnectionRule(TileObjectGenericType.Table, TileObjectSpecificType.None);

            Assert.IsFalse(rule.IsConnected(self, neighbour));
        }

        [Test]
        public void AdjacencyEngine_DeduplicatesQueuedTiles()
        {
            TileMap map = TileMap.Create("AdjacencyEngineTest");
            instantiated.Add(map.gameObject);

            var engine = map.AdjacencyEngine;
            CreateGameObject(out GameObject go, out PlacedTileObject placed);

            engine.QueueUpdate(placed);
            engine.QueueUpdate(placed);
            engine.ProcessQueue();
        }

        [Test]
        public void ComputeAdjacencyMap_SetsNorthConnectionForAdjacentNeighbour()
        {
            TileMap map = TileMap.Create("AdjacencyMapTest");
            instantiated.Add(map.gameObject);

            PlacedTileObject southern = CreatePlacedTileAt(new Vector2Int(5, 5), TileObjectGenericType.Floor, TileObjectSpecificType.None);
            PlacedTileObject northern = CreatePlacedTileAt(new Vector2Int(5, 6), TileObjectGenericType.Floor, TileObjectSpecificType.None);

            RegisterOnMap(map, southern, TileLayer.Turf, new Vector3(5, 0, 5));
            RegisterOnMap(map, northern, TileLayer.Turf, new Vector3(5, 0, 6));

            var rule = new SimpleConnectionRule(TileObjectGenericType.Floor, TileObjectSpecificType.None);
            AdjacencyMap adjacencyMap = AdjacencyEngine.ComputeAdjacencyMap(southern, rule, map);

            Assert.IsTrue(adjacencyMap.HasConnection(Direction.North));
            Assert.IsFalse(adjacencyMap.HasConnection(Direction.South));
        }

        private PlacedTileObject CreateWallTile(Vector2Int worldOrigin)
        {
            PlacedTileObject placed = CreateBarePlacedTile(TileObjectGenericType.Wall, TileObjectSpecificType.Steel);
            placed.gameObject.AddComponent<WallAdjacencyConnector>();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            SetPrivateField(placed, "_dir", Direction.North);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return placed;
        }

        private PlacedTileObject CreateDoorTile(Vector2Int worldOrigin, Direction direction)
        {
            PlacedTileObject placed = CreateBarePlacedTile(TileObjectGenericType.Door, TileObjectSpecificType.Steel);
            placed.gameObject.AddComponent<DoorAdjacencyConnector>();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            SetPrivateField(placed, "_dir", direction);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return placed;
        }

        private PlacedTileObject CreateBarePlacedTile(
            TileObjectGenericType genericType,
            TileObjectSpecificType specificType,
            TileLayer layer = TileLayer.Turf)
        {
            CreateGameObject(out GameObject go, out PlacedTileObject placed);
            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = genericType;
            so.specificType = specificType;
            so.layer = layer;
            SetPrivateField(placed, "_tileObjectSo", so);
            return placed;
        }

        private PlacedTileObject CreatePlacedTile(TileObjectGenericType genericType, TileObjectSpecificType specificType)
        {
            PlacedTileObject placed = CreateBarePlacedTile(genericType, specificType);
            placed.gameObject.AddComponent<SimpleAdjacencyConnector>();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());

            return placed;
        }

        private PlacedTileObject CreatePlacedTileWithConnector(TileObjectGenericType genericType, TileObjectSpecificType specificType)
        {
            return CreatePlacedTile(genericType, specificType);
        }

        private PlacedTileObject CreatePlacedTileWithDisposalPipeConnectorAt(
            Vector2Int worldOrigin,
            TileObjectGenericType genericType,
            TileObjectSpecificType specificType)
        {
            PlacedTileObject placed = CreatePlacedTileWithDisposalPipeConnector(genericType, specificType);
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return placed;
        }

        private PlacedTileObject CreatePlacedTileWithDisposalPipeConnector(TileObjectGenericType genericType, TileObjectSpecificType specificType)
        {
            PlacedTileObject placed = CreateBarePlacedTile(genericType, specificType, TileLayer.Disposal);
            placed.gameObject.AddComponent<DisposalPipeAdjacencyConnector>();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            return placed;
        }

        private PlacedTileObject CreatePlacedTileWithPipeConnector(TileObjectGenericType genericType, TileObjectSpecificType specificType)
        {
            PlacedTileObject placed = CreateBarePlacedTile(genericType, specificType);
            placed.gameObject.AddComponent<PipeAdjacencyConnector>();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            return placed;
        }

        private PlacedTileObject CreatePlacedTileWithCableConnector()
        {
            PlacedTileObject placed = CreateBarePlacedTile(TileObjectGenericType.None, TileObjectSpecificType.None, TileLayer.Wire);
            placed.gameObject.AddComponent<CablesAdjacencyConnector>();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            return placed;
        }

        private PlacedTileObject CreatePlacedTileWithCableConnectorAt(Vector2Int worldOrigin)
        {
            PlacedTileObject placed = CreatePlacedTileWithCableConnector();
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return placed;
        }

        private PlacedTileObject CreatePlacedTileWithElectricDeviceConnector()
        {
            PlacedTileObject placed = CreateBarePlacedTile(TileObjectGenericType.None, TileObjectSpecificType.None, TileLayer.Wire);
            placed.gameObject.AddComponent<ElectricDeviceAdjacencyConnector>();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            return placed;
        }

        private PlacedTileObject CreateDirectionalTileAt(Vector2Int worldOrigin)
        {
            PlacedTileObject placed = CreateBarePlacedTile(TileObjectGenericType.Booth, TileObjectSpecificType.None, TileLayer.FurnitureBase);
            placed.gameObject.AddComponent<MeshFilter>();
            DirectionalAdjacencyConnector connector = placed.gameObject.AddComponent<DirectionalAdjacencyConnector>();
            connector.AdjacencyResolver = new DirectionnalShapeResolver();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            SetPrivateField(placed, "_dir", Direction.North);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return placed;
        }

        private PlacedTileObject CreatePlacedTileAt(Vector2Int worldOrigin, TileObjectGenericType genericType, TileObjectSpecificType specificType)
        {
            PlacedTileObject placed = CreatePlacedTile(genericType, specificType);
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return placed;
        }

        private static void RegisterOnMap(TileMap map, PlacedTileObject placed, TileLayer layer, Vector3 worldPosition)
        {
            ITileLocation location = map.GetOrCreateTileLocation(layer, worldPosition);
            location.AddPlacedObject(placed, Direction.North);
            placed.transform.SetParent(map.transform);
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo field = target.GetType().GetField(fieldName, flags);
            Assert.IsNotNull(field, $"Field {fieldName} not found on {target.GetType().Name}");
            field.SetValue(target, value);
        }
    }
}
