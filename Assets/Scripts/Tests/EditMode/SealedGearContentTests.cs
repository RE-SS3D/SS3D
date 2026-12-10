using NUnit.Framework;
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
        public void TheHardsuitKeepsBloodInBelowTheHead(string prefab, BodyZone zone, bool keptIn)
        {
            IBloodCover cover = AssetDatabase.LoadAssetAtPath<GameObject>(ClothingFolder + prefab + ".prefab")
                .GetComponent<IBloodCover>();

            Assert.AreEqual(keptIn, cover.BloodKeptIn.Contains(zone));
        }
    }
}
