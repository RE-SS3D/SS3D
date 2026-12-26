using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The Hot Drinks vendor's four drinks (chemistry.md §4a, economy.md §5): each cup comes full of its own drink, is drunk from and
    /// refilled like a mug, and is what the vendor sells.
    /// </summary>
    public sealed class HotDrinkPrefabTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Items/Consumable/Food/Drinks/";
        private const string VendorPath = "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorHotDrinks.prefab";
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        [TestCase("RobustCoffee", "coffee", 470f)]
        [TestCase("CaffeLatte", "cafe_latte", 350f)]
        [TestCase("DukePurpleTea", "tea", 300f)]
        [TestCase("HotCocoa", "hot_coco", 300f)]
        public void Cup_IsFullOfItsOwnDrink(string name, string reagentId, float capacityMl)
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
            Assert.That(container.TransferStepsMl.Last(), Is.EqualTo((int)capacityMl), "it pours out whole");
            Assert.That(prefab.GetComponent<ItemHoldStyle>().Style, Is.EqualTo(HoldStyle.Soda), "held upright");

            var registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            registry.Initialize();
            Assert.That(registry.IndexOf(reagentId), Is.Not.EqualTo(ReagentRegistry.None));
        }

        [TestCase("RobustCoffee", false, null)]
        [TestCase("CaffeLatte", true, "cafe_latte")]
        [TestCase("DukePurpleTea", true, null)]
        [TestCase("HotCocoa", true, "hot_coco")]
        public void OpenCup_ShowsItsLiquid_AndWhatFloatsOnlyOnItsOwnDrink(string name, bool showsLiquid, string floatsOn)
        {
            GameObject prefab = Load(name);
            LiquidSurface surface = prefab.GetComponent<LiquidSurface>();
            Assert.That(surface != null, Is.EqualTo(showsLiquid), "a lid hides the coffee");

            LiquidFloats floats = prefab.GetComponent<LiquidFloats>();
            Assert.That(floats != null, Is.EqualTo(floatsOn != null));
            if (floats == null)
            {
                return;
            }

            SerializedObject data = new(floats);
            Assert.That(data.FindProperty("_reagentId").stringValue, Is.EqualTo(floatsOn));
            var disc = (Renderer)new SerializedObject(surface).FindProperty("_surface").objectReferenceValue;
            var floating = (GameObject)data.FindProperty("_floats").objectReferenceValue;
            Assert.That(floating.transform.parent, Is.EqualTo(disc.transform), "it falls and hides with the liquid");
        }

        [TestCase("RobustCoffee", false)]
        [TestCase("CaffeLatte", true)]
        [TestCase("DukePurpleTea", true)]
        [TestCase("HotCocoa", true)]
        public void Cup_SpillsFromItsRim_AndIsDrunkByItsHandleIfItHasOne(string name, bool byHandle)
        {
            GameObject prefab = Load(name);
            SerializedObject spill = new(prefab.GetComponent<Spillable>());
            Bounds cup = prefab.transform.Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(spill.FindProperty("_mouth").vector3Value.y, Is.EqualTo(cup.max.y).Within(0.002f));
            Assert.That(spill.FindProperty("_shatterSpeed").floatValue, Is.Zero, "it spills, it doesn't break");
            Assert.That(spill.FindProperty("_throwsOut").boolValue, Is.False, "it pours out; only a bucket throws out");
            Assert.That(prefab.GetComponents<ItemHoldStyle>().Single().DrunkByHandle, Is.EqualTo(byHandle));
        }

        [Test]
        public void Vendor_SellsTheFour()
        {
            GameObject vendor = AssetDatabase.LoadAssetAtPath<GameObject>(VendorPath);
            SerializedProperty stock = vendor.GetComponents<MonoBehaviour>()
                .Select(behaviour => new SerializedObject(behaviour).FindProperty("_productsToDispense"))
                .Single(property => property != null);
            string[] sold = Enumerable.Range(0, stock.arraySize).Select(i => Describe(stock.GetArrayElementAtIndex(i))).ToArray();

            Assert.That(sold, Is.EqualTo(new[] { "RobustCoffee x6 at 0", "CaffeLatte x6 at 0", "DukePurpleTea x6 at 0", "HotCocoa x3 at 60" }),
                "0 is the vendor's own price; cocoa has its own on /tg/");
        }

        private static string Describe(SerializedProperty entry)
        {
            var product = (ItemObjectSo)entry.FindPropertyRelative("Product").objectReferenceValue;
            string path = AssetDatabase.GUIDToAssetPath(product.PrefabAsset.Id);
            Assert.That(path, Is.EqualTo(Folder + product.name + ".prefab"));
            return $"{product.name} x{entry.FindPropertyRelative("Stock").intValue} at {entry.FindPropertyRelative("Price").intValue}";
        }

        private static GameObject Load(string name)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
            Assert.That(prefab, Is.Not.Null, name);
            return prefab;
        }
    }
}
