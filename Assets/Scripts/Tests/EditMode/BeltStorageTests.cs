using System.Collections.Generic;
using System.Linq;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The toolbelt takes only tools and the doctor's medical belt only medical items, as /tg/'s two belts do
    /// (inventory-storage.md §4). The toolbelt's ceiling is Normal so the crowbar fits; its filter keeps everything else
    /// out. The engineer spawns with the crowbar on it instead of in the backpack, and the doctor wears the medical belt.
    /// </summary>
    public class BeltStorageTests
    {
        private const string Items = "Assets/Content/WorldObjects/Items/";
        private const string Loadouts = "Assets/Content/Data/Roles/Loadouts/";
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";
        private const string ToolbeltPath = Items + "Clothing/Toolbelt.prefab";
        private const string MedicalBeltPath = Items + "Clothing/MedicalBelt.prefab";
        private const string CrowbarPath = Items + "Functional/Tools/Engineering/Crowbar.prefab";
        private const string WrenchPath = Items + "Functional/Tools/Engineering/Wrench.prefab";
        private const string ScannerPath = Items + "Functional/Tools/Medical/HealthScanner.prefab";
        private const string AnalyzerPath = Items + "Functional/Tools/Engineering/GasAnalyzer.prefab";
        private const string PatchPath = Items + "Consumable/Chemical/Medications/BrutePatch.prefab";
        private const string MedkitPath = Items + "Functional/Storage/Objects/Medkits/Medkit.prefab";
        private const string LightTubePath = Items + "Functional/Parts/Lights/LightTube.prefab";

        [Test]
        public void Toolbelt_TakesTools_AndTheNormalCrowbar_ButNothingElse()
        {
            AssertBelt(ToolbeltPath, SizeClass.Normal,
                accepted: new[] { CrowbarPath, WrenchPath, AnalyzerPath },
                refused: new[] { ScannerPath, PatchPath, MedkitPath, LightTubePath });
        }

        [Test]
        public void MedicalBelt_TakesTheMedicalKit_ButNoToolsOrOtherItems()
        {
            AssertBelt(MedicalBeltPath, SizeClass.Small,
                accepted: new[] { ScannerPath, PatchPath },
                refused: new[] { CrowbarPath, WrenchPath, MedkitPath, LightTubePath });
        }

        [Test]
        public void MedicalBelt_IsItsOwnItem_NotTheToolbeltUnderAnotherName()
        {
            GameObject toolbelt = Load<GameObject>(ToolbeltPath);
            GameObject medical = Load<GameObject>(MedicalBeltPath);
            ObjectAssetReference reference = medical.GetComponent<Item>().Asset;

            Assert.AreNotEqual(toolbelt.GetComponent<Item>().Asset, reference, "One item reference each");
            Assert.AreEqual(DB.AssetPathToGUID(MedicalBeltPath), reference.Id, "The reference finds the medical belt");
            Assert.AreNotEqual(RoleLoadout.StorageOf(toolbelt).StartFilter, RoleLoadout.StorageOf(medical).StartFilter,
                "Each belt has its own kind filter");
        }

        /// <summary>
        /// A loadout's belt contents that the belt refuses are despawned with only a warning, so the kit
        /// would spawn short. Every belt item any job or the operative spawns with must pass its own belt's checks.
        /// </summary>
        [Test]
        public void EveryLoadoutBeltItem_PassesItsOwnBeltsChecks()
        {
            List<GameObject> spawned = new();
            try
            {
                int checkedItems = 0;
                foreach (string guid in DB.FindAssets("t:RoleLoadout"))
                {
                    RoleLoadout loadout = DB.LoadAssetAtPath<RoleLoadout>(DB.GUIDToAssetPath(guid));
                    foreach (LoadoutContents contents in loadout.EquipmentContents.Where(c => c.Slot == ContainerType.Belt))
                    {
                        Assert.IsTrue(loadout.EquipmentAssets.TryGetValue(ContainerType.Belt, out ObjectAssetReference holder),
                            $"{loadout.name} fills a belt it does not wear");
                        GameObject belt = Spawn(DB.GUIDToAssetPath(holder.Id));
                        spawned.Add(belt);
                        AttachedContainer storage = RoleLoadout.StorageOf(belt);
                        foreach (ObjectAssetReference content in contents.Items)
                        {
                            GameObject item = Spawn(DB.GUIDToAssetPath(content.Id));
                            spawned.Add(item);
                            Assert.IsTrue(storage.CanContainItem(item.GetComponent<Item>()),
                                $"{loadout.name}: {item.name} is refused by the {belt.name}");
                            checkedItems++;
                        }
                    }
                }

                Assert.Greater(checkedItems, 0, "No loadout fills a belt");
            }
            finally
            {
                foreach (GameObject each in spawned)
                {
                    Object.DestroyImmediate(each);
                }
            }
        }

        // The operative's toolbelt carries one too, as /tg/'s Syndicate toolbelt does (belt/utility/syndicate; owner, 2026-12-20).
        [TestCase("EngineerLoadout")]
        [TestCase("OperativeLoadout")]
        public void SpawnsWithTheCrowbarOnTheBelt_NotInTheBackpack(string loadoutName)
        {
            RoleLoadout loadout = Load<RoleLoadout>(Loadouts + loadoutName + ".asset");
            ObjectAssetReference crowbar = Load<ObjectAssetReference>(References + "Crowbar.asset");

            LoadoutContents belt = loadout.EquipmentContents.Single(contents => contents.Slot == ContainerType.Belt);
            LoadoutContents bag = loadout.EquipmentContents.Single(contents => contents.Slot == ContainerType.Bag);
            Assert.AreEqual(1, belt.Items.Count(item => item == crowbar), "One crowbar on the belt");
            CollectionAssert.DoesNotContain(bag.Items, crowbar);

            AttachedContainer storage = RoleLoadout.StorageOf(Load<GameObject>(ToolbeltPath));
            Assert.LessOrEqual(belt.Items.Count, storage.Size.x * storage.Size.y, "Every belt tool has its own slot");
        }

        [Test]
        public void DoctorWearsTheMedicalBelt_AndEngineerAndOperativeTheToolbelt()
        {
            ObjectAssetReference toolbelt = Load<ObjectAssetReference>(References + "Toolbelt.asset");
            ObjectAssetReference medicalBelt = Load<ObjectAssetReference>(References + "MedicalBelt.asset");

            Assert.AreEqual(medicalBelt, BeltOf("DoctorLoadout"));
            Assert.AreEqual(toolbelt, BeltOf("EngineerLoadout"));
            Assert.AreEqual(toolbelt, BeltOf("OperativeLoadout"));

            RoleLoadout doctor = Load<RoleLoadout>(Loadouts + "DoctorLoadout.asset");
            AttachedContainer storage = RoleLoadout.StorageOf(Load<GameObject>(MedicalBeltPath));
            Assert.LessOrEqual(doctor.EquipmentContents.Single(c => c.Slot == ContainerType.Belt).Items.Count,
                storage.Size.x * storage.Size.y, "Every belt item has its own slot");
        }

        private static ObjectAssetReference BeltOf(string loadoutName)
        {
            return Load<RoleLoadout>(Loadouts + loadoutName + ".asset").EquipmentAssets[ContainerType.Belt];
        }

        private static void AssertBelt(string beltPath, SizeClass ceiling, string[] accepted, string[] refused)
        {
            List<GameObject> spawned = new();
            try
            {
                GameObject belt = Spawn(beltPath);
                spawned.Add(belt);
                AttachedContainer storage = RoleLoadout.StorageOf(belt);
                Assert.AreEqual(ceiling, storage.MaxSizeClass, belt.name + " ceiling");
                Assert.IsNotNull(storage.StartFilter, belt.name + " takes only one kind of item");

                foreach (string path in accepted)
                {
                    GameObject item = Spawn(path);
                    spawned.Add(item);
                    Assert.IsTrue(storage.CanContainItem(item.GetComponent<Item>()), $"{belt.name} should take {item.name}");
                }

                foreach (string path in refused)
                {
                    GameObject item = Spawn(path);
                    spawned.Add(item);
                    Assert.IsFalse(storage.CanContainItem(item.GetComponent<Item>()), $"{belt.name} should refuse {item.name}");
                }
            }
            finally
            {
                foreach (GameObject each in spawned)
                {
                    Object.DestroyImmediate(each);
                }
            }
        }

        /// <summary>
        /// Spawns <paramref name="path"/> as a server would: a running server fills an item's synced traits from its
        /// starting traits in <c>Item.OnStartServer</c>, and a belt's filter reads them there.
        /// </summary>
        private static GameObject Spawn(string path)
        {
            GameObject spawned = Object.Instantiate(Load<GameObject>(path));
            Item item = spawned.GetComponent<Item>();
            if (item != null)
            {
                var traits = (SyncList<Trait>)PrivateFields.Get(item, "_traits");
                traits.Collection.AddRange((List<Trait>)PrivateFields.Get(item, "_startingTraits"));
            }

            return spawned;
        }

        private static T Load<T>(string path) where T : Object
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, path);
            return asset;
        }
    }
}
