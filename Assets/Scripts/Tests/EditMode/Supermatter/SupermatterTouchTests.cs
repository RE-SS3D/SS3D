using NUnit.Framework;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// Touch-dust (supermatter-engine.plan.md <c>touch-dust</c>): /tg/'s matter values, where a station-bound item may
    /// land, and the contact shell around the crystal.
    /// </summary>
    public sealed class SupermatterTouchTests
    {
        [Test]
        public void Matter_BodyIs800_ItemIs70PerWeightClass()
        {
            Assert.AreEqual(800f, SupermatterConsumption.BodyMatter);
            Assert.AreEqual(70f, SupermatterConsumption.ItemMatter(SizeClass.Tiny), "w_class 1");
            Assert.AreEqual(210f, SupermatterConsumption.ItemMatter(SizeClass.Normal), "w_class 3");
            Assert.AreEqual(350f, SupermatterConsumption.ItemMatter(SizeClass.Huge), "w_class 5");
        }

        [Test]
        public void StationBound_LandsOnlyOnWalkableFloorInAnArea()
        {
            var floor = new TileOccupancy { HasPlenum = true, HasTurf = true };
            Assert.IsTrue(StationLandingTiles.IsLandingTile(floor, 3));
            Assert.IsFalse(StationLandingTiles.IsLandingTile(floor, 0), "outside every area: space or unmapped");

            var wall = new TileOccupancy { HasPlenum = true, HasTurf = true, HasWall = true };
            Assert.IsFalse(StationLandingTiles.IsLandingTile(wall, 3));

            var door = new TileOccupancy { HasPlenum = true, HasTurf = true, IsDoor = true };
            Assert.IsFalse(StationLandingTiles.IsLandingTile(door, 3));

            Assert.IsFalse(StationLandingTiles.IsLandingTile(default, 3), "no deck");
        }

        [Test]
        public void ContactShell_HugsTheCrystalsCollider()
        {
            var crystal = new GameObject("Crystal");
            try
            {
                crystal.transform.position = new Vector3(4f, 0f, 7f);
                BoxCollider box = crystal.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 1f, 0f);
                box.size = new Vector3(0.8f, 2f, 0.8f);
                Physics.SyncTransforms();

                Bounds shell = SupermatterContact.Shell(crystal);
                Assert.AreEqual(new Vector3(4f, 1f, 7f), shell.center);
                Assert.AreEqual(0.4f + SupermatterContact.Margin, shell.extents.x, 1e-4f);
                Assert.Less(shell.extents.x, 0.7f, "someone standing on the next tile (capsule edge 0.7 m out) isn't touching");
            }
            finally
            {
                Object.DestroyImmediate(crystal);
            }
        }

        [Test]
        public void ContactShell_WithoutAColliderFallsBackToATileWideBox()
        {
            var crystal = new GameObject("Crystal");
            try
            {
                Bounds shell = SupermatterContact.Shell(crystal);
                Assert.AreEqual(SupermatterContact.FallbackHalfExtents, shell.extents);
            }
            finally
            {
                Object.DestroyImmediate(crystal);
            }
        }
    }
}
