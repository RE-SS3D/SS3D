using System;
using NUnit.Framework;
using SS3D.Systems.Abilities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EditorTests
{
    public sealed class AbilitySlotModelTests
    {
        private sealed class FakeSource : IAbilitySource
        {
            private bool _active;

            public FakeSource(AbilityDefinition definition) => Definition = definition;

            public AbilityDefinition Definition { get; }

            public bool IsActive => _active;

            public bool IsLocked => false;

            public InputAction Hotkey => null;

            public int Activations { get; private set; }

            public event Action StateChanged;

            public void Activate()
            {
                Activations++;
                _active = !_active;
                StateChanged?.Invoke();
            }
        }

        private AbilityDefinition _definition;

        [SetUp]
        public void SetUp()
        {
            _definition = ScriptableObject.CreateInstance<AbilityDefinition>();
            _definition.Configure("test", "Test", "A test ability", null);
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_definition);

        [Test]
        public void Empty_IsHidden()
        {
            AbilitySlotModel model = new();
            Assert.IsFalse(model.IsVisible);
            Assert.AreEqual(0, model.Count);
            Assert.IsNull(model.SourceAt(0));
            Assert.IsFalse(model.TryActivate(0));
        }

        [Test]
        public void OneAbility_ShowsOneSlotOnKeyJ()
        {
            AbilitySlotModel model = new();
            model.Add(new FakeSource(_definition));
            Assert.IsTrue(model.IsVisible);
            Assert.AreEqual(1, model.Count);
            Assert.AreEqual("J", AbilitySlotModel.DefaultKeyLabel(0), "1 and 3 turn the camera");
            Assert.AreEqual(string.Empty, AbilitySlotModel.DefaultKeyLabel(1), "2 changes the intent");
            Assert.AreEqual(string.Empty, AbilitySlotModel.DefaultKeyLabel(2));
            Assert.AreEqual("9", AbilitySlotModel.DefaultKeyLabel(8));
            Assert.AreEqual(string.Empty, AbilitySlotModel.DefaultKeyLabel(9));
        }

        [Test]
        public void Slots_KeepGrantOrder_AndCloseUpOnRemove()
        {
            AbilitySlotModel model = new();
            FakeSource a = new(_definition), b = new(_definition), c = new(_definition);
            model.Add(a);
            model.Add(b);
            model.Add(c);
            Assert.AreSame(b, model.SourceAt(1));

            model.Remove(b);
            Assert.AreSame(c, model.SourceAt(1));
            Assert.IsFalse(model.Add(a), "a source takes one slot");
        }

        [Test]
        public void Full_RefusesATenthSlot()
        {
            AbilitySlotModel model = new();
            for (int i = 0; i < AbilitySlotModel.MaxSlots; i++)
                Assert.IsTrue(model.Add(new FakeSource(_definition)));

            Assert.IsFalse(model.Add(new FakeSource(_definition)));
        }

        [Test]
        public void Activate_UsesTheSlot_AndReportsActive()
        {
            AbilitySlotModel model = new();
            FakeSource source = new(_definition);
            model.Add(source);
            int changes = 0;
            model.Changed += () => changes++;

            Assert.IsTrue(model.TryActivate(0));
            Assert.AreEqual(1, source.Activations);
            Assert.IsTrue(model.IsActive(0));
            Assert.AreEqual(1, changes, "the source's state change reaches the bar");

            model.Remove(source);
            source.Activate();
            Assert.AreEqual(2, changes, "only the removal, not the removed source's later change");
        }

        [Test]
        public void Clear_EmptiesTheBar()
        {
            AbilitySlotModel model = new();
            model.Add(new FakeSource(_definition));
            model.Clear();
            Assert.IsFalse(model.IsVisible);
        }
    }
}
