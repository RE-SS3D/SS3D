using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>The SMES's lamps: its prefab points them at slots its model has, and the output one shows it is ready to give.</summary>
    public sealed class SmesIndicatorsTests
    {
        private const string SmesPath = "Assets/Content/WorldObjects/Furniture/Machines/Engineering/SMES.prefab";

        [Test]
        public void EveryLamp_HasItsOwnSlotOnTheModel()
        {
            SerializedObject lamps = Lamps();

            AssertSlots(lamps, "_body", "_outputSlot", "_inputSlot");
            AssertSlots(lamps, "_panelRenderer", "_meterRedSlot", "_meterYellowSlot", "_meterGreenSlot");
        }

        [Test]
        public void EveryMaterialAndTheBoard_AreSet()
        {
            SerializedObject lamps = Lamps();

            foreach (string field in new[] { "_board", "_off", "_red", "_yellow", "_green" })
            {
                Assert.IsNotNull(lamps.FindProperty(field).objectReferenceValue, field);
            }
        }

        [TestCase(true, 5f, 50f, true, TestName = "Output_OnWithCharge_IsReadyBeforeAnythingDrawsOnIt")]
        [TestCase(false, 5f, 50f, false, TestName = "Output_SwitchedOff_IsNotReady")]
        [TestCase(true, 0f, 50f, false, TestName = "Output_Empty_IsNotReady")]
        [TestCase(true, 5f, 0f, false, TestName = "Output_SetToNothing_IsNotReady")]
        public void OutputReady(bool on, float storedKwh, float rateKw, bool ready)
        {
            GameObject smes = new("smes");
            try
            {
                SmesBattery battery = smes.AddComponent<SmesBattery>();
                battery.Init(rateKw, 10f, storedKwh);
                battery.IsOn = on;

                Assert.AreEqual(ready, battery.IsOutputReady);
                Assert.IsFalse(battery.IsDischarging, "nothing has drawn on it");
            }
            finally
            {
                Object.DestroyImmediate(smes);
            }
        }

        private static SerializedObject Lamps() =>
            new(AssetDatabase.LoadAssetAtPath<GameObject>(SmesPath).GetComponent<SmesIndicators>());

        private static void AssertSlots(SerializedObject lamps, string rendererField, params string[] slotFields)
        {
            Renderer renderer = (Renderer)lamps.FindProperty(rendererField).objectReferenceValue;
            Assert.IsNotNull(renderer, rendererField);

            int[] slots = System.Array.ConvertAll(slotFields, field => lamps.FindProperty(field).intValue);
            CollectionAssert.AllItemsAreUnique(slots);
            foreach (int slot in slots)
            {
                Assert.That(slot, Is.InRange(0, renderer.sharedMaterials.Length - 1), rendererField);
            }
        }
    }
}
