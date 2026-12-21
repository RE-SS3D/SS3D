using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    public class SealedGearContentTests
    {
        private const string ClothingFolder = "Assets/Content/WorldObjects/Items/Clothing/";

        [TestCase("SyndicateHardsuit", BodyZone.Chest, true)]
        [TestCase("SyndicateHardsuit", BodyZone.LeftLeg, true)]
        [TestCase("SyndicateHardsuit", BodyZone.Head, false)]
        [TestCase("SyndicateHardsuitHelmet", BodyZone.Head, false)]
        [TestCase("AtmosHardsuit", BodyZone.Chest, true)]
        [TestCase("AtmosHardsuitHelmet", BodyZone.Head, false)]
        [TestCase("EngineerHardsuit", BodyZone.Chest, true)]
        [TestCase("EngineerHardsuitHelmet", BodyZone.Head, false)]
        [TestCase("MedicalHardsuit", BodyZone.Chest, true)]
        [TestCase("MedicalHardsuitHelmet", BodyZone.Head, false)]
        public void TheHardsuitKeepsBloodInBelowTheHead(string prefab, BodyZone zone, bool keptIn)
        {
            IBloodCover cover = AssetDatabase.LoadAssetAtPath<GameObject>(ClothingFolder + prefab + ".prefab")
                .GetComponent<IBloodCover>();

            Assert.AreEqual(keptIn, cover.BloodKeptIn.Contains(zone));
        }

        private const BodyZoneMask BelowTheHead = BodyZoneMask.Chest | BodyZoneMask.LeftArm | BodyZoneMask.RightArm
            | BodyZoneMask.LeftLeg | BodyZoneMask.RightLeg | BodyZoneMask.Groin;

        // Guards: each set has /tg/'s hardsuit in what it absorbs, how much fire it keeps out, whether it keeps radiation out, whether it flies, how much it slows and whether it clicks (armor §3).
        [TestCase("SyndicateHardsuit", 8f, 5f, 0.7f, BodyZoneMask.None, true, 1f, false)]
        [TestCase("SyndicateHardsuitHelmet", 8f, 5f, 0.7f, BodyZoneMask.None, false, 1f, false)]
        [TestCase("AtmosHardsuit", 3f, 2f, 1f, BodyZoneMask.None, false, HealthConstants.HardsuitSpeedFactor, true)]
        [TestCase("AtmosHardsuitHelmet", 3f, 2f, 1f, BodyZoneMask.None, false, 1f, false)]
        [TestCase("EngineerHardsuit", 3f, 2f, 0.7f, BelowTheHead, false, HealthConstants.HardsuitSpeedFactor, true)]
        [TestCase("EngineerHardsuitHelmet", 3f, 2f, 0.7f, BodyZoneMask.Head, false, 1f, false)]
        [TestCase("MedicalHardsuit", 3f, 2f, 0.7f, BodyZoneMask.None, false, HealthConstants.LightHardsuitSpeedFactor, false)]
        [TestCase("MedicalHardsuitHelmet", 3f, 2f, 0.7f, BodyZoneMask.None, false, 1f, false)]
        public void TheHardsuitHasItsSetsStats(string prefab, float brute, float burn, float heat, BodyZoneMask radiation, bool jetpack,
            float speed, bool geiger)
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(ClothingFolder + prefab + ".prefab");
            ArmorProfile armor = root.GetComponent<ArmorItemExtension>().Profile;

            Assert.AreEqual(brute, armor.BruteAbsorption, "brute absorption");
            Assert.AreEqual(burn, armor.BurnAbsorption, "burn absorption");
            Assert.AreEqual(heat, root.GetComponent<SealedGearItemExtension>().HeatProtection, "heat protection");
            Assert.AreEqual(radiation, root.TryGetComponent(out RadiationProtection shield) ? shield.Covers : BodyZoneMask.None, "radiation kept out");
            Assert.AreEqual(jetpack, root.GetComponent<JetpackItemExtension>() != null, "jetpack");
            Assert.AreEqual(speed, root.TryGetComponent(out SlowdownItemExtension slowdown) ? slowdown.SpeedFactor : 1f, "speed");
            Assert.AreEqual(geiger, root.GetComponent<SuitGeiger>() != null, "geiger");
            if (!geiger)
                return;

            SerializedObject clicks = new(root.GetComponent<SuitGeiger>());
            Assert.IsNotNull(clicks.FindProperty("_clicks").objectReferenceValue, "click source");
            SerializedProperty samples = clicks.FindProperty("_samples");
            Assert.AreEqual(4 * GeigerCounterModel.SamplesPerLevel, samples.arraySize, "click samples");
            for (int i = 0; i < samples.arraySize; i++)
                Assert.IsNotNull(samples.GetArrayElementAtIndex(i).objectReferenceValue, "click sample " + i);
        }
    }
}
