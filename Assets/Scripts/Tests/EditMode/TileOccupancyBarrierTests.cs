using NUnit.Framework;
using SS3D.Systems.Tile;

namespace EditorTests
{
    /// <summary>
    /// <see cref="TileOccupancy.IsBarrier"/> is the one "can a person pass this tile" test that carrying, bots, navigation and
    /// air hazards share.
    /// </summary>
    public class TileOccupancyBarrierTests
    {
        private const byte AllEdges = 0b1111;

        [Test]
        public void WallsWindowsFramesAndShutDoors_AreBarriers()
        {
            Assert.IsTrue(new TileOccupancy { HasPlenum = true, HasWall = true, BlockedEdges = AllEdges }.IsBarrier, "wall");
            Assert.IsTrue(new TileOccupancy { HasPlenum = true, HasWall = true, IsWindow = true, BlockedEdges = AllEdges }.IsBarrier, "window");
            Assert.IsTrue(new TileOccupancy { HasPlenum = true, HasWall = true, IsWindow = true, IsEmptyWindowFrame = true }.IsBarrier,
                "an empty frame still stops a person");
            Assert.IsTrue(new TileOccupancy { HasPlenum = true, IsDoor = true, BlockedEdges = AllEdges }.IsBarrier, "shut door");
        }

        [Test]
        public void OpenDoorsFurnitureAndFloor_AreNot()
        {
            Assert.IsFalse(new TileOccupancy { HasPlenum = true, IsDoor = true }.IsBarrier, "open door");
            Assert.IsFalse(new TileOccupancy { HasPlenum = true, BlocksWalker = true }.IsBarrier, "solid furniture is BlocksWalker's");
            Assert.IsFalse(new TileOccupancy { HasPlenum = true }.IsBarrier, "floor");
            Assert.IsFalse(default(TileOccupancy).IsBarrier, "open space");
        }
    }
}
