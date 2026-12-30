using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The Select tool's Settings panel reads a setup object's <see cref="SetupFieldAttribute"/> fields and writes one back
    /// from text (<see cref="SetupFields"/>); every airlock can be set to open only when used (<see cref="AirlockSetup"/>).
    /// </summary>
    public sealed class MapEditorObjectSettingsTests
    {
        private enum Mode : byte
        {
            Quiet = 0,
            Loud = 1,
        }

        private sealed class Sample
        {
            [SetupField("On")]
            public bool enabled = true;

            [SetupField("Target", Min = 0, Max = 200, Step = 5, Unit = "kPa")]
            public int target = 101;

            [SetupField("Release", Min = 10, Max = 2500)]
            public float release = 101.3f;

            [SetupField("Mode", Choices = typeof(Mode))]
            public byte mode;

            public int hidden = 7;
        }

        [Test]
        public void Describe_ListsMarkedFieldsInOrder_WithTheirKindAndRange()
        {
            List<SetupFieldInfo> fields = SetupFields.Describe(new Sample());

            Assert.AreEqual(new[] { "enabled", "target", "release", "mode" }, fields.ConvertAll(field => field.Field).ToArray());
            Assert.AreEqual(SetupFieldKind.Toggle, fields[0].Kind);
            Assert.AreEqual("true", fields[0].Value);
            Assert.AreEqual(SetupFieldKind.Number, fields[1].Kind);
            Assert.AreEqual("101", fields[1].Value);
            Assert.AreEqual(200f, fields[1].Max);
            Assert.AreEqual("kPa", fields[1].Unit);
            Assert.AreEqual(SetupFieldKind.Choice, fields[3].Kind);
            Assert.AreEqual(new[] { "Quiet", "Loud" }, fields[3].Choices);
            Assert.AreEqual(new[] { "0", "1" }, fields[3].ChoiceValues);
        }

        [Test]
        public void TrySet_ParsesAndClamps_AndRefusesWhatItCantRead()
        {
            var sample = new Sample();

            Assert.IsTrue(SetupFields.TrySet(sample, "enabled", "false"));
            Assert.IsFalse(sample.enabled);
            Assert.IsTrue(SetupFields.TrySet(sample, "target", "900"));
            Assert.AreEqual(200, sample.target, "a number past the range stops at its end");
            Assert.IsTrue(SetupFields.TrySet(sample, "release", "-5"));
            Assert.AreEqual(10f, sample.release);
            Assert.IsTrue(SetupFields.TrySet(sample, "mode", "1"));
            Assert.AreEqual((byte)Mode.Loud, sample.mode);

            Assert.IsFalse(SetupFields.TrySet(sample, "mode", "9"), "not one of the choices");
            Assert.IsFalse(SetupFields.TrySet(sample, "target", "lots"));
            Assert.IsFalse(SetupFields.TrySet(sample, "target", "NaN"));
            Assert.IsFalse(SetupFields.TrySet(sample, "hidden", "3"), "a field the panel doesn't show");
            Assert.IsFalse(SetupFields.TrySet(sample, "missing", "3"));
            Assert.AreEqual(7, sample.hidden);
        }

        [Test]
        public void EveryAirlockPrefab_CanBeSetToOpenOnlyWhenUsed()
        {
            var missing = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponent<AirLockOpener>() != null && prefab.GetComponent<AirlockSetup>() == null)
                    missing.Add(path);
            }

            Assert.IsEmpty(missing, "airlocks without AirlockSetup:\n" + string.Join("\n", missing));
        }

        [Test]
        public void TheVentsSettings_AreItsSwitchItsTwoChecksTheirPressuresAndItsFan()
        {
            var go = new GameObject("Vent");
            try
            {
                VentController vent = go.AddComponent<VentController>();
                List<SetupFieldInfo> fields = SetupFields.Describe(((IEditableSetup)vent).DescribeSetup());

                Assert.AreEqual(new[] { "enabled", "targetPressureKpa", "checksRoom", "checksLine", "lineMinimumKpa", "overclocked", "fanWearPercent" }, fields.ConvertAll(field => field.Field).ToArray());
                Assert.AreEqual(AtmosPortConstants.VentMaxPressureKpa, fields[1].Max, "the vent's own clamp");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
