using System.Collections.Generic;
using System.Reflection;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// The emitter's switch and power gating (supermatter-engine.plan.md emitter): it fires only on, bolted and
    /// powered; the ID lock holds the switch either way.
    /// </summary>
    public class EmitterControllerTests
    {
        private readonly List<GameObject> _instantiated = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void Emitter_FiresOnlyWhileOnAndPowered()
        {
            EmitterController emitter = Spawn(out GenericToggleInteractionTarget toggle);
            Assert.AreEqual(0, Shots(emitter, 20f, powered: true), "starts off");

            SetOn(toggle, true);
            emitter.Cadence.Reset();
            Assert.AreEqual(0, Shots(emitter, 20f, powered: false), "unpowered holds fire");
            Assert.IsFalse(emitter.IsPowered);

            Assert.AreEqual(1, Shots(emitter, 0.2f, powered: true), "the overdue shot goes when power returns");
            Assert.IsTrue(emitter.IsPowered);
            Assert.AreEqual(3, Shots(emitter, 6f, powered: true), "then the rest of the burst, 2 s apart");
        }

        [Test]
        public void Lock_HoldsTheSwitch_OnOrOff()
        {
            EmitterController emitter = Spawn(out GenericToggleInteractionTarget toggle);
            var toggleInteraction = (ToggleInteraction)toggle.CreateTargetInteractions(null)[0];
            Assert.IsTrue(toggleInteraction.CanInteractCallback(null), "starts unlocked");

            SetSyncVar(emitter, "_locked", true);
            Assert.IsTrue(emitter.ToggleLocked);
            Assert.IsFalse(toggleInteraction.CanInteractCallback(null), "locked while off");

            SetOn(toggle, true);
            Assert.IsFalse(toggleInteraction.CanInteractCallback(null), "locked while on");

            SetSyncVar(emitter, "_locked", false);
            Assert.IsTrue(toggleInteraction.CanInteractCallback(null));
        }

        private int Shots(EmitterController emitter, float seconds, bool powered)
        {
            int before = emitter.ShotsFired;
            int ticks = Mathf.RoundToInt(seconds / 0.2f);
            for (int i = 0; i < ticks; i++)
                emitter.ServerTick(0.2f, powered);

            return emitter.ShotsFired - before;
        }

        private EmitterController Spawn(out GenericToggleInteractionTarget toggle)
        {
            var go = new GameObject("Emitter");
            _instantiated.Add(go);
            go.AddComponent<PlacedTileObject>();
            toggle = go.AddComponent<GenericToggleInteractionTarget>();
            return go.AddComponent<EmitterController>();
        }

        private static void SetOn(GenericToggleInteractionTarget toggle, bool on) => SetSyncVar(toggle, "_on", on);

        private static void SetSyncVar(object owner, string field, bool value)
        {
            var names = new List<string>();
            for (System.Type type = owner.GetType(); type != null; type = type.BaseType)
            {
                foreach (FieldInfo info in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                {
                    if (info.FieldType != typeof(SyncVar<bool>))
                        continue;

                    names.Add(info.Name);
                    if (info.Name == field || info.Name.EndsWith(field))
                    {
                        ((SyncVar<bool>)info.GetValue(owner)).Value = value;
                        return;
                    }
                }
            }

            Assert.Fail($"No SyncVar<bool> {field} on {owner.GetType().Name}; found: {string.Join(", ", names)}");
        }
    }
}
