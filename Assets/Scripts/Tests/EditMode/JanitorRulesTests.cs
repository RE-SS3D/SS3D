using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Liquids;
using SS3D.Systems.Roles;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    public sealed class JanitorRulesTests
    {
        // As the vision passes' (MesonVisionTests): the Editor never strips, so only a build would show it.
        [Test]
        public void FoamPuffs_UseASavedMaterialWithInstancing_SoPlayerBuildsKeepTheVariant()
        {
            Material foam = FloorLiquidCatalog.Instance.FoamMaterial;

            Assert.IsNotNull(foam, "The catalog has no foam material: the puffs are never drawn.");
            Assert.AreEqual("SS3D/Station Foam", foam.shader.name);
            Assert.IsTrue(foam.enableInstancing, "It needs GPU Instancing on, or player builds strip the variant the puffs draw with.");
        }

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

        /// <summary>/tg/'s wardrobes.dm, for the goods the game has. A vendor shows a lost item as "Unknown", with nothing logged.</summary>
        [Test]
        public void JaniDrobe_SellsTheJanitorsKitAtTgPrices_ForService()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorJaniDrobe.prefab");
            using SerializedObject vendor = new(prefab.GetComponent<VendingMachineController>());
            Assert.AreEqual((int)Department.Service, vendor.FindProperty("_department").intValue);
            Assert.AreEqual(50, vendor.FindProperty("_price").intValue);
            Assert.AreEqual(80, vendor.FindProperty("_premiumPrice").intValue);
            Assert.AreEqual(0UL, vendor.FindProperty("_requiredAccessBits").ulongValue, "Anyone may buy, as on /tg/");

            SerializedProperty stock = vendor.FindProperty("_productsToDispense");
            string[] sold = Enumerable.Range(0, stock.arraySize).Select(stock.GetArrayElementAtIndex).Select(entry =>
            {
                Object item = entry.FindPropertyRelative("Product").objectReferenceValue;
                return (item == null ? "Unknown" : item.name) + " x" + entry.FindPropertyRelative("Stock").intValue
                    + " @" + entry.FindPropertyRelative("Price").intValue;
            }).ToArray();
            CollectionAssert.AreEqual(new[]
            {
                "JumpsuitJanitor x2 @0", "ShoeHiTop x2 @50", "ShoeGaloshes x2 @150", "Janibelt x2 @0", "FlashlightBlue x2 @50",
                "PushBroom x2 @0", "WetFloorSign x6 @0", "LightReplacer x2 @0", "TrashBag x2 @0", "Headset x2 @0",
            }, sold);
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
        public void Replacer_IsHeldAsAPistol()
        {
            GameObject tool = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/Functional/Tools/Custodial/LightReplacer.prefab");
            Assert.IsNotNull(tool.GetComponent<IAimedTool>());
            RangedItemExtension ranged = tool.GetComponent<RangedItemExtension>();
            Assert.IsNull(tool.GetComponent<RangedWeaponItemExtension>(), "it is no gun");
            Assert.AreEqual(WeaponHoldStyle.Pistol, ranged.HoldStyle);
            Assert.AreNotSame(tool.transform, ranged.Muzzle);
            Assert.IsNull(tool.GetComponent<ShotTracer>(), "only /tg/'s bluespace one has a beam");
        }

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

        // /tg/'s least reac_volume to make a floor slip: 1 of lube, 5 of water.
        [TestCase(FloorLiquidSlip.Lube, 1f, true)]
        [TestCase(FloorLiquidSlip.Lube, 0.4f, false)]
        [TestCase(FloorLiquidSlip.Water, 5f, true)]
        [TestCase(FloorLiquidSlip.Water, 2f, false)]
        [TestCase(FloorLiquidSlip.None, 10f, false)]
        public void Spray_CoversATile_WithEnoughThatSlips(FloorLiquidSlip slip, float millilitres, bool covers) =>
            Assert.AreEqual(covers, SprayBottleRules.Covers(slip, millilitres));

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

        // Walls all along x = 1, open floor to their left.
        [TestCase(1f, 4f, 4, 0, 4, TestName = "Spray_AimedAtAWallAhead_GoesAlongItToBesideThere")]
        [TestCase(1f, 0f, 0, 0, 0, TestName = "Spray_AimedAtTheWallBeside_StaysOnItsOwnTile")]
        [TestCase(-2f, 4f, 4, -2, 4, TestName = "Spray_AwayFromAWall_GoesStraight")]
        public void Spray_PastAWall(float x, float z, int tiles, int lastX, int lastZ)
        {
            List<Vector2Int> crossed = new();
            SprayBottleRules.Tiles(Vector2.zero, new Vector2(x, z), SprayBottleRules.SprayRange, crossed,
                (_, next) => next.x == 1 ? SprayStep.Shut : SprayStep.Open);

            Assert.AreEqual(tiles, crossed.Count);
            Assert.AreEqual(new Vector2Int(lastX, lastZ), crossed.Count > 0 ? crossed[^1] : Vector2Int.zero);
        }

        // One wall tile between the sprayer and open floor: round it, to where they aim.
        [Test]
        public void Spray_GoesRoundACorner_AndEndsAtAShutDoor()
        {
            List<Vector2Int> crossed = new();
            Vector2Int wall = new(1, 3);
            SprayBottleRules.Tiles(Vector2.zero, new Vector2(1f, 4f), SprayBottleRules.SprayRange, crossed,
                (_, next) => next == wall ? SprayStep.Shut : SprayStep.Open);
            Assert.AreEqual(new Vector2Int(1, 4), crossed[^1]);
            CollectionAssert.DoesNotContain(crossed, wall);

            SprayBottleRules.Tiles(Vector2.zero, new Vector2(0f, 4f), SprayBottleRules.SprayRange, crossed,
                (_, next) => next.y == 2 ? SprayStep.Last : SprayStep.Open);
            Assert.AreEqual(new[] { new Vector2Int(0, 1), new Vector2Int(0, 2) }, crossed.ToArray());
        }

        [Test]
        public void Spray_ComesDownOnAllItsTiles_NearestFirst_BeforeTheNextSqueeze()
        {
            List<Vector2Int> crossed = new();
            SprayBottleRules.Tiles(Vector2.zero, new Vector2(9f, 0f), SprayBottleRules.SprayRange, crossed);
            float[] lands = crossed.Select(tile => SprayBottleRules.LandsAfter(Vector2.zero, tile)).ToArray();

            Assert.That(lands, Is.Ordered.Ascending);
            Assert.Less(lands[^1] - lands[0], 0.3f, "nearly all at once");
            Assert.Less(lands[^1], SprayBottleRules.Cooldown);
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
