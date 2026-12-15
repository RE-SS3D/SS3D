using System.Collections.Generic;
using NUnit.Framework;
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

        private PlacedTileObject Wall()
        {
            _context.Map.TryGetTileLocation(TileLayer.Turf, Middle, out ITileLocation location);
            Assert.That(location.TryGetPlacedObject(out PlacedTileObject wall), NUnit.Framework.Is.True);
            return wall;
        }

        private sealed class AnyNeighbour : IConnectionRule
        {
            public bool IsConnected(PlacedTileObject self, PlacedTileObject neighbour) => neighbour != null;
        }
    }
}
