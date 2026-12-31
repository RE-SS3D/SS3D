using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Health;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Which clothes shield the eyes and the ears, and how well (health.md, "Senses").</summary>
    public class SenseProtectionContentTests
    {
        private const string ClothingFolder = "Assets/Content/WorldObjects/Items/Clothing";

        // Guards: a flashbang's counters: sunglasses and a welding mask for the eyes, a security headset for the ears.
        private static readonly Dictionary<string, (int Eyes, int Ears)> Expected = new()
        {
            { "Sunglasses", (1, 0) },
            { "GlassesSecurityHud", (1, 0) },
            { "WeldingMask", (2, 0) },
            { "SyndicateHardsuitHelmet", (2, 0) },
            { "EngineerHardsuitHelmet", (2, 0) },
            { "AtmosHardsuitHelmet", (2, 0) },
            { "MedicalHardsuitHelmet", (2, 0) },
            { "HelmetHardsuitOld", (2, 0) },
            { "HeadsetSecurity", (0, 1) },
            { "HeadsetHeadOfSecurity", (0, 1) },
            { "HeadsetSyndicate", (0, 1) },
            { "HeadsetCaptain", (0, 1) },
            { "HeadsetCentCom", (0, 1) },
        };

        [Test]
        public void TheseClothes_AndNoOthers_ShieldTheSenses()
        {
            Dictionary<string, (int, int)> found = AssetDatabase.FindAssets("t:Prefab", new[] { ClothingFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(path => (Name: Path.GetFileNameWithoutExtension(path), Prefab: AssetDatabase.LoadAssetAtPath<GameObject>(path)))
                .Where(item => item.Prefab.TryGetComponent(out SenseProtectionItemExtension _))
                .ToDictionary(item => item.Name, item => Of(item.Prefab));

            CollectionAssert.AreEquivalent(Expected, found);
        }

        private static (int, int) Of(GameObject prefab)
        {
            SenseProtectionItemExtension protection = prefab.GetComponent<SenseProtectionItemExtension>();
            return (protection.Eyes, protection.Ears);
        }
    }
}
