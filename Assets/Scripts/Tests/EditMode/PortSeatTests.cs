using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>A canister on a connector port (<see cref="PortSeat"/>, <see cref="CanisterPortFastener"/>).</summary>
    public sealed class PortSeatTests
    {
        [TestCase(0f, 0f, PortSeat.PlateHeight)]
        [TestCase(0.5f, 0f, PortSeat.PlateHeight)]
        [TestCase(0f, -0.7f, 0f)]
        [TestCase(1f, 1f, 0f)]
        public void Lift_StandsOnThePlateOrOnTheFloor(float x, float z, float height)
        {
            Assert.AreEqual(height, PortSeat.Lift(new Vector3(x, 0.1f, z)), 1e-4f);
        }

        [Test]
        public void Lift_RisesWithoutAStepAsItIsDraggedOn()
        {
            float before = 0f;
            for (float off = 0.8f; off >= 0f; off -= 0.01f)
            {
                float lift = PortSeat.Lift(new Vector3(off, 0f, 0f));
                Assert.That(lift - before, Is.InRange(-1e-5f, 0.03f), $"at {off:F2} m");
                before = lift;
            }
        }

        [Test]
        public void EveryCanister_HasItsCollar_HiddenUntilFastened()
        {
            GameObject[] canisters = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(prefab => prefab.TryGetComponent(out CanisterPortFastener _)).ToArray();
            Assert.AreEqual(6, canisters.Length);
            foreach (GameObject canister in canisters)
            {
                var collar = new SerializedObject(canister.GetComponent<CanisterPortFastener>()).FindProperty("_collar").objectReferenceValue as Transform;
                Assert.IsTrue(collar != null && collar.IsChildOf(canister.transform), $"{canister.name} has a collar (GasCanisterPrefabSetup.AddPortCollar)");
                Assert.IsFalse(collar.gameObject.activeSelf, canister.name);
                Assert.IsNotNull(collar.GetComponent<MeshFilter>().sharedMesh, canister.name);
            }
        }
    }
}
