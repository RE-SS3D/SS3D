using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests.StationAi
{
    /// <summary>The AI core's prefab comes from a recipe (AiCoreSetup): its parts, faces and battery must fit together.</summary>
    public class AiCorePrefabTests
    {
        [Test]
        public void ItsPartsResolve_AndItHasAScreenForEveryFace()
        {
            TileObjectSo tile = Resources.Load<TileObjectSo>("Furniture/Machines/Science/AiCore");
            Assert.AreEqual(TileLayer.FurnitureBase, tile.layer);
            Assert.IsNotNull(tile.PrefabAsset);
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Machines/Science/AiCore.prefab");
            Assert.IsNotNull(root.GetComponent<BreakableDevice>());
            Assert.IsNotNull(new SerializedObject(root.GetComponent<SimpleExaminable>()).FindProperty("key").objectReferenceValue);
            SerializedObject core = new(root.GetComponent<AiCore>());
            foreach (string field in new[] { "_powerConsumer", "_renderer", "_darkScreen", "_glow" })
                Assert.IsNotNull(core.FindProperty(field).objectReferenceValue, field);
            SerializedProperty faces = core.FindProperty("_faces");
            Assert.AreEqual((int)AiCoreFace.None, faces.arraySize);
            for (int i = 0; i < faces.arraySize; i++)
                Assert.IsNotNull(((Material)faces.GetArrayElementAtIndex(i).objectReferenceValue).GetTexture("_BaseMap"), ((AiCoreFace)i).ToString());

            MeshRenderer body = root.GetComponentInChildren<MeshRenderer>();
            Assert.AreEqual(core.FindProperty("_darkScreen").objectReferenceValue, body.sharedMaterials[core.FindProperty("_screenSlot").intValue]);
            Assert.That(body.bounds.min.y, Is.EqualTo(0f).Within(0.02f), "it stands on the floor");
            Assert.That(body.bounds.size.x, Is.InRange(0.8f, 1f), "within its tile");
        }

        [Test]
        public void ItsBatteryLastsAsLongAsTheAiIsTold()
        {
            float charge = 1f;
            for (int i = 0; i < AiCore.BatterySeconds - 1; i++) charge = AiCore.ChargeAfter(charge, false, 1f);
            Assert.That(charge, Is.GreaterThan(0f));
            Assert.AreEqual(0f, AiCore.ChargeAfter(charge, false, 2f));
            Assert.AreEqual(1f, AiCore.ChargeAfter(0.99f, true, 10f));
        }
    }
}
