using NUnit.Framework;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>What the crew's medipen comes with (chemistry §9).</summary>
    public class MedipenPrefabTests
    {
        private const string Path = "Assets/Content/WorldObjects/Items/Consumable/Chemical/Medications/EpinephrineMedipen.prefab";

        [Test]
        public void TheMedipen_HoldsOneDose_AndNothingPoursInOrOut()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.IsNotNull(prefab, Path);
            Assert.IsNotNull(prefab.GetComponent<Medipen>(), "It can be used");
            SerializedObject dose = new(prefab.GetComponent<SubstanceContainer>());
            SerializedProperty mixture = dose.FindProperty("_initialMixture");
            Assert.AreEqual(1, mixture.arraySize, "One reagent");
            SerializedProperty entry = mixture.GetArrayElementAtIndex(0);
            Assert.AreEqual("epinephrine", entry.FindPropertyRelative("ReagentId").stringValue);
            Assert.AreEqual(10f, entry.FindPropertyRelative("VolumeMl").floatValue);
            foreach (string flag in new[] { "_poursByHand", "_refillable", "_drainable", "_startsOpen" })
            {
                Assert.IsFalse(dose.FindProperty(flag).boolValue, flag);
            }
        }

        // The needle comes out of the split cap at the back of the model, as the used one shows; the orange end is the button.
        [Test]
        public void ItsNeedle_IsTheEndTheUsedOneHasItOut_AndLeadsInTheHand()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Vector3 needle = prefab.GetComponent<Medipen>().TipLocal;
            Bounds loaded = prefab.GetComponent<MeshFilter>().sharedMesh.bounds;
            Mesh used = (Mesh)new SerializedObject(prefab.GetComponent<Medipen>()).FindProperty("_spent").objectReferenceValue;
            Assert.IsNotNull(used, "it has a used look");
            Assert.Greater(loaded.min.z - used.bounds.min.z, 0.03f, "its needle is out at the back");
            Assert.Less(used.bounds.max.z, loaded.max.z, "and the button is in at the front");
            Assert.AreEqual(loaded.min.z, needle.z, 0.001f, "the end that goes to the body");
            Transform grip = prefab.GetComponent<Item>().AttachmentPoint;
            Assert.Greater(Vector3.Dot(grip.forward, needle.normalized), 0.99f, "ahead of the fist");
            Assert.AreEqual(prefab.GetComponent<MeshRenderer>().sharedMaterials.Length, used.subMeshCount, "drawn with the same materials");
        }
    }
}
