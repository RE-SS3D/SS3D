using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Economy;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Systems.Vending;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What the vending machines show: a body that rocks when hit, lamps that go with the power and flicker at some hits, and, on
    /// those with one, a window that breaks and the goods on the shelves behind it, rattling when the machine is hit.
    /// </summary>
    public sealed class VendingMachineLookTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Furniture/Machines/Vendors/";

        private static readonly string[] Vendors =
        {
            "VendorBoozeOMat", "VendorGetmore", "VendorHotDrinks", "VendorJaniDrobe", "VendorRobustSoftdrinks", "VendorSecTech", "VendorYouTool",
        };

        private static readonly string[] WithShelves = { "VendorBoozeOMat", "VendorGetmore", "VendorJaniDrobe", "VendorSecTech" };

        [TestCase("VendorHotDrinks", StructuralIntegrityStage.Cracked)]
        [TestCase("VendorGetmore", StructuralIntegrityStage.Damaged)]
        [TestCase("VendorBoozeOMat", StructuralIntegrityStage.Damaged)]
        [TestCase("VendorJaniDrobe", StructuralIntegrityStage.Damaged)]
        [TestCase("VendorSecTech", StructuralIntegrityStage.Damaged)]
        public void TheWindowGoesAtItsStage_AndComesBackWithARepair(string name, StructuralIntegrityStage breaksAt)
        {
            GameObject vendor = Object.Instantiate(Load(name));
            try
            {
                MachineGlass glass = vendor.GetComponent<MachineGlass>();
                GameObject whole = vendor.transform.Find("Body/Glass").gameObject;
                GameObject broken = vendor.transform.Find("Body/Glass (Broken)").gameObject;

                glass.Apply(breaksAt - 1);
                Assert.IsTrue(whole.activeSelf && !broken.activeSelf, "not yet");
                glass.Apply(breaksAt);
                Assert.IsTrue(!whole.activeSelf && broken.activeSelf, "broken");
                glass.Apply(StructuralIntegrityStage.Intact);
                Assert.IsTrue(whole.activeSelf && !broken.activeSelf, "repaired");
            }
            finally
            {
                Object.DestroyImmediate(vendor);
            }
        }

        [TestCaseSource(nameof(Vendors))]
        public void AHitRocksWhatIsDrawn_NeverTheColliderOrTheFloor(string name)
        {
            GameObject vendor = Object.Instantiate(Load(name));
            try
            {
                HitWobble wobble = vendor.GetComponent<HitWobble>();
                Transform body = vendor.transform.Find("Body");
                Bounds mesh = body.GetComponent<MeshFilter>().sharedMesh.bounds;
                Assert.IsNull(vendor.GetComponent<MeshRenderer>(), "nothing is drawn on the root, which stands still");
                float leaned = 0f;
                for (int i = 0; i <= 40; i++)
                {
                    wobble.Pose(i / 40f, i % 2 == 0 ? 1f : -1f);
                    leaned = Mathf.Max(leaned, Quaternion.Angle(Quaternion.identity, body.localRotation));
                    float lowest = new[] { mesh.min.x, mesh.max.x }.Min(x => body.TransformPoint(new Vector3(x, mesh.min.y, 0f)).y);
                    Assert.That(lowest, Is.GreaterThan(-0.005f), $"in the floor at step {i}");
                }

                Assert.That(leaned, Is.GreaterThan(1f), "it can be seen to rock");
                wobble.Pose(1f, 1f);
                Assert.That(body.localPosition.magnitude, Is.LessThan(1e-4f), "back where it stood");
            }
            finally
            {
                Object.DestroyImmediate(vendor);
            }
        }

        [TestCaseSource(nameof(Vendors))]
        public void ItsLampGoesWithThePower(string name)
        {
            GameObject vendor = Load(name);
            using SerializedObject power = new(vendor.GetComponent<ConsumerPowerVisual>());
            SerializedProperty lights = power.FindProperty("_lights");
            Light[] all = vendor.GetComponentsInChildren<Light>(true);
            Assert.That(lights.arraySize, Is.EqualTo(all.Length).And.GreaterThan(0));
            Assert.That(all, Has.Member(lights.GetArrayElementAtIndex(0).objectReferenceValue));
        }

        [Test]
        public void AHitsFlicker_IsAFewBlinks_AndEndsLit()
        {
            int blinks = 0;
            for (int step = 0; step <= 200; step++)
            {
                bool wasOut = step > 0 && HitFlicker.IsOut((step - 1) / 200f);
                blinks += HitFlicker.IsOut(step / 200f) && !wasOut ? 1 : 0;
            }

            Assert.That(blinks, Is.InRange(1, 3));
            Assert.IsFalse(HitFlicker.IsOut(1f));
        }

        [TestCaseSource(nameof(Vendors))]
        public void OnlySomeHitsMakeItsLampsFlicker(string name)
        {
            using SerializedObject flicker = new(Load(name).GetComponent<HitFlicker>());
            Assert.That(flicker.FindProperty("_chance").floatValue, Is.GreaterThan(0f).And.LessThan(1f));
        }

        // Guards: hit goods stood glued to their shelves while the machine rocked (owner, 2026-12-28)
        [TestCaseSource(nameof(WithShelves))]
        public void GoodsRattleOnTheirShelves_AndStandStillAgain(string name)
        {
            GameObject vendor = Object.Instantiate(Load(name));
            try
            {
                VendorShelves shelves = vendor.GetComponent<VendorShelves>();
                for (int row = 0; row < shelves.RowCount; row++)
                {
                    shelves.Show(row, 3);
                }

                Transform[] goods = vendor.transform.Find("Body/Shelves").Cast<Transform>().SelectMany(place => place.Cast<Transform>()).ToArray();
                Assert.That(goods, Is.Not.Empty);
                (Vector3 At, Quaternion Turn)[] rest = goods.Select(good => (good.localPosition, good.localRotation)).ToArray();
                float[] tipped = new float[goods.Length];
                for (int step = 0; step <= 40; step++)
                {
                    shelves.Pose(step / 40f, 1f);
                    for (int i = 0; i < goods.Length; i++)
                    {
                        tipped[i] = Mathf.Max(tipped[i], Quaternion.Angle(rest[i].Turn, goods[i].localRotation));
                    }
                }

                Assert.That(tipped.Min(), Is.GreaterThan(2f), "each can be seen to tip");
                Assert.That(tipped.Distinct().Count(), Is.GreaterThan(1), "and not all alike");
                for (int i = 0; i < goods.Length; i++)
                {
                    Assert.That(Vector3.Distance(rest[i].At, goods[i].localPosition), Is.LessThan(1e-4f), $"{goods[i].name} is back in its place");
                    Assert.That(Quaternion.Angle(rest[i].Turn, goods[i].localRotation), Is.LessThan(0.1f), $"{goods[i].name} stands as it did");
                }
            }
            finally
            {
                Object.DestroyImmediate(vendor);
            }
        }

        [TestCaseSource(nameof(WithShelves))]
        public void EveryGoodItSellsHasOneShelf_ButContraband(string name)
        {
            GameObject vendor = Load(name);
            VendingMachineController controller = vendor.GetComponent<VendingMachineController>();
            using SerializedObject sold = new(controller);
            SerializedProperty products = sold.FindProperty("_productsToDispense");
            int[] onSale = Enumerable.Range(0, products.arraySize)
                .Where(i => products.GetArrayElementAtIndex(i).FindPropertyRelative("Tier").intValue != (int)VendorTier.Contraband).ToArray();
            using SerializedObject shelves = new(vendor.GetComponent<VendorShelves>());
            SerializedProperty rows = shelves.FindProperty("_rows");
            int[] shown = Enumerable.Range(0, rows.arraySize)
                .Select(i => rows.GetArrayElementAtIndex(i).FindPropertyRelative("Product").intValue).ToArray();
            Assert.That(shown, Is.EquivalentTo(onSale));
            Assert.That(shown.All(product => controller.ProductAt(product) != null), "each is an item that exists");
        }

        // Guards: a lamp close behind the pane left a dark dot on it, as nothing is lit from straight behind (owner, 2026-12-28)
        [TestCaseSource(nameof(WithShelves))]
        public void TheLampStandsBeforeTheGlass(string name)
        {
            Transform vendor = Load(name).transform;
            float glass = vendor.Find("Body/Glass").GetComponent<MeshFilter>().sharedMesh.bounds.max.z;
            foreach (Light lamp in vendor.GetComponentsInChildren<Light>(true))
            {
                Assert.That(vendor.InverseTransformPoint(lamp.transform.position).z, Is.GreaterThan(glass + 0.1f));
            }
        }

        // Guards: a broom thrown out of the slot would start in the machine or in the wall across from it (economy.md §5)
        [TestCase("VendorJaniDrobe", "PushBroom", false)]
        [TestCase("VendorYouTool", "Boombox", false)]
        [TestCase("VendorYouTool", "Crowbar", true)]
        [TestCase("VendorRobustSoftdrinks", "SodaCanCola", true)]
        public void OnlyGoodsThatFitAreThrownOut(string vendor, string good, bool isThrown)
        {
            VendingMachineController controller = Load(vendor).GetComponent<VendingMachineController>();
            string path = Enumerable.Range(0, controller.ProductCount)
                .Select(i => AssetDatabase.GUIDToAssetPath(controller.ProductAt(i).PrefabAsset.Id)).Single(at => at.EndsWith($"/{good}.prefab"));
            Assert.That(DispenseSpot.CanFling(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<Item>()), Is.EqualTo(isThrown));
        }

        // Guards: a broom, which stands behind the JaniDrobe's middle, was knocked out of its back, or into its hull (review of RE-SS3D/SS3D#2060)
        [TestCaseSource(nameof(WithShelves))]
        public void WhatIsKnockedOut_StartsBeforeTheMachine_ClearOfIt(string name)
        {
            GameObject vendor = Object.Instantiate(Load(name), new Vector3(3f, 0f, 5f), Quaternion.Euler(0f, 90f, 0f));
            GameObject good = null;
            try
            {
                Physics.SyncTransforms();
                VendingMachineController controller = vendor.GetComponent<VendingMachineController>();
                Collider[] hull = vendor.GetComponentsInChildren<Collider>().Where(solid => !solid.isTrigger).ToArray();
                using SerializedObject shelves = new(vendor.GetComponent<VendorShelves>());
                SerializedProperty rows = shelves.FindProperty("_rows");
                for (int i = 0; i < rows.arraySize; i++)
                {
                    SerializedProperty row = rows.GetArrayElementAtIndex(i);
                    int product = row.FindPropertyRelative("Product").intValue;
                    Transform place = (Transform)row.FindPropertyRelative("Place").objectReferenceValue;
                    Pose start = controller.StartOutside(product, place.position);
                    Assert.That(Vector3.Dot(start.position - vendor.transform.position, vendor.transform.forward),
                        Is.GreaterThan(hull.Max(solid => solid.bounds.max.x) - vendor.transform.position.x), place.name);

                    string path = AssetDatabase.GUIDToAssetPath(controller.ProductAt(product).PrefabAsset.Id);
                    good = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), start.position, start.rotation);
                    foreach (Collider part in good.GetComponentsInChildren<Collider>().Where(part => !part.isTrigger))
                    {
                        Assert.IsFalse(hull.Any(solid => Physics.ComputePenetration(part, part.transform.position, part.transform.rotation,
                            solid, solid.transform.position, solid.transform.rotation, out _, out _)), $"{good.name} starts in the machine");
                    }

                    Object.DestroyImmediate(good);
                }
            }
            finally
            {
                Object.DestroyImmediate(good);
                Object.DestroyImmediate(vendor);
            }
        }

        // Guards: four snacks on the floor kept a push broom, which waits inside, from being sold (review of RE-SS3D/SS3D#2060)
        [Test]
        public void GoodsOnTheFloorGiveUpTheirPlaceOnTheTray_GoodsInsideDoNot()
        {
            VendingTray tray = new(null, null);
            for (int i = 0; i < VendingInterfaceSnapshot.MaxTrayItems; i++)
            {
                tray.AddThrown(i, $"Snack {i}", null);
            }

            Assert.IsFalse(tray.IsFull, "Nothing waits inside yet");
            tray.Add(9, "Push broom");
            Assert.That(Names(tray), Is.EqualTo(new[] { "Snack 1", "Snack 2", "Snack 3", "Push broom" }), "The one that has lain there longest goes");

            for (int i = 1; i < VendingInterfaceSnapshot.MaxTrayItems; i++)
            {
                Assert.IsFalse(tray.IsFull);
                tray.Add(9, "Push broom");
            }

            Assert.IsTrue(tray.IsFull, "Every place holds one that waits inside");
            tray.AddThrown(0, "Snack", null);
            Assert.That(Names(tray), Has.Length.EqualTo(VendingInterfaceSnapshot.MaxTrayItems).And.All.EqualTo("Push broom"));
        }

        // Guards: goods picked up and set down again were still the tray's to hand over (review of RE-SS3D/SS3D#2060)
        [Test]
        public void AnItemRemembersThatItWasHeld()
        {
            GameObject snack = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(
                Load("VendorGetmore").GetComponent<VendingMachineController>().ProductAt(0).PrefabAsset.Id)));
            try
            {
                Item item = snack.GetComponent<Item>();
                item.SetHolder(ItemHolder.None);
                Assert.IsFalse(item.HasBeenHeld, "Fresh out of the machine");
                item.SetHolder(ItemHolder.Transit);
                item.SetHolder(ItemHolder.None);
                Assert.IsTrue(item.HasBeenHeld, "Let go again");
            }
            finally
            {
                Object.DestroyImmediate(snack);
            }
        }

        // Guards: the window grew and jumped as the tray filled (owner, 2026-12-28)
        [Test]
        public void TheTrayKeepsItsPlaces_EmptyOrNot()
        {
            DispenseTray tray = new();
            foreach (int count in new[] { 0, 1, VendingInterfaceSnapshot.MaxTrayItems })
            {
                tray.SetTrayItems(Enumerable.Range(0, count).Select(i => new VendingTrayItemViewData { TrayIndex = i, Name = $"Item {i}" }).ToList());
                Assert.That(tray.Query(className: "dispense-tray__item").ToList(), Has.Count.EqualTo(VendingInterfaceSnapshot.MaxTrayItems), $"{count} in it");
                Assert.That(tray.Query(className: "dispense-tray__item--free").ToList(), Has.Count.EqualTo(VendingInterfaceSnapshot.MaxTrayItems - count), "free places");
            }
        }

        // Guards: Take was a small button beside the thing; the thing itself is what you click (owner, 2026-12-29)
        [Test]
        public void ClickingAThingInTheWindow_TakesOrBuysIt()
        {
            DispenseTray tray = new();
            tray.SetTrayItems(new[] { 4, 7 }.Select(i => new VendingTrayItemViewData { TrayIndex = i, Name = $"Item {i}" }).ToList());
            ProductGrid grid = new();
            grid.SetProducts(new[] { true, false }.Select((sells, i) => new VendingProductViewData { Index = i, Name = $"Item {i}", Stock = 1, CanSelect = sells }).ToList(), -1);
            List<string> asked = new();
            tray.TakeRequested += index => asked.Add($"take {index}");
            grid.ProductSelected += index => asked.Add($"buy {index}");

            EditorWindow window = ScriptableObject.CreateInstance<EditorWindow>();
            try
            {
                window.Show();
                window.rootVisualElement.Add(tray);
                window.rootVisualElement.Add(grid);

                // On the icon inside each tile, where a player clicks.
                foreach (InventorySlot slot in window.rootVisualElement.Query<InventorySlot>().ToList())
                {
                    using ClickEvent click = ClickEvent.GetPooled();
                    click.target = slot;
                    slot.SendEvent(click);
                }
            }
            finally
            {
                window.Close();
            }

            Assert.That(asked, Is.EqualTo(new[] { "take 4", "take 7", "buy 0" }), "the last one isn't for sale");
        }

        [Test]
        public void TheGoodsStandInWholeRows()
        {
            ProductGrid grid = new();
            for (int count = 1; count <= 14; count++)
            {
                grid.SetProducts(Enumerable.Range(0, count).Select(i => new VendingProductViewData { Index = i, Name = $"Item {i}" }).ToList(), -1);
                Assert.That(grid.Query<ProductCard>().ToList(), Has.Count.EqualTo(count));
                Assert.That(grid.Query(className: "product-card").ToList().Count % ProductGrid.Columns, Is.Zero, $"{count} for sale");
            }
        }

        private static string[] Names(VendingTray tray) => Enumerable.Range(0, tray.Count).Select(tray.NameAt).ToArray();

        private static GameObject Load(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
    }
}
