using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// <see cref="ElectricGraph"/> joins devices by their own tiles, without searching the map. These hold it to the rule the
    /// connectors use (<see cref="ElectricNeighbourLookup.AddObjectsNear"/>) and to the cable walk (<see cref="ElectricCableConnectivity"/>).
    /// </summary>
    public class ElectricGraphTests
    {
        private const int Side = 12;

        private readonly List<GameObject> _instantiated = new();
        private readonly List<PlacedTileObject> _devices = new();
        private TileMap _map;
        private TileObjectSo _cable;
        private TileObjectSo _machine;
        private TileObjectSo _tabletop;
        private TileObjectSo _wideMachine;
        private TileObjectSo _unconnected;

        [SetUp]
        public void SetUp()
        {
            _map = TileMapTestUtilities.CreateContext(_instantiated).Map;
            _cable = Device<CablesAdjacencyConnector>(TileLayer.Wire, "graph-cable");
            _machine = Device<ElectricDeviceAdjacencyConnector>(TileLayer.FurnitureBase, "graph-machine");
            _tabletop = Device<ElectricDeviceAdjacencyConnector>(TileLayer.FurnitureTop, "graph-tabletop");
            _wideMachine = Device<ElectricDeviceAdjacencyConnector>(TileLayer.FurnitureBase, "graph-wide");
            _wideMachine.width = 2;
            _unconnected = Device<PlacedTileObject>(TileLayer.Turf, "graph-unconnected");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject instance in _instantiated)
            {
                if (instance != null)
                    Object.DestroyImmediate(instance);
            }

            _instantiated.Clear();
            _devices.Clear();
        }

        [Test]
        public void MachinesOnOneCableRun_ShareACircuit_UntilTheRunIsCut()
        {
            Place(_machine, 0, 0);
            Place(_machine, 4, 0);
            for (int x = 0; x <= 4; x++)
                Place(_cable, x, 0);

            Assert.AreEqual(1, Groups().Count);

            PlacedTileObject middle = _devices.Single(x => x.Layer == TileLayer.Wire && x.WorldOrigin.x == 2);
            _devices.Remove(middle);

            Assert.AreEqual(2, Groups().Count);
        }

        [Test]
        public void ATabletopMachine_JoinsTheMachineOnTheNextTile()
        {
            Place(_machine, 0, 0);
            Place(_tabletop, 1, 0);
            Place(_machine, 3, 0);

            Assert.AreEqual(2, Groups().Count);
        }

        [Test]
        public void DevicesWithoutAConnector_DoNotJoinTheNextTile()
        {
            Place(_unconnected, 0, 0);
            Place(_unconnected, 1, 0);

            Assert.AreEqual(2, Groups().Count);
        }

        [Test]
        public void TheSameTilesOnTwoMaps_ShareNoCircuit()
        {
            GameObject root = new("ShuttleRoot");
            TileMap shuttle = TileMap.Create("shuttle", 4, new MapFrame(root.transform));
            _instantiated.Add(root);
            _instantiated.Add(shuttle.gameObject);

            Place(_machine, 0, 0);
            Place(_cable, 0, 0);
            Place(_cable, 1, 0);
            Place(_machine, 0, 0, map: shuttle);
            Place(_cable, 0, 0, map: shuttle);
            Place(_tabletop, 1, 0, map: shuttle);

            Assert.AreEqual(2, Groups().Count);
        }

        [Test]
        public void RandomStations_GiveTheGroupsOfTheConnectorsAndTheCableWalk([NUnit.Framework.Range(1, 12)] int seed)
        {
            var random = new System.Random(seed);
            for (int x = 0; x < Side; x++)
            {
                for (int y = 0; y < Side; y++)
                {
                    if (random.NextDouble() < 0.45)
                        Place(_cable, x, y);
                    if (random.NextDouble() < 0.1)
                        Place(_unconnected, x, y);

                    double roll = random.NextDouble();
                    if (roll < 0.1)
                        Place(_machine, x, y);
                    else if (roll < 0.2)
                        Place(_tabletop, x, y);
                    else if (roll < 0.25)
                        Place(_wideMachine, x, y, (Direction)(2 * random.Next(4)));
                }
            }

            CollectionAssert.AreEquivalent(ExpectedGroups(), Groups());
        }

        private static string Name(IEnumerable<PlacedTileObject> group) =>
            string.Join(" ", group.Select(x => $"{x.Layer}{x.WorldOrigin}").OrderBy(x => x, System.StringComparer.Ordinal));

        private List<string> Groups()
        {
            ElectricGraph graph = new();
            graph.Rebuild(_devices);
            return graph.JoinedDevices().Select(x => Name(x.Select(device => ((Component)device).GetComponent<PlacedTileObject>()))).ToList();
        }

        // Joined one device at a time through the map, as slow and as plain as can be.
        private List<string> ExpectedGroups()
        {
            Dictionary<PlacedTileObject, HashSet<PlacedTileObject>> groups = _devices.ToDictionary(x => x, x => new HashSet<PlacedTileObject> { x });
            foreach (PlacedTileObject device in _devices)
            {
                if (device.Connector == null)
                    continue;

                List<PlacedTileObject> joined = new();
                ElectricNeighbourLookup.AddObjectsNear(_map, device, joined);
                HashSet<Vector2Int> run = ElectricCableConnectivity.CollectCableRun(_map, device.WorldOrigin);
                joined.AddRange(_devices.Where(x => TileFootprint.WorldCells(x).Any(run.Contains)));
                foreach (PlacedTileObject other in joined)
                {
                    if (!groups.TryGetValue(other, out HashSet<PlacedTileObject> theirs) || theirs == groups[device])
                        continue;

                    HashSet<PlacedTileObject> merged = new(groups[device].Concat(theirs));
                    foreach (PlacedTileObject member in merged)
                        groups[member] = merged;
                }
            }

            return groups.Values.Distinct().Select(Name).ToList();
        }

        private TileObjectSo Device<T>(TileLayer layer, string id) where T : Component
        {
            GameObject prefab = new(id);
            prefab.SetActive(false);
            prefab.AddComponent<PlacedTileObject>();
            if (!prefab.TryGetComponent(out T _))
                prefab.AddComponent<T>();

            prefab.AddComponent<BasicElectricDevice>();
            _instantiated.Add(prefab);
            return TileMapTestUtilities.CreateTileSo(layer, id, prefab, id);
        }

        private void Place(TileObjectSo tile, int x, int y, Direction direction = Direction.North, TileMap map = null)
        {
            map = map != null ? map : _map;
            Vector3 position = new(x, 0f, y);
            foreach (Vector2Int offset in tile.GetGridOffsetList(direction))
            {
                if (map.TryGetTileLocation(tile.layer, position + new Vector3(offset.x, 0f, offset.y), out ITileLocation there) && !there.IsFullyEmpty())
                    return;
            }

            Assert.IsTrue(map.PlaceTileObject(tile, position, direction, skipBuildCheck: true, replaceExisting: false, skipAdjacency: true, out GameObject placed));
            _instantiated.Add(placed);
            _devices.Add(placed.GetComponent<PlacedTileObject>());
        }
    }
}
