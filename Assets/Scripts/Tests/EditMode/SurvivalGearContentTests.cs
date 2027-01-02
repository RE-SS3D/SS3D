using System.Linq;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Tests.EditMode
{
    /// <summary>The crew's survival kit: a packed box in the backpack, as /tg/'s <c>box/survival</c>.</summary>
    public class SurvivalGearContentTests
    {
        private const string Items = "Assets/Content/WorldObjects/Items/";
        private const string Loadouts = "Assets/Content/Data/Roles/Loadouts/";
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";
        private const string BoxPath = Items + "Functional/Storage/Objects/SurvivalBox.prefab";
        private const string TankPath = Items + "Functional/Generic/Tanks/EmergencyOxygenTank.prefab";

        [Test]
        public void SurvivalBox_ComesPackedWithAMaskATankAndAMedipen()
        {
            ContainerStartingContents starting = Load<GameObject>(BoxPath).GetComponent<ContainerStartingContents>();
            Assert.IsNotNull(starting, "The box packs itself");
            CollectionAssert.AreEqual(
                new[] { "FacewearGasMask", "EmergencyOxygenTank", "EpinephrineMedipen" },
                starting.Items.Select(reference => reference.name).ToArray());

            AttachedContainer box = starting.Container;
            Assert.IsNotNull(box);
            Assert.IsFalse(box.IsOpenable, "No lid to open first");
            Assert.IsNull(box.SetupKey, "A saved station must not pack it a second time");

            Item[] packed = starting.Items.Select(ItemOf).ToArray();
            Assert.LessOrEqual(packed.Length, box.Size.x * box.Size.y, "slots");
            Assert.LessOrEqual(packed.Sum(item => item.Weight), box.MaxWeight, "weight");
            foreach (Item item in packed)
            {
                Assert.LessOrEqual(item.SizeClass, box.MaxSizeClass, item.name);
            }
        }

        [TestCase("CaptainLoadout")]
        [TestCase("AssistantLoadout")]
        [TestCase("SecurityLoadout")]
        [TestCase("EngineerLoadout")]
        [TestCase("DoctorLoadout")]
        [TestCase("JanitorLoadout")]
        [TestCase("CargoTechnicianLoadout")]
        [TestCase("QuartermasterLoadout")]
        public void CrewKit_CarriesTheBoxInTheBackpack_NotLooseGear(string name)
        {
            RoleLoadout loadout = Load<RoleLoadout>(Loadouts + name + ".asset");
            ObjectAssetReference box = Reference("SurvivalBox");
            ObjectAssetReference tank = Reference("EmergencyOxygenTank");
            ObjectAssetReference mask = Reference("FacewearGasMask");

            LoadoutContents bag = loadout.EquipmentContents.SingleOrDefault(contents => contents.Slot == ContainerType.Bag);
            Assert.IsNotNull(bag, "The kit packs a backpack");
            Assert.AreEqual(1, bag.Items.Count(item => item == box), "One survival box");
            CollectionAssert.DoesNotContain(loadout.PocketAssets, tank);
            CollectionAssert.DoesNotContain(loadout.PocketAssets, mask);
        }

        [TestCase(TankPath, 12)]
        [TestCase(Items + "Functional/Generic/Tanks/OxygenTank.prefab", 250f / 3f)]
        public void OxygenTank_LastsItsMinutes(string path, float minutes)
        {
            float moles = Load<GameObject>(path).GetComponent<GasTankItemExtension>().Contents.TotalMoles;
            float perSecond = HealthConstants.BreathOxygenMolesPerTick / HealthConstants.TickIntervalSeconds;
            Assert.AreEqual(minutes * 60f, moles / perSecond, 0.5f);
        }

        [Test]
        public void ABoxInABackpack_CountsItsContentsOnce_CarriedOrThrown()
        {
            GameObject slot = new("BagSlot");
            GameObject backpack = Object.Instantiate(Load<GameObject>(Items + "Clothing/Backpack.prefab"));
            GameObject box = Object.Instantiate(Load<GameObject>(BoxPath));
            GameObject pen = Object.Instantiate(Load<GameObject>(Items + "Consumable/Chemical/Medications/EpinephrineMedipen.prefab"));
            try
            {
                AttachedContainer worn = slot.AddComponent<AttachedContainer>();
                AttachedContainer storage = backpack.GetComponentInChildren<AttachedContainer>();
                // A stored item is parented under its container, as in play.
                box.transform.SetParent(storage.transform);
                Store(worn, backpack);
                Store(storage, box);
                Store(box.GetComponentInChildren<AttachedContainer>(), pen);

                float expected = backpack.GetComponent<Item>().Weight + box.GetComponent<Item>().Weight + pen.GetComponent<Item>().Weight;
                Assert.AreEqual(expected, worn.Weight, 1e-4f, "carried");
                Assert.AreEqual(expected, ThrowRules.ThrownWeight(backpack.GetComponent<Item>()), 1e-4f, "thrown");
            }
            finally
            {
                Object.DestroyImmediate(slot);
                Object.DestroyImmediate(pen);
                Object.DestroyImmediate(backpack);
            }
        }

        /// <summary>Lists <paramref name="item"/> as stored without a running server.</summary>
        private static void Store(AttachedContainer container, GameObject item)
        {
            var stored = (SyncList<StoredItem>)SS3D.Tests.PrivateFields.Get(container, "_storedItems");
            stored.Collection.Add(new StoredItem(item.GetComponent<Item>(), Vector2Int.zero));
        }

        private static Item ItemOf(ObjectAssetReference reference) =>
            Load<GameObject>(DB.GUIDToAssetPath(reference.Id)).GetComponent<Item>();

        private static ObjectAssetReference Reference(string name) =>
            Load<ObjectAssetReference>(References + name + ".asset");

        private static T Load<T>(string path) where T : Object
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, path);
            return asset;
        }
    }
}
