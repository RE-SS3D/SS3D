using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Computers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Roles;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace EditorTests
{
    /// <summary>
    /// Each job spawns with its own PDA, and every model in PDAs.fbx is an item. Reads the assets, so a role left on the
    /// standard PDA, a wrong mesh or a missing registration shows up here.
    /// </summary>
    public class RolePdaTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Items/Functional/Generic/Identification/";
        private const string Models = "Assets/Art/Models/Items/Functional/Generic/PDAs.fbx";

        [TestCase("Assistant", "PDA", "PDAStandard")]
        [TestCase("Bartender", "BartenderPDA", "PDABartender")]
        [TestCase("Botanist", "BotanistPDA", "PDAHydroponics")]
        [TestCase("Captain", "CaptainPDA", "PDACaptain")]
        [TestCase("CargoTechnician", "CargoPDA", "PDACargo")]
        [TestCase("Chemist", "ChemistPDA", "PDAChemistry")]
        [TestCase("Doctor", "MedicalPDA", "PDAMedical")]
        [TestCase("Engineer", "EngineeringPDA", "PDAEngineer")]
        [TestCase("Janitor", "JanitorPDA", "PDAJanitor")]
        [TestCase("Operative", "SyndicatePDA", "PDASyndi")]
        [TestCase("Quartermaster", "QuartermasterPDA", "PDAQuartermaster")]
        [TestCase("Security", "SecurityPDA", "PDASecurity")]
        public void Job_SpawnsWithItsPda(string job, string pda, string model)
        {
            RoleData role = Load<RoleData>("Assets/Content/Data/Roles/" + job + ".asset");
            string path = DB.GUIDToAssetPath(role.PDAAsset.Id);
            Assert.AreEqual(Folder + pda + ".prefab", path);
            Assert.AreEqual(model, MeshOf(Load<GameObject>(path)).name);
        }

        /// <summary>Messaging would otherwise list every operative, by name and job, to the whole crew.</summary>
        [Test]
        public void OnlyAnAntagonistsPda_IsUnlisted()
        {
            RoleData[] roles = DB.FindAssets("t:RoleData", new[] { "Assets/Content/Data/Roles" })
                .Select(id => Load<RoleData>(DB.GUIDToAssetPath(id))).Where(role => role.PDAAsset != null).ToArray();
            Assert.IsTrue(roles.Any(role => role.IsAntagonist), "there is one to check");
            foreach (RoleData role in roles)
            {
                GameObject pda = Load<GameObject>(DB.GUIDToAssetPath(role.PDAAsset.Id));
                Assert.AreEqual(role.IsAntagonist, pda.GetComponent<ComputerDevice>().Unlisted, role.Name);
            }
        }

        [Test]
        public void EveryModel_IsOneRegisteredItem()
        {
            var items = Load<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Items.asset");
            Dictionary<string, string> itemOfModel = new();
            foreach (GameObject prefab in Pdas())
            {
                string path = DB.GetAssetPath(prefab);
                string id = DB.AssetPathToGUID(path);
                Assert.IsTrue(items.Assets.TryGetValue(id, out Object registered), prefab.name + " is in the Items database");
                Assert.AreEqual(prefab, registered, prefab.name + ": the database's prefab");
                Assert.AreEqual(id, prefab.GetComponent<Item>().Asset.Id, prefab.name + ": its own asset reference");
                Mesh mesh = MeshOf(prefab);
                Assert.IsNotNull(mesh, prefab.name + " has a model");
                Assert.AreEqual(Models, DB.GetAssetPath(mesh), prefab.name);
                Assert.IsFalse(itemOfModel.TryGetValue(mesh.name, out string other), $"{prefab.name} and {other} share {mesh.name}");
                itemOfModel.Add(mesh.name, prefab.name);
            }

            CollectionAssert.AreEquivalent(DB.LoadAllAssetsAtPath(Models).OfType<Mesh>().Select(mesh => mesh.name), itemOfModel.Keys);
        }

        /// <summary>The box covers the case's width and depth; the aerial sticks out of the top.</summary>
        [Test]
        public void Collider_FitsTheCase()
        {
            foreach (GameObject prefab in Pdas())
            {
                Bounds model = MeshOf(prefab).bounds;
                BoxCollider box = prefab.GetComponentInChildren<BoxCollider>(true);
                Bounds fitted = new(box.center, box.size);
                foreach (int axis in new[] { 0, 2 })
                {
                    Assert.AreEqual(model.min[axis], fitted.min[axis], 0.002f, $"{prefab.name}: axis {axis}, low side");
                    Assert.AreEqual(model.max[axis], fitted.max[axis], 0.002f, $"{prefab.name}: axis {axis}, high side");
                }

                Assert.AreEqual(model.min.y, fitted.min.y, 0.002f, prefab.name + ": bottom");
                Assert.Less(fitted.max.y, model.max.y, prefab.name + ": the aerial is above the box");
            }
        }

        [Test]
        public void EveryMaterialSlot_IsFilled()
        {
            foreach (GameObject prefab in Pdas())
            {
                Material[] materials = prefab.GetComponentInChildren<MeshRenderer>(true).sharedMaterials;
                Assert.AreEqual(MeshOf(prefab).subMeshCount, materials.Length, prefab.name);
                CollectionAssert.AllItemsAreNotNull(materials, prefab.name);
            }
        }

        private static List<GameObject> Pdas()
        {
            List<GameObject> pdas = DB.FindAssets("t:Prefab", new[] { Folder.TrimEnd('/') })
                .Select(guid => DB.LoadAssetAtPath<GameObject>(DB.GUIDToAssetPath(guid)))
                .Where(prefab => prefab.TryGetComponent(out PDA _)).ToList();
            Assert.IsNotEmpty(pdas);
            return pdas;
        }

        private static Mesh MeshOf(GameObject pda) => pda.GetComponentInChildren<MeshFilter>(true).sharedMesh;

        private static T Load<T>(string path) where T : Object
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, path);
            return asset;
        }
    }
}
