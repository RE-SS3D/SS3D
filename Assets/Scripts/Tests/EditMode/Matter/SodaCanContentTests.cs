using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>Every soda can prefab is full of its own drink (chemistry.md §4a), not the one its base can holds.</summary>
    public sealed class SodaCanContentTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Soda";
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const float CanMl = 330f;

        [TestCase("SodaCanGeneric", "soda_water")]
        [TestCase("SodaCanCola", "space_cola")]
        [TestCase("SodaCanBeepsSoda", "beeps_soda")]
        [TestCase("SodaCanBeepyLime", "lemon_lime")]
        [TestCase("SodaCanCannedLaughter", "laughter")]
        [TestCase("SodaCanDukePurpleTea", "tea")]
        [TestCase("SodaCanTonic", "tonic_water")]
        [TestCase("SodaCanCannedAir", "oxygen")]
        public void Can_IsFullOfItsOwnDrink(string can, string reagentId)
        {
            (string id, float ml) = ContentsOf(AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{can}.prefab"));

            Assert.That(id, Is.EqualTo(reagentId));
            Assert.That(ml, Is.EqualTo(CanMl));
        }

        [Test]
        public void NoTwoCans_HoldTheSame_AndEachHoldsARegisteredReagent()
        {
            var registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            registry.Initialize();
            List<GameObject> cans = AssetDatabase.FindAssets("t:Prefab", new[] { Folder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)))
                .ToList();
            Assert.That(cans, Is.Not.Empty);

            var holders = new Dictionary<string, string>();
            foreach (GameObject can in cans)
            {
                (string id, float _) = ContentsOf(can);
                Assert.That(registry.IndexOf(id), Is.Not.EqualTo(ReagentRegistry.None), $"{can.name} holds the unknown reagent {id}");
                Assert.That(holders.TryAdd(id, can.name), Is.True, $"{can.name} holds {id}, and so does another can");
            }
        }

        private static (string Id, float Ml) ContentsOf(GameObject can)
        {
            SerializedProperty mixture = new SerializedObject(can.GetComponent<SubstanceContainer>()).FindProperty("_initialMixture");
            Assert.That(mixture.arraySize, Is.EqualTo(1), can.name);
            SerializedProperty entry = mixture.GetArrayElementAtIndex(0);
            return (entry.FindPropertyRelative("ReagentId").stringValue, entry.FindPropertyRelative("VolumeMl").floatValue);
        }
    }
}
