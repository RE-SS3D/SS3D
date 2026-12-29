using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Economy;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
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

        // Guards: the window grew and jumped as the tray filled (owner, 2026-12-28)
        [Test]
        public void TheTrayKeepsItsPlaces_EmptyOrNot()
        {
            DispenseTray tray = new();
            foreach (int count in new[] { 0, 1, VendingInterfaceSnapshot.MaxTrayItems })
            {
                tray.SetTrayItems(Enumerable.Range(0, count).Select(i => new VendingTrayItemViewData { TrayIndex = i, Name = $"Item {i}" }).ToList());
                Assert.That(tray.Query(className: "dispense-tray__row").ToList(), Has.Count.EqualTo(VendingInterfaceSnapshot.MaxTrayItems), $"{count} in it");
                Assert.That(tray.Query<SteelButton>().ToList(), Has.Count.EqualTo(count), "a Take button each");
            }
        }

        private static GameObject Load(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
    }
}
