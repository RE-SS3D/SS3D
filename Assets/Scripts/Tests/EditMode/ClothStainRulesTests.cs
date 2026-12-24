using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEditor;
using UnityEngine;
using Cloth = SS3D.Systems.Inventory.Containers.Cloth;

namespace EditorTests
{
    /// <summary>A wearer's blood soaking into their clothes (health.md §5, <see cref="ClothStainRules"/>).</summary>
    public sealed class ClothStainRulesTests
    {
        private const int Chest = (int)BodyZone.Chest;

        [Test]
        public void BleedingWound_StainsAtOnce_ThenPours_AndTheStainOutlivesIt()
        {
            float[] levels = new float[HealthConstants.ZoneCount];
            HealthDebugDetail wounds = Wounded(50f, 1f);
            ClothStainRules.Soak(levels, wounds, BodyZoneMask.Chest, false, 0.5f);
            float first = levels[Chest];
            Assert.That(first, Is.GreaterThanOrEqualTo(LimbDamageLook.Cut(wounds.Chest)));

            ClothStainRules.Soak(levels, wounds, BodyZoneMask.Chest, false, 10f);
            float poured = levels[Chest];
            Assert.That(poured, Is.GreaterThan(first));

            ClothStainRules.Soak(levels, Wounded(0f, 0f), BodyZoneMask.Chest, false, 10f);
            Assert.That(levels[Chest], Is.EqualTo(poured), "healing doesn't clean cloth");
        }

        [Test]
        public void BandagedWound_LeavesCleanClothesClean()
        {
            float[] levels = new float[HealthConstants.ZoneCount];
            ClothStainRules.Soak(levels, Wounded(50f, 0f), BodyZoneMask.Chest, false, 10f);
            Assert.That(levels[Chest], Is.Zero);
        }

        [Test]
        public void DeadBody_StainsButDoesNotPour()
        {
            float[] levels = new float[HealthConstants.ZoneCount];
            HealthDebugDetail wounds = Wounded(50f, 1f);
            ClothStainRules.Soak(levels, wounds, BodyZoneMask.Chest, true, 100f);
            Assert.That(levels[Chest], Is.EqualTo(LimbDamageLook.Cut(wounds.Chest)));
        }

        [Test]
        public void Coat_SparesTheJumpsuitUnderIt()
        {
            BodyZoneMask coat = ClothStainRules.SuitCover(BodyZoneMask.None, coversLegs: false);
            Assert.That(ClothStainRules.Zones(ClothType.Jumpsuit, BodyZoneMask.None).Contains(BodyZone.Chest), Is.True);
            Assert.That(ClothStainRules.Zones(ClothType.Jumpsuit, coat).Contains(BodyZone.Chest), Is.False);
            Assert.That(ClothStainRules.Zones(ClothType.Jumpsuit, coat).Contains(BodyZone.LeftLeg), Is.True);
            Assert.That(ClothStainRules.Zones(ClothType.ExoSuit, coat).Contains(BodyZone.Chest), Is.True);
            Assert.That(ClothStainRules.Zones(ClothType.Backpack, BodyZoneMask.None), Is.EqualTo(BodyZoneMask.None));
        }

        [TestCase("RadiationSuit", true)]
        [TestCase("BiosuitJanitor", true)]
        [TestCase("LabCoat", false)]
        public void LegWound_StainsTheSuitThatCoversIt_ElseTheJumpsuit(string suit, bool onSuit)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Content/WorldObjects/Items/Clothing/{suit}.prefab");
            BodyZoneMask cover = ClothStainRules.SuitCover(BodyZoneMask.None, prefab.GetComponent<Cloth>().CoversLegs);
            Assert.That(ClothStainRules.Zones(ClothType.ExoSuit, cover).Contains(BodyZone.LeftLeg), Is.EqualTo(onSuit));
            Assert.That(ClothStainRules.Zones(ClothType.Jumpsuit, cover).Contains(BodyZone.LeftLeg), Is.EqualTo(!onSuit));
        }

        private static HealthDebugDetail Wounded(float brute, float bleedingRate) =>
            new() { Chest = new ZoneDamageState { Brute = brute, BleedingRate = bleedingRate } };
    }
}
