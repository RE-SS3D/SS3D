using System.Linq;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Chemistry;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;
using AssetDatabase = UnityEditor.AssetDatabase;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>The Chemist's prefabs as they were built in the editor: what each is wired to, which no logic test sees.</summary>
    public sealed class ChemistContentTests
    {
        private const string Machines = "Assets/Content/WorldObjects/Furniture/Machines/Medical/";
        private const string Medications = "Assets/Content/WorldObjects/Items/Consumable/Chemical/Medications/";
        private const string Bottle = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/ReagentBottle.prefab";
        private const string Roles = "Assets/Content/Data/Roles/";

        [TestCase("ChemicalHeater")]
        [TestCase("ChemMaster")]
        public void AMachine_HasItsSlot_AndNothingOfTheDispenserItWasCopiedFrom(string machine)
        {
            GameObject prefab = Load(Machines + machine + ".prefab");

            Assert.AreEqual(1, prefab.GetComponents<VesselMachine>().Length);
            Assert.IsNotNull(prefab.GetComponent<VesselMachine>().VesselSlot);
            Assert.IsNull(prefab.GetComponent<ReagentDispenser>());
        }

        [TestCase("_pill", Medications + "Pill.prefab")]
        [TestCase("_pillBottle", Medications + "PillBottle.prefab")]
        [TestCase("_bottle", Bottle)]
        public void TheChemMaster_SpawnsByTheIdOfARegisteredItem(string field, string path)
        {
            var machine = new SerializedObject(Load(Machines + "ChemMaster.prefab").GetComponent<ChemMaster>());
            var reference = (ObjectAssetReference)machine.FindProperty(field).objectReferenceValue;

            Assert.IsNotNull(reference);
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(path), reference.Id, "items spawn by asset id, not by name");
            Assert.IsNotNull(Load(path).GetComponent<ChemLabel>());
        }

        [Test]
        public void EverySize_FitsWhatItIsPackedIn()
        {
            var pill = new SerializedObject(Load(Medications + "Pill.prefab").GetComponent<SubstanceContainer>());
            var bottle = new SerializedObject(Load(Bottle).GetComponent<SubstanceContainer>());

            Assert.GreaterOrEqual(pill.FindProperty("_defaultVolumeMl").floatValue, ChemMasterRules.Sizes(false).Max());
            Assert.GreaterOrEqual(bottle.FindProperty("_defaultVolumeMl").floatValue, ChemMasterRules.Sizes(true).Max());
            Assert.IsFalse(pill.FindProperty("_refillable").boolValue, "nothing pours into a pill");
        }

        [Test]
        public void APillBottle_HoldsARunOfPills_AndNothingElse()
        {
            var container = new SerializedObject(Load(Medications + "PillBottle.prefab").GetComponentInChildren<AttachedContainer>());
            Vector2Int size = container.FindProperty("_size").vector2IntValue;
            Object filter = container.FindProperty("_startFilter").objectReferenceValue;
            var item = new SerializedObject(Load(Medications + "Pill.prefab").GetComponent<Item>());
            Object trait = item.FindProperty("_startingTraits").GetArrayElementAtIndex(0).objectReferenceValue;

            Assert.AreEqual(ChemMasterRules.MostInARun, size.x * size.y);
            CollectionAssert.AreEqual(new[] { trait }, ((SS3D.Systems.Filter)filter).acceptedTraits);
        }

        [Test]
        public void TheChemist_IsAJobWithMedicalAccess()
        {
            var role = AssetDatabase.LoadAssetAtPath<RoleData>(Roles + "Chemist.asset");
            var starting = new SerializedObject(AssetDatabase.LoadAssetAtPath<RolesAvailable>(Roles + "StartingRoles.asset")).FindProperty("Roles");
            bool offered = Enumerable.Range(0, starting.arraySize)
                .Any(i => starting.GetArrayElementAtIndex(i).FindPropertyRelative("Data").objectReferenceValue == role);

            Assert.IsTrue(offered);
            var access = (AccessLevel)(ulong)new SerializedObject(role).FindProperty("_startingAccessBits").longValue;
            Assert.AreEqual(AccessLevel.Medical, access & AccessLevel.Medical);
        }

        private static GameObject Load(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            return prefab;
        }
    }
}
