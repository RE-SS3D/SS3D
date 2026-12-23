using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using UnityEditor;
using UnityEngine;
using Cloth = SS3D.Systems.Inventory.Containers.Cloth;

namespace EditorTests
{
    /// <summary>
    /// What an intact body shows when dressed from the item alone (the character preview): pairs on both sides,
    /// an earpiece on the left ear only, as the in-game ears slot does.
    /// </summary>
    public class IntactBodyClothingTests
    {
        private const string Clothing = "Assets/Content/WorldObjects/Items/Clothing/";

        private static Cloth Load(string item)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Clothing + item + ".prefab");
            Assert.That(prefab, Is.Not.Null, item);
            return prefab.GetComponent<Cloth>();
        }

        [TestCase("Headset")]
        [TestCase("HeadsetEngineering")]
        [TestCase("HeadsetMedical")]
        [TestCase("HeadsetCaptain")]
        [TestCase("HeadsetSecurity")]
        [TestCase("HeadsetScience")]
        [TestCase("HeadsetService")]
        [TestCase("HeadsetSupply")]
        [TestCase("HeadsetSyndicate")]
        [TestCase("HeadsetCentCom")]
        [TestCase("HeadsetClown")]
        [TestCase("HeadsetMime")]
        [TestCase("HeadsetHeadOfSecurity")]
        [TestCase("HeadsetAtmospheric")]
        [TestCase("HeadsetChiefEngineer")]
        [TestCase("HeadsetChiefMedicalOfficer")]
        [TestCase("HeadsetResearchDirector")]
        [TestCase("HeadsetQuartermaster")]
        [TestCase("HeadsetHeadOfPersonnel")]
        public void Headset_ShowsOnLeftEarOnly(string item)
        {
            Cloth headset = Load(item);

            Assert.That(PairedClothing.ShowsOnIntactBody(headset, ClothType.EarLeft, out Mesh left), Is.True);
            Assert.That(left, Is.Not.Null);
            Assert.That(PairedClothing.ShowsOnIntactBody(headset, ClothType.EarRight, out _), Is.False);
        }

        [TestCase("ShoeJackboots", ClothType.ShoeLeft, ClothType.ShoeRight)]
        [TestCase("GloveInsulated", ClothType.GloveLeft, ClothType.GloveRight)]
        public void Pair_ShowsOnBothSides(string item, ClothType left, ClothType right)
        {
            Cloth pair = Load(item);

            Assert.That(PairedClothing.ShowsOnIntactBody(pair, left, out _), Is.True);
            Assert.That(PairedClothing.ShowsOnIntactBody(pair, right, out _), Is.True);
        }
    }
}
