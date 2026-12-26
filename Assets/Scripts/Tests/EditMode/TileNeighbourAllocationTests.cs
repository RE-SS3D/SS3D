using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace EditorTests
{
    /// <summary>
    /// What stands on a tile is asked every tick, by each firelock and for a flood's edges. A wall's answer depends on its
    /// neighbours, and working those out allocated 640 KB a second in a normal round (2026-12-15).
    /// </summary>
    public sealed class TileNeighbourAllocationTests
    {
        private static readonly Vector3 Middle = new(5, 0, 5);

        private readonly List<GameObject> _instantiated = new();
        private TileMapTestUtilities.MapContext _context;

        [SetUp]
        public void SetUp()
        {
            _context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlaceAirtightWall(_context, Middle);
            TileMapTestUtilities.PlaceAirtightWall(_context, new Vector3(5, 0, 6));
            TileMapTestUtilities.PlaceAirtightWall(_context, new Vector3(4, 0, 5));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
            {
                Object.DestroyImmediate(go);
            }

            _instantiated.Clear();
        }

        [Test]
        public void CardinalConnections_AreTheAdjacencyMaps()
        {
            PlacedTileObject wall = Wall();
            var rule = new AnyNeighbour();
            AdjacencyMap map = AdjacencyEngine.ComputeAdjacencyMap(wall, rule, _context.Map);
            byte sides = AdjacencyEngine.CardinalConnections(wall, rule, _context.Map);

            Assert.That(sides, NUnit.Framework.Is.EqualTo(0b1001), "north and west");
            for (int side = 0; side < 4; side++)
            {
                Assert.That((sides & (1 << side)) != 0, NUnit.Framework.Is.EqualTo(map.HasConnection((Direction)(side * 2))));
            }
        }

        [Test]
        public void AskingAWallsSides_AllocatesNothing()
        {
            PlacedTileObject wall = Wall();
            var rule = new WallConnectionRule(_context.Map);
            AdjacencyEngine.CardinalConnections(wall, rule, _context.Map);
            Assert.That(() => { AdjacencyEngine.CardinalConnections(wall, rule, _context.Map); }, Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void AskingWhatStandsOnAWallsTile_AllocatesNothing()
        {
            TileCoord tile = _context.Query.WorldToTile(Middle, _context.Map.MapId);
            Assert.That(_context.Query.TryGetOccupancy(tile, out TileOccupancy occupancy) && occupancy.HasWall, NUnit.Framework.Is.True);
            Assert.That(() => { _context.Query.TryGetOccupancy(tile, out TileOccupancy _); }, Is.Not.AllocatingGCMemory());
        }

        /// <summary>Walls and a door as the game has them, each with its connector: a run of walls with the door at its end.</summary>
        [Test]
        public void AskingWhatStandsOnAWallsTile_BesideADoor_AllocatesNothing_AndItsOpenEdgesAreTheAdjacencyMaps()
        {
            RegisterTiles();
            Vector3 beside = new(9, 0, 5);
            PlaceConnected<WallAdjacencyConnector>("ConnectedWall", TileObjectGenericType.Wall, new Vector3(8, 0, 5));
            PlaceConnected<WallAdjacencyConnector>("ConnectedWall", TileObjectGenericType.Wall, beside);
            PlaceConnected<WallAdjacencyConnector>("ConnectedWall", TileObjectGenericType.Wall, new Vector3(9, 0, 6));
            PlaceConnected<DoorAdjacencyConnector>("ConnectedDoor", TileObjectGenericType.Door, new Vector3(10, 0, 5));
            PlaceConnected<WallAdjacencyConnector>("ConnectedWall", TileObjectGenericType.Wall, new Vector3(10, 0, 6));

            PlacedTileObject wall = Wall(beside);
            AdjacencyMap map = AdjacencyEngine.ComputeAdjacencyMap(wall, new WallConnectionRule(_context.Map), _context.Map);
            Assert.That(map.HasConnection(Direction.West) && map.HasConnection(Direction.East), NUnit.Framework.Is.True, "the wall and the door");

            TileCoord tile = _context.Query.WorldToTile(beside, _context.Map.MapId);
            Assert.That(_context.Query.TryGetOccupancy(tile, out TileOccupancy occupancy), NUnit.Framework.Is.True);
            for (int side = 0; side < 4; side++)
            {
                Assert.That((occupancy.BlockedEdges & (1 << side)) == 0, NUnit.Framework.Is.EqualTo(map.HasConnection((Direction)(side * 2))),
                    ((Direction)(side * 2)).ToString());
            }

            Assert.That(() => { _context.Query.TryGetOccupancy(tile, out TileOccupancy _); }, Is.Not.AllocatingGCMemory());
        }

        private void RegisterTiles()
        {
            GameObject host = new("EditModeTileSubSystem");
            _instantiated.Add(host);
            TileSubSystem tiles = host.AddComponent<TileSubSystem>();
            typeof(TileSubSystem).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tiles, _context.Map);
            tiles.Maps.Add(_context.Map);
            SubSystems.Register(tiles);
        }

        private void PlaceConnected<T>(string name, TileObjectGenericType type, Vector3 position)
            where T : Component
        {
            GameObject prefab = new(name);
            prefab.SetActive(false);
            prefab.AddComponent<PlacedTileObject>();
            prefab.AddComponent<T>();
            _instantiated.Add(prefab);
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, name, prefab, name);
            so.genericType = type;
            so.specificType = TileObjectSpecificType.Steel;
            Assert.That(_context.Map.PlaceTileObject(so, position, Direction.North, true, false, true, out _), NUnit.Framework.Is.True);
        }

        private PlacedTileObject Wall() => Wall(Middle);

        private PlacedTileObject Wall(Vector3 position)
        {
            _context.Map.TryGetTileLocation(TileLayer.Turf, position, out ITileLocation location);
            Assert.That(location.TryGetPlacedObject(out PlacedTileObject wall), NUnit.Framework.Is.True);
            return wall;
        }

        private sealed class AnyNeighbour : IConnectionRule
        {
            public bool IsConnected(PlacedTileObject self, PlacedTileObject neighbour) => neighbour != null;
        }
    }
}
