using System;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    // Guards: a blast's force lands on every zone, bursts a body only from GibForce, and what each set of gear keeps off is enough to save its wearer where the design says so (explosives-destruction §5, armor §2).
    public class BlastInjuryTests
    {
        private const string ClothingFolder = "Assets/Content/WorldObjects/Items/Clothing/";
        private const float OnC4 = 180f;
        private const float BesideC4 = 135f;
        private const float DiagonalToC4 = 180f - (45f * 1.41421356f);

        [Test]
        public void EveryZoneTakesAShare_AndTheyAddUpToTheForce()
        {
            BodyZone[] zones = Enum.GetValues(typeof(BodyZone)).Cast<BodyZone>().ToArray();
            Assert.AreEqual(HealthConstants.ZoneCount, zones.Length);
            Assert.IsTrue(zones.All(zone => BlastInjury.Share(zone) > 0f));
            Assert.AreEqual(1f, zones.Sum(BlastInjury.Share), 0.0001f);
        }

        [TestCase(OnC4, true)]
        [TestCase(BesideC4, true)]
        [TestCase(DiagonalToC4, false)]
        [TestCase(90f, false)]
        [TestCase(BlastInjury.GibForce, true)]
        [TestCase(BlastInjury.GibForce - 0.1f, false)]
        public void WithoutBombArmor_TheForceAloneDecides(float force, bool bursts) => Assert.AreEqual(bursts, Bursts(force));

        [TestCase(BesideC4, "ArmorVestSecurity")]
        [TestCase(BesideC4, "ArmorVestSyndicate")]
        [TestCase(BesideC4, "EngineerHardsuit", "EngineerHardsuitHelmet")]
        [TestCase(BesideC4, "AtmosHardsuit", "AtmosHardsuitHelmet")]
        [TestCase(BesideC4, "MedicalHardsuit", "MedicalHardsuitHelmet")]
        [TestCase(OnC4, "SyndicateHardsuit")]
        [TestCase(OnC4, "SyndicateHardsuit", "SyndicateHardsuitHelmet")]
        public void BombArmor_SavesItsWearer(float force, params string[] worn)
        {
            Assert.IsTrue(Bursts(force), "bare");
            Assert.IsFalse(Bursts(force, worn), "worn");
        }

        [TestCase(BesideC4, "JumpsuitSecurity")]
        [TestCase(OnC4, "ArmorVestSecurity", "HelmetSecurity")]
        [TestCase(OnC4, "EngineerHardsuit", "EngineerHardsuitHelmet")]
        [TestCase(600f, "SyndicateHardsuit", "SyndicateHardsuitHelmet")]
        public void TooLittleBombArmor_DoesNot(float force, params string[] worn) => Assert.IsTrue(Bursts(force, worn));

        [Test]
        public void ABrokenPiece_KeepsNothingOff()
        {
            Assert.AreEqual(0.65f, BlastInjury.Passed(0.35f, 1f), 0.0001f);
            Assert.AreEqual(1f, BlastInjury.Passed(0.35f, 0f));
        }

        private static bool Bursts(float force, params string[] worn)
        {
            float[] passed = Enumerable.Repeat(1f, HealthConstants.ZoneCount).ToArray();
            foreach (string prefab in worn)
            {
                ArmorProfile armor = AssetDatabase.LoadAssetAtPath<GameObject>(ClothingFolder + prefab + ".prefab")
                    .GetComponent<ArmorItemExtension>().Profile;
                for (int i = 0; i < passed.Length; i++)
                {
                    if (armor.CoveredZones.Contains((BodyZone)i))
                        passed[i] *= BlastInjury.Passed(armor.BombArmor, armor.MaxIntegrity);
                }
            }

            return BlastInjury.Bursts(BlastInjury.ForceThrough(force, passed));
        }
    }
}
