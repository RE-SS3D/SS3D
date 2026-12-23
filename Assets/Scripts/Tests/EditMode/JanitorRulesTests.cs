using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Roles;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    public sealed class JanitorRulesTests
    {
        // /tg/'s janitor.dm: two positions, Service's payroll at a crew wage, and hands empty until the custodial closet.
        [Test]
        public void Janitor_IsAServiceJobForTwo_WithCrewPayAndServiceAccess()
        {
            RolesData offer = AssetDatabase.LoadAssetAtPath<RolesAvailable>("Assets/Content/Data/Roles/StartingRoles.asset")
                .Roles.Single(each => each.Data.Name == "Janitor");
            RoleData janitor = offer.Data;

            Assert.AreEqual(2, offer.AvailableRoles);
            Assert.IsFalse(janitor.IsAntagonist);
            Assert.AreEqual(PayGrade.Crew, janitor.PayGrade);
            Assert.AreEqual(Department.Service, janitor.PayDepartment);
            Assert.AreEqual(Department.Service, IdAccessSubSystem.DepartmentForRole("Janitor"));
            Assert.AreEqual((ulong)(AccessLevel.Service | AccessLevel.Maintenance | AccessLevel.Crew), janitor.StartingAccess.Value);
            Assert.AreEqual("JumpsuitJanitor", janitor.Loadout.EquipmentAssets[ContainerType.Jumpsuit].name);
            Assert.IsNull(janitor.Loadout.HandLeftAsset);
            Assert.IsNull(janitor.Loadout.HandRightAsset);
        }

        [TestCase(0f, 1f, 0, 1)]
        [TestCase(1f, 0f, 1, 0)]
        [TestCase(-1f, -1f, -1, -1)]
        [TestCase(0.2f, 1f, 0, 1)]
        [TestCase(0f, 0f, 0, 0)]
        public void Broom_PushesToTheNeighbourItFaces(float x, float z, int dx, int dy) =>
            Assert.AreEqual(new Vector2Int(dx, dy), PushBroomRules.Step(new Vector3(x, 0f, z)));

        /// <summary>/tg/ moves things off a tile before the body steps on it, so none are ever left behind.</summary>
        [TestCase(1.5f)]
        [TestCase(4f)]
        public void Broom_PushesFasterThanTheBody_UntilWellAhead(float speed)
        {
            Assert.Greater(PushBroomRules.PushSpeed(0f, speed), speed);
            Assert.GreaterOrEqual(PushBroomRules.PushSpeed(PushBroomRules.Reach(speed) - 0.01f, speed), speed);
            Assert.AreEqual(0f, PushBroomRules.PushSpeed(PushBroomRules.Reach(speed), speed), "Far enough ahead, it is left to slide");
            Assert.AreEqual(0f, PushBroomRules.PushSpeed(0f, -speed), "Walking backwards pushes nothing");
        }

        [Test]
        public void Replacer_MakesALightOfEveryFourthFragment()
        {
            int lights = LightReplacerRules.StartingLights;
            int fragments = 0;
            for (int i = 0; i < LightReplacerRules.FragmentsPerLight - 1; i++)
            {
                Assert.IsFalse(LightReplacerRules.AddFragment(ref lights, ref fragments));
            }

            Assert.IsTrue(LightReplacerRules.AddFragment(ref lights, ref fragments));
            Assert.AreEqual(LightReplacerRules.StartingLights + 1, lights);
            Assert.AreEqual(0, fragments);
        }

        [Test]
        public void Replacer_HoldsNoMoreThanItsLimit() =>
            Assert.AreEqual(LightReplacerRules.MaxLights,
                LightReplacerRules.Add(LightReplacerRules.MaxLights - 1, LightReplacerRules.LightsPerSheet));

        [Test]
        public void Foam_CoversItsTilesNearestFirst()
        {
            var spread = CleanerFoamRules.Spread(new TileCoord(0, 0, 0), CleanerFoamRules.Tiles, (_, _) => true);

            Assert.That(spread.Count, Is.InRange(CleanerFoamRules.Tiles + 1, CleanerFoamRules.Tiles + 4), "a tile still spreads at the limit, as in /tg/");
            Assert.AreEqual(spread.Count, spread.Select(covered => covered.Tile).Distinct().Count());
            Assert.AreEqual(0, spread[0].Step);
            CollectionAssert.IsOrdered(spread.Select(covered => covered.Step).ToArray());
        }

        [TestCase(FloorLiquidSlip.Water, true)]
        [TestCase(FloorLiquidSlip.Ice, false)]
        [TestCase(FloorLiquidSlip.Lube, false)]
        public void Galoshes_HoldOnWater_NotOnLubeOrIce(FloorLiquidSlip slip, bool holds) => Assert.AreEqual(holds, Galoshes.HoldOn(slip));

        [TestCase(0f, 3f, SprayBottleRules.SprayRange, 3, 0, 3)]
        [TestCase(0f, 9f, SprayBottleRules.SprayRange, 5, 0, 5)]
        [TestCase(0f, 9f, SprayBottleRules.StreamRange, 1, 0, 1)]
        [TestCase(3f, 3f, SprayBottleRules.SprayRange, 3, 3, 3)]
        [TestCase(0.2f, -0.3f, SprayBottleRules.SprayRange, 1, 0, 0)]
        public void Spray_CrossesTilesUpToItsRangeOrTheAim(float x, float z, int range, int tiles, int lastX, int lastZ)
        {
            List<Vector2Int> crossed = new();
            SprayBottleRules.Tiles(Vector2.zero, new Vector2(x, z), range, crossed);

            Assert.AreEqual(tiles, crossed.Count);
            Assert.AreEqual(new Vector2Int(lastX, lastZ), crossed[^1]);
        }

        [Test]
        public void FoamHeaps_StandUpInsideTheWalls_AndAreGoneAtTheEnd()
        {
            // One tile, walls to +X and -X and open floor to the others.
            (List<CleanerFoamHeaps.Lump> big, List<CleanerFoamHeaps.Lump> small) = CleanerFoamHeaps.Heap(new[] { new Vector2Int(5, 7) }, new byte[] { 2 }, new byte[] { 0b1010 });

            Assert.IsNotEmpty(small);
            Assert.Greater(big.Max(lump => lump.At.y + lump.Half.y), 0.04f, "it stands off the floor");
            Assert.LessOrEqual(big.Max(lump => lump.At.y + lump.Half.y), CleanerFoamHeaps.Highest + 0.001f);
            foreach (CleanerFoamHeaps.Lump lump in big.Concat(small))
            {
                Assert.LessOrEqual(Mathf.Abs(lump.At.x - 5f) + lump.Half.x, 0.781f, "in front of the walls' faces");
                Assert.LessOrEqual(Mathf.Abs(lump.At.z - 7f) + lump.Half.z, 0.561f, "not past the foam's end");
                Assert.GreaterOrEqual(lump.Puffs, 2 * CleanerFoamRules.SecondsPerTile, "not before the foam gets there");
                Assert.Less(lump.Slumps + 1f, (2 * CleanerFoamRules.SecondsPerTile) + CleanerFoamRules.LifeSeconds, "slumped before the sheet under it goes");
                Assert.Greater(lump.Slumps, (2 * CleanerFoamRules.SecondsPerTile) + CleanerFoamRules.LifeSeconds - 4f, "but as late as the foam got there");
            }
        }

        [Test]
        public void Foam_GoesNowhereThroughAShutRoom()
        {
            var spread = CleanerFoamRules.Spread(new TileCoord(0, 3, 4), CleanerFoamRules.Tiles, (_, _) => false);

            Assert.AreEqual(1, spread.Count);
            Assert.AreEqual(new TileCoord(0, 3, 4), spread[0].Tile);
        }
    }
}
