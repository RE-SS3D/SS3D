using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using AssetDatabase = UnityEditor.AssetDatabase;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The cell prefabs: every cell is its own item, with its own capacity, model, database reference and map editor entry,
    /// and the charger shows the cell in its slot while the APC keeps its own behind the cover (electricity.md §4).
    /// </summary>
    public class PowerCellPrefabTests
    {
        private const string Cells = "Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells/";
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";
        private const string MapEntries = "Assets/Content/Data/TileMap/Resources/Items/Functional/Parts/PowerCells/";

        [TestCase("PowerCell", "PowerCell", 10f, false)]
        [TestCase("PowerCellUpgraded", "PowerCell", 25f, false)]
        [TestCase("PowerCellHigh", "PowerCellHigh", 100f, false)]
        [TestCase("PowerCellSuper", "PowerCellSuper", 200f, false)]
        [TestCase("PowerCellHyper", "PowerCellHyper", 300f, false)]
        [TestCase("PowerCellBluespace", "PowerCellBluespace", 400f, false)]
        [TestCase("Megacell", "MegaCell", 1000f, true)]
        [TestCase("MegacellUpgraded", "MegaCell", 2500f, true)]
        [TestCase("MegacellHigh", "MegaCellHigh", 10000f, true)]
        [TestCase("MegacellSuper", "MegaCellSuper", 20000f, true)]
        [TestCase("MegacellHyper", "MegaCellHyper", 30000f, true)]
        [TestCase("MegacellBluespace", "MegaCellBluespace", 40000f, true)]
        public void EachCell_IsItsOwnItem_WithItsSizeCapacityAndModel(string name, string model, float capacityKj, bool megacell)
        {
            string path = Cells + name + ".prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            PowerCellItem cell = prefab.GetComponent<PowerCellItem>();
            Assert.That(cell.MaxCapacityKwh, Is.EqualTo(capacityKj / 3600f).Within(0.000001f));
            Assert.AreEqual(megacell, cell.IsMegacell);
            Assert.AreEqual(megacell ? "MegaCell" : "PowerCell", prefab.GetComponent<Item>().Name, "what a hand slot calls it");
            Assert.GreaterOrEqual(cell.MaxChargeRateKw, cell.MaxCapacityKwh * 36f, "an APC can fill it at 1% a second");
            Assert.AreEqual(model, prefab.GetComponentInChildren<MeshFilter>().sharedMesh.name, "its tier's model");
            Assert.AreEqual(Vector3.one, prefab.transform.localScale);
            if (megacell)
            {
                GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Art/Models/Items/Functional/Parts/MegaCells.fbx");
                Transform sourceBody = source.transform.Find(model);
                MeshFilter body = prefab.GetComponentInChildren<MeshFilter>();
                Assert.AreEqual(sourceBody.localRotation, body.transform.localRotation);
                Assert.AreEqual(sourceBody.localScale, body.transform.localScale);

                SkinnedMeshRenderer light = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
                Assert.IsNotNull(light);
                Assert.AreEqual("MegaCellLight", light.sharedMesh.name);
                Assert.AreEqual(6, light.sharedMesh.blendShapeCount);
                Transform sourceLight = source.transform.Find("MegaCellLight");
                Assert.AreEqual(sourceLight.localRotation, light.transform.localRotation);
                Assert.AreEqual(sourceLight.localScale, light.transform.localScale);
                Assert.Less(light.localBounds.extents.magnitude, 0.2f);
            }

            ObjectAssetReference reference = AssetDatabase.LoadAssetAtPath<ObjectAssetReference>(References + name + ".asset");
            Assert.IsNotNull(reference, "a database reference");
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(path), reference.Id);

            foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
            {
                SerializedProperty property = new SerializedObject(component).GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType == SerializedPropertyType.ObjectReference &&
                        property.objectReferenceValue is ObjectAssetReference held)
                    {
                        Assert.AreSame(reference, held, $"{component.GetType().Name} points at the cell it is");
                    }
                }
            }

            Object entry = AssetDatabase.LoadAssetAtPath<Object>(MapEntries + name + ".asset");
            Assert.IsNotNull(entry, "a map editor entry");
            Assert.AreSame(reference, new SerializedObject(entry).FindProperty("PrefabAsset").objectReferenceValue);
        }

        [TestCase(100, "Blue")]
        [TestCase(80, "Blue")]
        [TestCase(79, "Green")]
        [TestCase(60, "Green")]
        [TestCase(59, "Yellow")]
        [TestCase(40, "Yellow")]
        [TestCase(39, "Orange")]
        [TestCase(20, "Orange")]
        [TestCase(19, "Red")]
        [TestCase(1, "Red")]
        [TestCase(0, "Black")]
        public void CellLightsFollowChargeForNormalAndMegaCells(int percent, string expectedShape)
        {
            foreach (string name in new[] { "PowerCell", "Megacell" })
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Cells + name + ".prefab");
                GameObject instance = Object.Instantiate(prefab);
                try
                {
                    PowerCellItem cell = instance.GetComponent<PowerCellItem>();
                    cell.ServerSetStoredEnergyKwh(cell.MaxCapacityKwh * percent / 100f);
                    SkinnedMeshRenderer light = instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    Assert.IsNotNull(light, name);

                    for (int i = 0; i < light.sharedMesh.blendShapeCount; i++)
                    {
                        float expectedWeight = light.sharedMesh.GetBlendShapeName(i) == expectedShape ? 100f : 0f;
                        Assert.AreEqual(expectedWeight, light.GetBlendShapeWeight(i), $"{name} {percent}% {light.sharedMesh.GetBlendShapeName(i)}");
                    }
                }
                finally
                {
                    Object.DestroyImmediate(instance);
                }
            }
        }

        [Test]
        public void TheApcStartsWithAnUpgradedMegacell()
        {
            GameObject apc = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Structures/WallMounts/APC.prefab");
            Object starting = new SerializedObject(apc.GetComponent("ApcController")).FindProperty("_startingCell").objectReferenceValue;

            Assert.AreSame(AssetDatabase.LoadAssetAtPath<GameObject>(Cells + "MegacellUpgraded.prefab"), starting);
        }

        [Test]
        public void TheApcCoverAndController_ShareOneCellSlot()
        {
            GameObject apc = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Structures/WallMounts/APC.prefab");
            Object controllerSlot = new SerializedObject(apc.GetComponent("ApcController")).FindProperty("_cellSlot").objectReferenceValue;
            ApcCover cover = apc.GetComponent<ApcCover>();

            Assert.IsNotNull(cover);
            Assert.IsNotNull(cover.CellSlot);
            Assert.AreSame(controllerSlot, cover.CellSlot);
        }

        [Test]
        public void TheSmesIsBuiltWithFiveHighCapacityMegacells()
        {
            GameObject smes = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Furniture/Machines/Engineering/SMES.prefab");
            SerializedObject battery = new(smes.GetComponent<SmesBattery>());
            AttachedContainer bank = (AttachedContainer)battery.FindProperty("_cellBank").objectReferenceValue;

            // The bank is the SMES's parts holder: it starts with high-capacity megacells beside the board and capacitor.
            SS3D.Systems.Assembly.MachineComponentParts parts = bank.GetComponent<SS3D.Systems.Assembly.MachineComponentParts>();
            Assert.IsNotNull(parts, "the cell bank keeps the SMES's parts");
            SerializedProperty starting = new SerializedObject(parts).FindProperty("_startingParts");
            Assert.AreEqual(1, starting.arraySize);
            Assert.AreEqual("MegacellHigh", starting.GetArrayElementAtIndex(0).stringValue);
            Assert.GreaterOrEqual(bank.Size.x * bank.Size.y, SmesBattery.BankSlots);
            Assert.IsTrue(bank.HideItems);
            Assert.That(smes.GetComponent<SmesBattery>().MaxCapacityKwh, Is.EqualTo(50000f / 3600f).Within(0.0001f), "50 MJ, as /tg/");
        }

        [Test]
        public void TheChargerShowsItsCell_AndTheApcHidesItsOwn()
        {
            GameObject charger = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Furniture/Machines/Engineering/PowerCellCharger.prefab");
            GameObject apc = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Structures/WallMounts/APC.prefab");

            AttachedContainer shown = charger.GetComponent<PowerCellCharger>().CellSlot;
            Assert.IsFalse(shown.HideItems, "the cell is seen in the charger");
            Assert.Greater(shown.transform.localPosition.y, 0f, "it sits on the charger, not inside its base");
            Assert.IsTrue(apc.GetComponentInChildren<AttachedContainer>(true).HideItems, "the cell is behind the APC's cover");

            GameObject leads = (GameObject)new SerializedObject(charger.GetComponent<PowerCellCharger>())
                .FindProperty("_leads").objectReferenceValue;
            Assert.IsNotNull(leads, "the charger knows its leads");
            Assert.IsFalse(leads.activeSelf, "no cell, no leads");
        }
    }
}
