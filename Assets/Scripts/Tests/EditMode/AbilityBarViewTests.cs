using System;
using NUnit.Framework;
using SS3D.Systems.Abilities;
using SS3D.UI.MainHud.Abilities;
using UnityEngine;
using UnityEngine.UIElements;

namespace EditorTests
{
    /// <summary>A switch on the ability bar (main-hud.md §8a): green while on, dimmed while locked, its name saying which.</summary>
    public sealed class AbilityBarViewTests
    {
        private sealed class FakeSwitch : IAbilitySwitch
        {
            public FakeSwitch(AbilityDefinition definition) => Definition = definition;

            public event Action StateChanged;

            public AbilityDefinition Definition { get; }

            public bool IsActive { get; private set; }

            public bool IsLocked { get; private set; }

            public UnityEngine.InputSystem.InputAction Hotkey => null;

            public void Set(bool on, bool locked)
            {
                IsActive = on;
                IsLocked = locked;
                StateChanged?.Invoke();
            }

            public void Activate()
            {
            }
        }

        private sealed class FakeStepped : IAbilityStateLabel
        {
            public FakeStepped(AbilityDefinition definition) => Definition = definition;

            public event Action StateChanged;

            public AbilityDefinition Definition { get; }

            public bool IsActive => true;

            public bool IsLocked => false;

            public UnityEngine.InputSystem.InputAction Hotkey => null;

            public string StateLabel { get; private set; } = "First";

            public void Activate()
            {
                StateLabel = "Second";
                StateChanged?.Invoke();
            }
        }

        private AbilityDefinition _definition;
        private AbilityBarView _view;
        private AbilitySlotModel _slots;
        private FakeSwitch _internals;

        [SetUp]
        public void SetUp()
        {
            _definition = ScriptableObject.CreateInstance<AbilityDefinition>();
            _definition.Configure("eva-internals", "Internals", string.Empty, null);
            _view = new AbilityBarView();
            _view.Attach(new VisualElement(), null);
            _slots = new AbilitySlotModel();
            _internals = new FakeSwitch(_definition);
            _slots.Add(_internals);
            _view.Render(_slots, AbilitySlotModel.DefaultKeyLabel);
        }

        [TearDown]
        public void TearDown()
        {
            _view.Detach();
            UnityEngine.Object.DestroyImmediate(_definition);
        }

        [Test]
        public void SwitchIsOffUntilTurnedOn()
        {
            VisualElement slot = Slot();

            Assert.That(slot.ClassListContains("ability-slot--switch"), Is.True);
            Assert.That(slot.ClassListContains("ability-slot--on"), Is.False);
            Assert.That(TipText(slot), Is.EqualTo("Internals Off"));
        }

        [Test]
        public void TurningOnKeepsTheSlotAndMakesItGreen()
        {
            VisualElement before = Slot();

            _internals.Set(on: true, locked: false);
            _view.Render(_slots, AbilitySlotModel.DefaultKeyLabel);

            Assert.That(Slot(), Is.SameAs(before), "a state change must not rebuild the slot, or it loses its hover");
            Assert.That(before.ClassListContains("ability-slot--on"), Is.True);
            Assert.That(TipText(before), Is.EqualTo("Internals On"));
        }

        [Test]
        public void SteppedAbilityNamesItsStep()
        {
            FakeStepped stepped = new(_definition);
            _slots.Clear();
            _slots.Add(stepped);
            _view.Render(_slots, AbilitySlotModel.DefaultKeyLabel);
            Assert.That(TipText(Slot()), Is.EqualTo("Internals: First"));

            stepped.Activate();
            _view.Render(_slots, AbilitySlotModel.DefaultKeyLabel);
            Assert.That(TipText(Slot()), Is.EqualTo("Internals: Second"));
        }

        [Test]
        public void LockedSwitchDims()
        {
            _internals.Set(on: true, locked: true);
            _view.Render(_slots, AbilitySlotModel.DefaultKeyLabel);

            Assert.That(Slot().ClassListContains("ability-slot--locked"), Is.True);
        }

        [Test]
        public void NamesShowOnlyWhileShiftIsHeld()
        {
            Assert.That(_view.Root.ClassListContains(AbilityBarView.NamesClass), Is.False, "no names until Shift");

            _view.ShowNames(true);
            Assert.That(_view.Root.ClassListContains(AbilityBarView.NamesClass), Is.True);

            _view.ShowNames(false);
            Assert.That(_view.Root.ClassListContains(AbilityBarView.NamesClass), Is.False);
        }

        private VisualElement Slot() => _view.Root.Q(className: "ability-slot");

        private static string TipText(VisualElement slot) => slot.Q<Label>(className: "ability-slot__tipname").text;
    }
}
