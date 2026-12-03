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
    /// Structures resist weapon hits after SS14's material modifier sets, and weapons carry SS14's damage, so guns
    /// breach slower than charges (playtest feedback, 2026-12-03) and hand tools don't dent steel walls.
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
        public void Modifier_TakesTheFlatReductionBeforeTheCoefficient()
        {
            var modifier = new StructuralDamageModifier(4f, 0.7f);

            Assert.AreEqual(1.96f, modifier.Apply(6.8f), 0.001f);
            Assert.AreEqual(0f, modifier.Apply(3f), "a hit never heals the wall");
        }

        [Test]
        public void SteelStatic_ResistsEveryKind_AndBulletsMost()
        {
            StructuralResistance steel = StructuralIntegrityRules.SteelStatic;
            Assert.AreEqual(2.8f, steel.Apply(6.8f, StructuralDamageKind.Heat), 0.001f);
            Assert.AreEqual(2.8f, steel.Apply(6.8f, StructuralDamageKind.Blunt), 0.001f);
            Assert.AreEqual(1.96f, steel.Apply(6.8f, StructuralDamageKind.Piercing), 0.001f);
        }

        [Test]
        public void ResolveResistance_PicksTheMaterialsSet()
        {
            AssertSet(StructuralIntegrityRules.SteelStatic, Turf(TileObjectGenericType.Wall, "SteelWall"));
            AssertSet(StructuralIntegrityRules.SteelStatic, Turf(TileObjectGenericType.Door, "AirlockEngineering"));
            AssertSet(StructuralIntegrityRules.SteelStatic, Turf(TileObjectGenericType.Door, "AirlockEngineeringGlass"));
            AssertSet(StructuralIntegrityRules.PlasteelStatic, Turf(TileObjectGenericType.Wall, "SteelWallReinforced", reinforced: true));
            AssertSet(StructuralIntegrityRules.Glass, Turf(TileObjectGenericType.Wall, "SteelWindow"));
            AssertSet(StructuralIntegrityRules.GlassReinforced, Turf(TileObjectGenericType.Wall, "SteelWindowReinforced", reinforced: true));
            AssertSet(StructuralIntegrityRules.Steel, Table(TileObjectSpecificType.Steel));
            AssertSet(StructuralIntegrityRules.Wood, Table(TileObjectSpecificType.Wood));
            AssertSet(StructuralIntegrityRules.Glass, Table(TileObjectSpecificType.Glass));
        }

        [TestCase(StructuralDamageSource.Blast)]
        [TestCase(StructuralDamageSource.Console)]
        public void ResolveLandedForce_BlastsAndConsoleIgnoreResistance(StructuralDamageSource source)
        {
            TileObjectSo wall = Turf(TileObjectGenericType.Wall, "SteelWallReinforced", reinforced: true);
            Assert.AreEqual(5f, StructuralIntegrityRules.ResolveLandedForce(wall, 5f, source, StructuralDamageKind.Piercing), 0.001f);
        }

        [Test]
        public void SteelWall_TakesAboutSs14sRoundCount()
        {
            // SS14: (17 - 10) x 0.7 = 4.9 a rifle round against a 250 wall, 52 rounds.
            TileObjectSo wall = Turf(TileObjectGenericType.Wall, "SteelWall");
            int rifle = ShotsToBreak(wall, RangedWeaponProfile.M4);
            Assert.That(rifle, Is.InRange(45, 60));
            Assert.That(rifle, Is.GreaterThan(RangedWeaponProfile.M4.MagazineSize), "one magazine can't open a steel wall");
            Assert.That(ShotsToBreak(wall, RangedWeaponProfile.SecurityPistol), Is.GreaterThan(rifle));
            Assert.That(ShotsToBreak(wall, RangedWeaponProfile.LaserRifle), Is.InRange(30, 40));
        }

        [Test]
        public void ReinforcedWall_ShrugsOffSmallArms()
        {
            TileObjectSo wall = Turf(TileObjectGenericType.Wall, "SteelWallReinforced", reinforced: true);
            wall.structuralMaxIntegrity = 160f;
            Assert.That(ShotsToBreak(wall, RangedWeaponProfile.M4), Is.GreaterThan(250));
        }

        [Test]
        public void HandWeapons_NeverDentSteelWallsOrDoors()
        {
            // SS14: every hand weapon's damage sits at or under SteelStaticMod's flat 10.
            MeleeWeaponProfile[] weapons =
            {
                MeleeWeaponProfile.Fists, MeleeWeaponProfile.Improvised, MeleeWeaponProfile.Crowbar,
                MeleeWeaponProfile.Hatchet, MeleeWeaponProfile.KitchenKnife, MeleeWeaponProfile.StunBaton,
            };
            foreach (MeleeWeaponProfile weapon in weapons)
            {
                foreach (TileObjectSo target in new[] { Turf(TileObjectGenericType.Wall, "SteelWall"), Turf(TileObjectGenericType.Door, "AirlockEngineering") })
                {
                    Assert.Zero(Landed(target, weapon), target.NameString);
                }
            }
        }

        [Test]
        public void HandWeapons_BreakFurnitureTheSs14Way()
        {
            // SS14 steel table (40, SteelMod): crowbar (8 - 5) = 3 a swing, 14 swings.
            Assert.AreEqual(14, SwingsToBreak(Table(TileObjectSpecificType.Steel), MeleeWeaponProfile.Crowbar));
            // SS14 wood table (40, WoodMod): a hatchet's blade bites 1.5x.
            Assert.That(SwingsToBreak(Table(TileObjectSpecificType.Wood), MeleeWeaponProfile.Hatchet), Is.InRange(2, 4));
            // SS14 glass table (5, GlassMod): blunt shatters glass 1.5x, so a punch does it.
            Assert.AreEqual(1, SwingsToBreak(Table(TileObjectSpecificType.Glass), MeleeWeaponProfile.Fists));
            // SS14 window (80, GlassMod): about eleven punches.
            Assert.That(SwingsToBreak(Turf(TileObjectGenericType.Wall, "SteelWindow"), MeleeWeaponProfile.Fists), Is.InRange(10, 12));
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

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, MeleeWeaponProfile.Crowbar.StructuralForce, StructuralDamageSource.Melee),
                "a crowbar still strikes the wall");
            Assert.IsTrue(service.TryGetIntegrity(coord, out _, out float remaining, out _));
            Assert.AreEqual(100f, remaining, 0.001f);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, RangedWeaponProfile.M4.StructuralForce, StructuralDamageSource.Ranged,
                StructuralDamageKind.Piercing));
            Assert.IsTrue(service.TryGetIntegrity(coord, out _, out remaining, out _));
            Assert.AreEqual(100f - 1.96f, remaining, 0.001f);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 10f, StructuralDamageSource.Blast));
            Assert.IsTrue(service.TryGetIntegrity(coord, out _, out remaining, out _));
            Assert.AreEqual(100f - 1.96f - 10f, remaining, 0.001f);
        }

        [TestCase("Weapons/M4")]
        [TestCase("Weapons/C20R")]
        [TestCase("Weapons/Stechkin")]
        [TestCase("Weapons/SecurityPistol")]
        [TestCase("Weapons/LaserRifle")]
        [TestCase("Weapons/IonRifle")]
        public void GunPrefab_CarriesItsCodeStructuralForce(string path)
        {
            // Prefabs serialize their own profile copy; a recipe re-run or a hand edit must keep it in step.
            string name = path.Substring(path.LastIndexOf('/') + 1);
            var code = (RangedWeaponProfile)typeof(RangedWeaponProfile).GetProperty(name)!.GetValue(null);
            Assert.AreEqual(code.StructuralForce, LoadItem(path).GetComponent<RangedWeaponItemExtension>().Profile.StructuralForce, 0.0001f);
        }

        [TestCase("Functional/Tools/Engineering/Crowbar", "Crowbar")]
        [TestCase("Functional/Tools/Botany/Hatchet", "Hatchet")]
        [TestCase("Functional/Tools/Kitchen/KitchenKnife", "KitchenKnife")]
        [TestCase("Weapons/StunBaton", "StunBaton")]
        public void MeleePrefab_CarriesItsCodeStructuralForce(string path, string profile)
        {
            var code = (MeleeWeaponProfile)typeof(MeleeWeaponProfile).GetProperty(profile)!.GetValue(null);
            Assert.AreEqual(code.StructuralForce, LoadItem(path).GetComponentInChildren<MeleeWeaponItemExtension>().Profile.StructuralForce, 0.0001f);
            Assert.AreEqual(code.StructuralKind, LoadItem(path).GetComponentInChildren<MeleeWeaponItemExtension>().Profile.StructuralKind,
                "The prefab's brute type is the kind a structure takes");
        }

        private static GameObject LoadItem(string path)
        {
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/" + path + ".prefab");
            Assert.NotNull(prefab, path);
            return prefab;
        }

        private static void AssertSet(StructuralResistance expected, TileObjectSo so)
        {
            StructuralResistance actual = StructuralIntegrityRules.ResolveResistance(so);
            foreach (StructuralDamageKind kind in System.Enum.GetValues(typeof(StructuralDamageKind)))
            {
                Assert.AreEqual(expected.For(kind).FlatReduction, actual.For(kind).FlatReduction, 0.0001f, $"{so.NameString} {kind}");
                Assert.AreEqual(expected.For(kind).Coefficient, actual.For(kind).Coefficient, 0.0001f, $"{so.NameString} {kind}");
            }
        }

        private static TileObjectSo Turf(TileObjectGenericType type, string name, bool reinforced = false)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, name);
            so.genericType = type;
            so.specificType = TileObjectSpecificType.Steel;
            so.reinforced = reinforced;
            return so;
        }

        private static TileObjectSo Table(TileObjectSpecificType material)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "Table" + material);
            so.genericType = TileObjectGenericType.Table;
            so.specificType = material;
            return so;
        }

        private static float Landed(TileObjectSo so, MeleeWeaponProfile weapon)
        {
            return StructuralIntegrityRules.ResolveLandedForce(so, weapon.ResolveStructuralForce(), StructuralDamageSource.Melee,
                weapon.StructuralKind);
        }

        private static int SwingsToBreak(TileObjectSo so, MeleeWeaponProfile weapon)
        {
            float perSwing = Landed(so, weapon);
            Assert.Greater(perSwing, 0f);
            return Mathf.CeilToInt(StructuralIntegrityRules.ResolveMaxIntegrity(so) / perSwing - 0.0001f);
        }

        private static int ShotsToBreak(TileObjectSo so, RangedWeaponProfile profile)
        {
            float perShot = StructuralIntegrityRules.ResolveLandedForce(so, profile.ResolveStructuralForce(),
                StructuralDamageSource.Ranged, profile.StructuralKind);
            Assert.Greater(perShot, 0f);
            return Mathf.CeilToInt(StructuralIntegrityRules.ResolveMaxIntegrity(so) / perShot);
        }
    }
}
