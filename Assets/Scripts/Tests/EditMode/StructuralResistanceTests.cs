using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// Walls and doors resist weapon hits after SS14's steel and plasteel modifier sets, so guns breach slower than
    /// charges (playtest feedback, 2026-12-03).
    /// </summary>
    public class StructuralResistanceTests
    {
        private List<GameObject> _instantiated;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void Apply_TakesTheFlatReductionBeforeThePiercingCoefficient()
        {
            var resistance = new StructuralResistance(4f, 0.7f);

            Assert.AreEqual(2.8f, resistance.Apply(6.8f, piercing: false), 0.001f);
            Assert.AreEqual(1.96f, resistance.Apply(6.8f, piercing: true), 0.001f);
            Assert.AreEqual(0f, resistance.Apply(3f, piercing: true), "a hit never heals the wall");
        }

        [Test]
        public void ResolveResistance_WallsAndDoorsResist_WindowsAndTablesDoNot()
        {
            Assert.AreEqual(StructuralIntegrityRules.Steel, StructuralIntegrityRules.ResolveResistance(Turf(TileObjectGenericType.Wall, "SteelWall")));
            Assert.AreEqual(StructuralIntegrityRules.Steel, StructuralIntegrityRules.ResolveResistance(Turf(TileObjectGenericType.Door, "AirlockEngineering")));
            Assert.AreEqual(StructuralIntegrityRules.Steel, StructuralIntegrityRules.ResolveResistance(Turf(TileObjectGenericType.Door, "AirlockEngineeringGlass")));
            Assert.AreEqual(StructuralIntegrityRules.Reinforced, StructuralIntegrityRules.ResolveResistance(Turf(TileObjectGenericType.Wall, "SteelWallReinforced", reinforced: true)));
            Assert.AreEqual(StructuralResistance.None, StructuralIntegrityRules.ResolveResistance(Turf(TileObjectGenericType.Wall, "SteelWindow")));
            Assert.AreEqual(StructuralResistance.None, StructuralIntegrityRules.ResolveResistance(Turf(TileObjectGenericType.Wall, "SteelWindowReinforced", reinforced: true)));

            TileObjectSo table = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "TableSteel");
            table.genericType = TileObjectGenericType.Table;
            table.specificType = TileObjectSpecificType.Steel;
            Assert.AreEqual(StructuralResistance.None, StructuralIntegrityRules.ResolveResistance(table));
        }

        [TestCase(StructuralDamageSource.Blast)]
        [TestCase(StructuralDamageSource.Console)]
        public void ResolveLandedForce_BlastsAndConsoleIgnoreResistance(StructuralDamageSource source)
        {
            TileObjectSo wall = Turf(TileObjectGenericType.Wall, "SteelWallReinforced", reinforced: true);
            Assert.AreEqual(5f, StructuralIntegrityRules.ResolveLandedForce(wall, 5f, source, piercing: true), 0.001f);
        }

        [Test]
        public void SteelWall_TakesAboutSs14sRoundCount()
        {
            // SS14: (17 - 10) x 0.7 = 4.9 a rifle round against a 250 wall, 52 rounds.
            int rifle = ShotsToBreak(Turf(TileObjectGenericType.Wall, "SteelWall"), RangedWeaponProfile.M4);
            Assert.That(rifle, Is.InRange(45, 60));
            Assert.That(rifle, Is.GreaterThan(RangedWeaponProfile.M4.MagazineSize), "one magazine can't open a steel wall");
            Assert.That(ShotsToBreak(Turf(TileObjectGenericType.Wall, "SteelWall"), RangedWeaponProfile.SecurityPistol), Is.GreaterThan(rifle));
            Assert.That(ShotsToBreak(Turf(TileObjectGenericType.Wall, "SteelWall"), RangedWeaponProfile.LaserRifle), Is.InRange(30, 40));
        }

        [Test]
        public void ReinforcedWall_ShrugsOffSmallArms()
        {
            TileObjectSo wall = Turf(TileObjectGenericType.Wall, "SteelWallReinforced", reinforced: true);
            wall.structuralMaxIntegrity = 160f;
            Assert.That(ShotsToBreak(wall, RangedWeaponProfile.M4), Is.GreaterThan(250));
        }

        [Test]
        public void Service_ResistedHitStillLands_AndBlastIsUnresisted()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 wallPos = new Vector3(1, 0, 1);
            TileMapTestUtilities.PlacePlenum(context, wallPos);
            TileMapTestUtilities.PlaceAirtightWall(context, wallPos);
            var service = new StructuralDamageService(context.Query, context.Construction);
            TileCoord coord = context.Query.WorldToTile(wallPos);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 3f, StructuralDamageSource.Melee), "a fist still strikes the wall");
            Assert.IsTrue(service.TryGetIntegrity(coord, out _, out float remaining, out _));
            Assert.AreEqual(100f, remaining, 0.001f);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, RangedWeaponProfile.M4.StructuralForce, StructuralDamageSource.Ranged, piercing: true));
            Assert.IsTrue(service.TryGetIntegrity(coord, out _, out remaining, out _));
            Assert.AreEqual(100f - 1.96f, remaining, 0.001f);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 10f, StructuralDamageSource.Blast));
            Assert.IsTrue(service.TryGetIntegrity(coord, out _, out remaining, out _));
            Assert.AreEqual(100f - 1.96f - 10f, remaining, 0.001f);
        }

        [TestCase("M4")]
        [TestCase("C20R")]
        [TestCase("Stechkin")]
        [TestCase("SecurityPistol")]
        [TestCase("LaserRifle")]
        [TestCase("IonRifle")]
        public void GunPrefab_CarriesItsCodeStructuralForce(string name)
        {
            // Prefabs serialize their own profile copy; a recipe re-run or a hand edit must keep it in step.
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/Weapons/" + name + ".prefab");
            Assert.NotNull(prefab);
            var code = (RangedWeaponProfile)typeof(RangedWeaponProfile).GetProperty(name)!.GetValue(null);
            Assert.AreEqual(code.StructuralForce, prefab.GetComponent<RangedWeaponItemExtension>().Profile.StructuralForce, 0.0001f);
        }

        private static TileObjectSo Turf(TileObjectGenericType type, string name, bool reinforced = false)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, name);
            so.genericType = type;
            so.specificType = TileObjectSpecificType.Steel;
            so.reinforced = reinforced;
            return so;
        }

        private static int ShotsToBreak(TileObjectSo so, RangedWeaponProfile profile)
        {
            float perShot = StructuralIntegrityRules.ResolveLandedForce(so, profile.ResolveStructuralForce(),
                StructuralDamageSource.Ranged, profile.IsPiercing);
            Assert.Greater(perShot, 0f);
            return Mathf.CeilToInt(StructuralIntegrityRules.ResolveMaxIntegrity(so) / perShot);
        }
    }
}
