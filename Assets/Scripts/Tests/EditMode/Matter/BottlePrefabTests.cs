using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The bottles of alcohol (chemistry.md §3, §4a): each comes full of its own drink, and carries its broken self, hidden, to
    /// swap to when it breaks.
    /// </summary>
    public sealed class BottlePrefabTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/Alcohol/";
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        [TestCase("ChateauDeBatonPremiumCognac", "cognac", 750f)]
        [TestCase("OriginalFrenchWine", "french_wine", 750f)]
        [TestCase("DoublebeardBeardedSpecialWine", "wine", 750f)]
        [TestCase("Tequilla", "tequila", 750f)]
        [TestCase("TanguskaTripleDistilled", "vodka", 750f)]
        [TestCase("RobertRobustsCoffeeLiqueur", "kahlua", 750f)]
        [TestCase("MagmAle", "ale", 330f)]
        [TestCase("SpaceBeer", "beer", 330f)]
        public void Bottle_IsFullOfItsOwnDrink(string name, string reagentId, float capacityMl)
        {
            GameObject prefab = Load(name);
            SubstanceContainer container = prefab.GetComponent<SubstanceContainer>();
            SerializedObject data = new(container);
            Assert.That(data.FindProperty("_defaultVolumeMl").floatValue, Is.EqualTo(capacityMl));
            SerializedProperty mixture = data.FindProperty("_initialMixture");
            Assert.That(mixture.arraySize, Is.EqualTo(1));
            Assert.That(mixture.GetArrayElementAtIndex(0).FindPropertyRelative("ReagentId").stringValue, Is.EqualTo(reagentId));
            Assert.That(mixture.GetArrayElementAtIndex(0).FindPropertyRelative("VolumeMl").floatValue, Is.EqualTo(capacityMl));
            Assert.That(container.Drinkable && container.Refillable && container.Drainable && container.StartsOpen, Is.True);
            Assert.That(container.TransferAmountMl, Is.GreaterThan(0));
            Assert.That(container.TransferStepsMl.Last(), Is.EqualTo((int)capacityMl), "it pours out whole");
            Assert.That(prefab.GetComponent<ItemHoldStyle>().Style, Is.EqualTo(HoldStyle.Soda), "held upright");

            var registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            registry.Initialize();
            Assert.That(registry.TryGet(registry.IndexOf(reagentId), out ReagentDefinition drink), Is.True);
            Assert.That(drink.AlcoholStrength, Is.GreaterThan(0f));
        }

        [TestCase("ChateauDeBatonPremiumCognac")]
        [TestCase("OriginalFrenchWine")]
        [TestCase("DoublebeardBeardedSpecialWine")]
        [TestCase("Tequilla")]
        [TestCase("TanguskaTripleDistilled")]
        [TestCase("RobertRobustsCoffeeLiqueur")]
        [TestCase("MagmAle")]
        [TestCase("SpaceBeer")]
        public void Bottle_BreaksIntoItsBrokenSelf(string name)
        {
            GameObject prefab = Load(name);
            SerializedObject spill = new(prefab.GetComponent<Spillable>());
            Assert.That(spill.FindProperty("_shatterSpeed").floatValue, Is.EqualTo(ShatterRules.GlassSpeed));

            SerializedObject bottle = new(prefab.GetComponent<BreakableBottle>());
            var whole = (GameObject)bottle.FindProperty("_whole").objectReferenceValue;
            var broken = (GameObject)bottle.FindProperty("_broken").objectReferenceValue;
            Assert.That(whole.activeSelf && !broken.activeSelf, Is.True, "it starts whole");
            Assert.That(MeshOf(whole).name, Is.EqualTo(name));
            Assert.That(MeshOf(broken).name, Is.EqualTo(name + "Broken"));
            Assert.That(MeshOf(broken).bounds.max.y, Is.EqualTo(MeshOf(whole).bounds.max.y).Within(0.002f), "the neck stays where it was");
            Assert.That(MeshOf(broken).bounds.min.y, Is.GreaterThan(MeshOf(whole).bounds.min.y), "the bottom is gone");
            Assert.That(prefab.GetComponent<Collider>(), Is.Null, "each half brings its own collider");
        }

        // Its collider is the shape that is drawn.
        private static Mesh MeshOf(GameObject part)
        {
            Mesh mesh = part.GetComponent<MeshFilter>().sharedMesh;
            MeshCollider solid = part.GetComponent<MeshCollider>();
            Assert.That(solid.sharedMesh, Is.EqualTo(mesh));
            Assert.That(solid.convex, Is.True);
            return mesh;
        }

        private static GameObject Load(string name)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
            Assert.That(prefab, Is.Not.Null, name);
            return prefab;
        }
    }
}
