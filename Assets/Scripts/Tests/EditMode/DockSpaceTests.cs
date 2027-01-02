using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using SS3D.Systems.Tile.Validation;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests
{
    /// <summary>What the map editor's shuttle outline and Map Check say of a dock marker (creative-mode.md §2).</summary>
    public class DockSpaceTests : EditModeTest
    {
        private static readonly Vector2Int Airlock = new(20, 20);

        private static TileEdge Facing(Direction outward) => new(new TileCoord(TileMapRegistry.StationId, Airlock), outward);

        private static string Problem(SpawnPointKind kind, Direction outward, List<Vector2Int> blocked, Vector2Int? wall = null,
            TileEdge? evacuation = null, bool isOnAirlock = true) =>
            DockSpace.ProblemAt(DockSpace.HullFor(kind), Facing(outward),
                cell => cell == Airlock && isOnAirlock ? TileGroupCellKind.Door : cell == wall ? TileGroupCellKind.Wall : TileGroupCellKind.Empty,
                evacuation, blocked);

        [Test]
        public void OpenSpace_IsFine_WhicheverWayItFaces(
            [Values(SpawnPointKind.CargoDock, SpawnPointKind.EvacDock)] SpawnPointKind kind,
            [Values(Direction.North, Direction.East, Direction.South, Direction.West)] Direction outward)
        {
            List<Vector2Int> blocked = new();
            Assert.IsNull(Problem(kind, outward, blocked));
            CollectionAssert.IsEmpty(blocked);

            Vector2Int[] cells = DockSpace.CellsOf(DockSpace.HullFor(kind), Facing(outward)).ToArray();
            CollectionAssert.Contains(cells, Airlock + TileHelper.CoordinateDifferenceInFrontFacingDirection(outward), "its door is right outside");
            CollectionAssert.DoesNotContain(cells, Airlock);
        }

        // Guards: the check that looked at one tile in front, so a shuttle could dock through a wall and take it away.
        [Test]
        public void AWallAnywhereUnderTheHull_IsInTheWay()
        {
            foreach (Vector2Int wall in DockSpace.CellsOf(DockSpace.HullFor(SpawnPointKind.CargoDock), Facing(Direction.East)).ToArray())
            {
                List<Vector2Int> blocked = new();
                StringAssert.Contains("1 of the tiles", Problem(SpawnPointKind.CargoDock, Direction.East, blocked, wall));
                CollectionAssert.AreEqual(new[] { wall }, blocked);
            }
        }

        [Test]
        public void ACorner_NoAirlock_AndTheEmergencyShuttlesWay_AreRefused()
        {
            StringAssert.StartsWith("faces a corner", Problem(SpawnPointKind.CargoDock, Direction.NorthEast, new List<Vector2Int>()));
            StringAssert.StartsWith("isn't on an airlock", Problem(SpawnPointKind.CargoDock, Direction.East, new List<Vector2Int>(), isOnAirlock: false));

            TileEdge beside = new(new TileCoord(TileMapRegistry.StationId, Airlock + new Vector2Int(0, 6)), Direction.East);
            StringAssert.Contains("emergency shuttle's way", Problem(SpawnPointKind.CargoDock, Direction.East, new List<Vector2Int>(), evacuation: beside));
            TileEdge farther = new(new TileCoord(TileMapRegistry.StationId, Airlock + new Vector2Int(0, 8)), Direction.East);
            Assert.IsNull(Problem(SpawnPointKind.CargoDock, Direction.East, new List<Vector2Int>(), evacuation: farther));
        }
    }
}
