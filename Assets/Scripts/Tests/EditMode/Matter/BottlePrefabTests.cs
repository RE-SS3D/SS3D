using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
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
        private const string VendorPath = "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorBoozeOMat.prefab";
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

        /// <summary>/tg/'s boozeomat.dm stock and glassbottle.dm prices, for the bottles the game has.</summary>
        [Test]
        public void BoozeOMat_SellsTheEight_AtTgPrices()
        {
            using SerializedObject vendor = new(AssetDatabase.LoadAssetAtPath<GameObject>(VendorPath).GetComponent<VendingMachineController>());
            Assert.That(vendor.FindProperty("_department").intValue, Is.EqualTo((int)Department.Service));
            Assert.That(vendor.FindProperty("_price").intValue, Is.EqualTo(45));
            Assert.That(vendor.FindProperty("_premiumPrice").intValue, Is.EqualTo(100));
            AccessMask needed = new(vendor.FindProperty("_requiredAccessBits").ulongValue);
            Assert.That(needed, Is.EqualTo(AccessMask.FromLevels(AccessLevel.Bar, AccessLevel.Command)), "either will do");
            Assert.That(AccessOf("Bartender").HasAny(needed) && AccessOf("Captain").HasAny(needed), Is.True);
            Assert.That(AccessOf("Janitor").HasAny(needed) || AccessOf("Assistant").HasAny(needed), Is.False, "other Service staff are refused");

            SerializedProperty stock = vendor.FindProperty("_productsToDispense");
            string[] sold = Enumerable.Range(0, stock.arraySize).Select(stock.GetArrayElementAtIndex).Select(entry =>
            {
                var product = (ItemObjectSo)entry.FindPropertyRelative("Product").objectReferenceValue;
                Assert.That(AssetDatabase.GUIDToAssetPath(product.PrefabAsset.Id), Is.EqualTo(Folder + product.name + ".prefab"));
                return $"{product.name} x{entry.FindPropertyRelative("Stock").intValue} at {entry.FindPropertyRelative("Price").intValue}";
            }).ToArray();
            Assert.That(sold, Is.EqualTo(new[]
            {
                "ChateauDeBatonPremiumCognac x5 at 55", "OriginalFrenchWine x5 at 55", "DoublebeardBeardedSpecialWine x5 at 55",
                "Tequilla x5 at 55", "TanguskaTripleDistilled x5 at 55", "RobertRobustsCoffeeLiqueur x5 at 55",
                "MagmAle x6 at 50", "SpaceBeer x6 at 50",
            }));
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

        // What a peer gets, whether it saw the bottle break or joined later: the synced flag's change and nothing else.
        [Test]
        public void ABrokenFlag_ShowsTheBrokenBottle_AndSaysSo()
        {
            GameObject spawned = Object.Instantiate(Load("SpaceBeer"));
            try
            {
                BreakableBottle bottle = spawned.GetComponent<BreakableBottle>();
                PrivateFields.Set(bottle, "_item", spawned.GetComponent<Item>());
                PrivateFields.Set(bottle, "_wholeName", "Space beer");
                Assert.That(bottle.ExamineName("Space beer"), Is.EqualTo("Space beer"));
                Assert.That(bottle.Describe("A beer."), Is.EqualTo("A beer."));

                PrivateFields.Set(bottle, "_isBroken", true);
                typeof(BreakableBottle).GetMethod("HandleBrokenChanged", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(bottle, new object[] { false, true, false });

                Assert.That(((GameObject)PrivateFields.Get(bottle, "_whole")).activeSelf, Is.False);
                Assert.That(((GameObject)PrivateFields.Get(bottle, "_broken")).activeSelf, Is.True);
                Assert.That(spawned.GetComponent<Item>().Name, Is.EqualTo("Space beer (broken)"));
                Assert.That(bottle.Describe("A beer."), Is.EqualTo(ExamineSubstanceKeys.BrokenDescriptionFallback));
            }
            finally
            {
                Object.DestroyImmediate(spawned);
            }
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

        private static AccessMask AccessOf(string role) =>
            AssetDatabase.LoadAssetAtPath<RoleData>($"Assets/Content/Data/Roles/{role}.asset").StartingAccess;

        private static GameObject Load(string name)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
            Assert.That(prefab, Is.Not.Null, name);
            return prefab;
        }
    }
}
