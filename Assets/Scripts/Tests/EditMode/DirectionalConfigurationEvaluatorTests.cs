using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.Connections.AdjacencyTypes;
using SS3D.Tests;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EditorTests
{
    public class DirectionalConfigurationEvaluatorTests : EditModeTest
    {
        [Test]
        public void Evaluate_NoNeighbours_ReturnsOShape()
        {
            PlacedTileObject self = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            DirectionnalShapeResolver resolver = CreateResolver();

            DirectionalAdjacencyResult result = DirectionalConfigurationEvaluator.Evaluate(
                self,
                new List<PlacedTileObject>(),
                DefaultNeighbourState,
                resolver);

            Assert.AreEqual(AdjacencyShape.O, result.Shape);
            Assert.AreEqual(0, result.ConnectionCount);
            Assert.IsNull(result.FirstNeighbour);
            Assert.IsNull(result.SecondNeighbour);
        }

        [Test]
        public void Evaluate_IConfiguration_TwoSideNeighboursFacingSameWay()
        {
            PlacedTileObject self = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject west = CreateDirectionalTile(new Vector2Int(4, 5), Direction.North);
            PlacedTileObject east = CreateDirectionalTile(new Vector2Int(6, 5), Direction.North);
            DirectionnalShapeResolver resolver = CreateResolver();

            DirectionalAdjacencyResult result = DirectionalConfigurationEvaluator.Evaluate(
                self,
                new List<PlacedTileObject> { west, east },
                DefaultNeighbourState,
                resolver);

            Assert.AreEqual(AdjacencyShape.I, result.Shape);
            Assert.AreEqual(2, result.ConnectionCount);
            Assert.IsNotNull(result.FirstNeighbour);
            Assert.IsNotNull(result.SecondNeighbour);
        }

        [Test]
        public void Evaluate_URight_SingleNeighbourOnRight()
        {
            PlacedTileObject self = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject east = CreateDirectionalTile(new Vector2Int(6, 5), Direction.North);
            DirectionnalShapeResolver resolver = CreateResolver();

            DirectionalAdjacencyResult result = DirectionalConfigurationEvaluator.Evaluate(
                self,
                new List<PlacedTileObject> { east },
                DefaultNeighbourState,
                resolver);

            Assert.AreEqual(AdjacencyShape.URight, result.Shape);
            Assert.AreEqual(1, result.ConnectionCount);
            Assert.AreEqual(east, result.FirstNeighbour);
            Assert.IsNull(result.SecondNeighbour);
        }

        [Test]
        public void Evaluate_ULeft_SingleNeighbourOnLeft()
        {
            PlacedTileObject self = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject west = CreateDirectionalTile(new Vector2Int(4, 5), Direction.North);
            DirectionnalShapeResolver resolver = CreateResolver();

            DirectionalAdjacencyResult result = DirectionalConfigurationEvaluator.Evaluate(
                self,
                new List<PlacedTileObject> { west },
                DefaultNeighbourState,
                resolver);

            Assert.AreEqual(AdjacencyShape.ULeft, result.Shape);
            Assert.AreEqual(1, result.ConnectionCount);
            Assert.AreEqual(west, result.FirstNeighbour);
        }

        [Test]
        public void NeighbourAlreadyFullyConnected_ReturnsTrueWhenFrozen()
        {
            PlacedTileObject self = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject otherA = CreateDirectionalTile(new Vector2Int(0, 0), Direction.North);
            PlacedTileObject otherB = CreateDirectionalTile(new Vector2Int(1, 0), Direction.North);
            PlacedTileObject frozen = CreateDirectionalTile(new Vector2Int(6, 5), Direction.North);

            var frozenState = new DirectionalNeighbourState(
                frozen,
                Direction.North,
                AdjacencyShape.I,
                connectionCount: 2,
                otherA,
                otherB);

            Assert.IsTrue(DirectionalConfigurationEvaluator.NeighbourAlreadyFullyConnected(self, frozenState));
        }

        [Test]
        public void NeighbourAlreadyFullyConnected_ReturnsFalseWhenSelfIsPartner()
        {
            PlacedTileObject self = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject partner = CreateDirectionalTile(new Vector2Int(6, 5), Direction.North);

            var state = new DirectionalNeighbourState(
                partner,
                Direction.North,
                AdjacencyShape.URight,
                connectionCount: 2,
                self,
                null);

            Assert.IsFalse(DirectionalConfigurationEvaluator.NeighbourAlreadyFullyConnected(self, state));
        }

        [Test]
        public void Evaluate_SkipsFullyConnectedNeighbour()
        {
            PlacedTileObject self = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject west = CreateDirectionalTile(new Vector2Int(4, 5), Direction.North);
            PlacedTileObject east = CreateDirectionalTile(new Vector2Int(6, 5), Direction.North);
            PlacedTileObject frozenPartnerA = CreateDirectionalTile(new Vector2Int(7, 5), Direction.North);
            PlacedTileObject frozenPartnerB = CreateDirectionalTile(new Vector2Int(6, 6), Direction.North);
            DirectionnalShapeResolver resolver = CreateResolver();

            DirectionalAdjacencyResult result = DirectionalConfigurationEvaluator.Evaluate(
                self,
                new List<PlacedTileObject> { west, east },
                tile =>
                {
                    if (tile == east)
                    {
                        return new DirectionalNeighbourState(
                            east,
                            Direction.North,
                            AdjacencyShape.I,
                            2,
                            frozenPartnerA,
                            frozenPartnerB);
                    }

                    return DefaultNeighbourState(tile);
                },
                resolver);

            Assert.AreEqual(AdjacencyShape.ULeft, result.Shape);
            Assert.AreEqual(1, result.ConnectionCount);
            Assert.AreEqual(west, result.FirstNeighbour);
        }

        [Test]
        public void Evaluate_LInConfiguration_UsesOppositeCornerMesh()
        {
            // Concave corner: horizontal run west, leg continues north from corner.
            PlacedTileObject corner = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject west = CreateDirectionalTile(new Vector2Int(4, 5), Direction.North);
            PlacedTileObject north = CreateDirectionalTile(new Vector2Int(5, 6), Direction.West);
            DirectionnalShapeResolver resolver = CreateResolver();

            DirectionalAdjacencyResult result = DirectionalConfigurationEvaluator.Evaluate(
                corner,
                new List<PlacedTileObject> { west, north },
                DefaultNeighbourState,
                resolver);

            Assert.AreEqual(AdjacencyShape.LIn, result.Shape);
            Assert.AreEqual("lOut", result.Mesh.name);
            Assert.AreEqual(Direction.NorthWest, result.Facing);
            Assert.AreEqual(90f, result.Rotation);
        }

        [Test]
        public void Evaluate_LOutConfiguration_UsesOppositeCornerMesh()
        {
            // Convex corner: horizontal run west, leg continues south from corner.
            // The south neighbour must face east (not west) to satisfy SecondLOut geometry.
            PlacedTileObject corner = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject west = CreateDirectionalTile(new Vector2Int(4, 5), Direction.North);
            PlacedTileObject south = CreateDirectionalTile(new Vector2Int(5, 4), Direction.East);
            DirectionnalShapeResolver resolver = CreateResolver();

            DirectionalAdjacencyResult result = DirectionalConfigurationEvaluator.Evaluate(
                corner,
                new List<PlacedTileObject> { west, south },
                DefaultNeighbourState,
                resolver);

            Assert.AreEqual(AdjacencyShape.LOut, result.Shape);
            Assert.AreEqual("lIn", result.Mesh.name);
            Assert.AreEqual(Direction.NorthEast, result.Facing);
            Assert.AreEqual(0f, result.Rotation);
        }

        [Test]
        public void AdjacencyEngine_TwoAdjacentDirectionals_Terminates()
        {
            TileMap map = TileMap.Create("DirectionalPairTest");
            instantiated.Add(map.gameObject);

            PlacedTileObject west = CreateDirectionalTileWithConnector(new Vector2Int(4, 5), Direction.North);
            PlacedTileObject east = CreateDirectionalTileWithConnector(new Vector2Int(5, 5), Direction.North);
            RegisterOnMap(map, west, TileLayer.FurnitureBase, new Vector3(4, 0, 5));
            RegisterOnMap(map, east, TileLayer.FurnitureBase, new Vector3(5, 0, 5));

            map.AdjacencyEngine.QueueCascadeFrom(east);
            Assert.DoesNotThrow(() => map.AdjacencyEngine.ProcessQueue());

            DirectionalAdjacencyConnector westConnector = west.GetComponent<DirectionalAdjacencyConnector>();
            DirectionalAdjacencyConnector eastConnector = east.GetComponent<DirectionalAdjacencyConnector>();
            Assert.AreEqual(AdjacencyShape.URight, GetCurrentShape(westConnector));
            Assert.AreEqual(AdjacencyShape.ULeft, GetCurrentShape(eastConnector));
        }

        /// <summary>A station load gives the queue a slice of each frame, so what is left has to wait for the next one.</summary>
        [Test]
        public void AdjacencyEngine_OutOfTime_KeepsTheRestOfTheQueue()
        {
            TileMap map = TileMap.Create("AdjacencySliceTest");
            instantiated.Add(map.gameObject);
            PlacedTileObject west = CreateDirectionalTileWithConnector(new Vector2Int(4, 5), Direction.North);
            PlacedTileObject east = CreateDirectionalTileWithConnector(new Vector2Int(5, 5), Direction.North);
            RegisterOnMap(map, west, TileLayer.FurnitureBase, new Vector3(4, 0, 5));
            RegisterOnMap(map, east, TileLayer.FurnitureBase, new Vector3(5, 0, 5));
            map.AdjacencyEngine.QueueUpdate(west);
            map.AdjacencyEngine.QueueUpdate(east);

            Assert.IsTrue(map.AdjacencyEngine.ProcessFor(0f), "no time, all of it is left");
            Assert.IsFalse(map.AdjacencyEngine.ProcessFor(float.MaxValue));
            Assert.AreEqual(AdjacencyShape.URight, GetCurrentShape(west.GetComponent<DirectionalAdjacencyConnector>()));
            Assert.AreEqual(AdjacencyShape.ULeft, GetCurrentShape(east.GetComponent<DirectionalAdjacencyConnector>()));
        }

        /// <summary>A disposal bin works the whole queue off to see its pipe redrawn, which would undo a load's slices.</summary>
        [Test]
        public void RefreshAll_KeepsToItsSlices_PastATileThatWorksTheQueueOff()
        {
            TileMap map = TileMap.Create("AdjacencyRefreshSliceTest");
            instantiated.Add(map.gameObject);
            PlacedTileObject west = CreateDirectionalTileWithConnector(new Vector2Int(4, 5), Direction.North);
            PlacedTileObject east = CreateDirectionalTileWithConnector(new Vector2Int(5, 5), Direction.North);
            PlacedTileObject bin = CreateDirectionalTile(new Vector2Int(8, 5), Direction.North);
            WorksTheQueueOff connector = bin.gameObject.AddComponent<WorksTheQueueOff>();
            connector.Engine = map.AdjacencyEngine;
            SetPrivateField(bin, "_connector", connector);
            RegisterOnMap(map, west, TileLayer.FurnitureBase, new Vector3(4, 0, 5));
            RegisterOnMap(map, east, TileLayer.FurnitureBase, new Vector3(5, 0, 5));
            RegisterOnMap(map, bin, TileLayer.FurnitureBase, new Vector3(8, 0, 5));

            IEnumerator refresh = map.AdjacencyEngine.RefreshAll(0f);
            Assert.IsTrue(refresh.MoveNext());
            Assert.IsTrue(connector.Asked, "the bin had its turn");
            Assert.IsTrue(map.AdjacencyEngine.ProcessFor(0f), "and the others still wait for theirs");

            map.AdjacencyEngine.ProcessQueue();
            Assert.AreEqual(AdjacencyShape.URight, GetCurrentShape(west.GetComponent<DirectionalAdjacencyConnector>()));
            Assert.AreEqual(AdjacencyShape.ULeft, GetCurrentShape(east.GetComponent<DirectionalAdjacencyConnector>()));
        }

        private sealed class WorksTheQueueOff : MonoBehaviour, IAdjacencyConnector
        {
            public AdjacencyEngine Engine;
            public bool Asked;

            public void UpdateAllConnections()
            {
                Asked = true;
                Engine.ProcessQueue();
            }

            public bool UpdateSingleConnection(Direction dir, PlacedTileObject neighbourObject, bool updateNeighbour) => false;

            public bool IsConnected(PlacedTileObject neighbourObject) => false;

            public List<PlacedTileObject> GetNeighbours() => new();
        }

        private static AdjacencyShape GetCurrentShape(DirectionalAdjacencyConnector connector)
        {
            FieldInfo field = typeof(DirectionalAdjacencyConnector).GetField("_currentShape",
                BindingFlags.Instance | BindingFlags.NonPublic);
            return (AdjacencyShape)field.GetValue(connector);
        }

        private PlacedTileObject CreateDirectionalTileWithConnector(Vector2Int worldOrigin, Direction direction)
        {
            PlacedTileObject placed = CreateDirectionalTile(worldOrigin, direction);
            placed.gameObject.AddComponent<MeshFilter>();
            DirectionalAdjacencyConnector connector = placed.gameObject.AddComponent<DirectionalAdjacencyConnector>();
            connector.AdjacencyResolver = CreateResolver();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            return placed;
        }

        [Test]
        public void Connector_Recompute_UsesEvaluatorForOShape()
        {
            TileMap map = TileMap.Create("DirectionalEvaluatorConnectorTest");
            instantiated.Add(map.gameObject);

            PlacedTileObject placed = CreateDirectionalTile(new Vector2Int(5, 5), Direction.North);
            placed.gameObject.AddComponent<MeshFilter>();
            DirectionalAdjacencyConnector connector = placed.gameObject.AddComponent<DirectionalAdjacencyConnector>();
            connector.AdjacencyResolver = CreateResolver();
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            RegisterOnMap(map, placed, TileLayer.FurnitureBase, new Vector3(5, 0, 5));

            map.AdjacencyEngine.QueueCascadeFrom(placed);
            map.AdjacencyEngine.ProcessQueue();

            FieldInfo shapeField = typeof(DirectionalAdjacencyConnector).GetField("_pendingShape",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreEqual(AdjacencyShape.O, shapeField.GetValue(connector));
        }

        private static DirectionalNeighbourState DefaultNeighbourState(PlacedTileObject tile)
        {
            return new DirectionalNeighbourState(tile, tile.Direction, AdjacencyShape.O, 0, null, null);
        }

        private static DirectionnalShapeResolver CreateResolver()
        {
            return new DirectionnalShapeResolver
            {
                o = CreateMesh("o"),
                uLeft = CreateMesh("uLeft"),
                uRight = CreateMesh("uRight"),
                i = CreateMesh("i"),
                lIn = CreateMesh("lIn"),
                lOut = CreateMesh("lOut"),
            };
        }

        private static Mesh CreateMesh(string name)
        {
            var mesh = new Mesh { name = name };
            return mesh;
        }

        private PlacedTileObject CreateDirectionalTile(Vector2Int worldOrigin, Direction direction)
        {
            CreateGameObject(out GameObject go, out PlacedTileObject placed);
            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.Booth;
            so.specificType = TileObjectSpecificType.None;
            so.layer = TileLayer.FurnitureBase;
            SetPrivateField(placed, "_tileObjectSo", so);
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            SetPrivateField(placed, "_dir", direction);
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
