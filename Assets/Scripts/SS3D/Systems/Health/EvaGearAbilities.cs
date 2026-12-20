using System;
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Abilities;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The body's gear switches on the ability bar (<c>main-hud.md</c> §8a, <c>armor.md</c> §6): internals, magboots, the
    /// integrated suit helmet, the suit's jetpack and the helmet's lamp, each a slot while its gear is worn, active while
    /// on and locked while the body cannot work it. Client only, for the body the local player controls; a switch is still
    /// <see cref="EvaGearController"/>'s ServerRpc, checked there.
    /// </summary>
    [RequireComponent(typeof(EvaGearController))]
    public sealed class EvaGearAbilities : Actor
    {
        [SerializeField]
        private AbilityDefinition _internals;

        [SerializeField]
        private AbilityDefinition _magboots;

        [SerializeField]
        private AbilityDefinition _helmet;

        [SerializeField]
        private AbilityDefinition _jetpack;

        [SerializeField]
        private AbilityDefinition _helmetLight;

        private EvaGearController _gear;
        private AbilitySubSystem _abilities;
        private Switch _internalsSwitch;
        private Switch _magbootsSwitch;
        private Switch _helmetSwitch;
        private Switch _jetpackSwitch;
        private Switch _helmetLightSwitch;

        public AbilityDefinition Internals => _internals;

        public AbilityDefinition Magboots => _magboots;

        public AbilityDefinition Helmet => _helmet;

        public AbilityDefinition Jetpack => _jetpack;

        public AbilityDefinition HelmetLight => _helmetLight;

        /// <summary>Recipes: the five slots' looks.</summary>
        public void SetDefinitions(AbilityDefinition internals, AbilityDefinition magboots, AbilityDefinition helmet,
            AbilityDefinition jetpack, AbilityDefinition helmetLight)
        {
            _internals = internals;
            _magboots = magboots;
            _helmet = helmet;
            _jetpack = jetpack;
            _helmetLight = helmetLight;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _gear = GetComponent<EvaGearController>();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        protected override void OnDestroyed()
        {
            RemoveAll();
            base.OnDestroyed();
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            // Only the body the local player controls: a corpse loses its owner when the ghost takes the mind.
            if (!_gear.IsClientInitialized || !_gear.IsOwner)
            {
                RemoveAll();
                return;
            }

            if (!Bind())
                return;

            bool locked = !_gear.CanSwitch;

            // Slots keep the order they were granted in, so this is the order of gear put on at once.
            _internalsSwitch.Show(_abilities, _gear.InternalsAvailable, _gear.InternalsOn, locked);
            _magbootsSwitch.Show(_abilities, _gear.MagbootsAvailable, _gear.MagbootsOn, locked);
            _helmetSwitch.Show(_abilities, _gear.HelmetAvailable, _gear.HelmetOn, locked);
            _jetpackSwitch.Show(_abilities, _gear.JetpackAvailable, _gear.JetpackOn, locked);
            _helmetLightSwitch.Show(_abilities, _gear.HelmetLightAvailable, _gear.HelmetLightOn, locked);
        }

        private bool Bind()
        {
            if (_abilities != null)
                return true;

            if (!SubSystems.TryGet(out InputSubSystem input) || !SubSystems.TryGet(out AbilitySubSystem abilities))
                return false;

            _abilities = abilities;
            _internalsSwitch = new Switch(_internals, input.Inputs.Hotkeys.ToggleInternals, _gear.ClientToggleInternals);
            _magbootsSwitch = new Switch(_magboots, input.Inputs.Hotkeys.ToggleMagboots, _gear.ClientToggleMagboots);
            _helmetSwitch = new Switch(_helmet, null, _gear.ClientToggleHelmet);
            _jetpackSwitch = new Switch(_jetpack, null, _gear.ClientToggleJetpack);
            _helmetLightSwitch = new Switch(_helmetLight, null, _gear.ClientToggleHelmetLight);
            return true;
        }

        private void RemoveAll()
        {
            if (_abilities == null)
                return;

            _internalsSwitch.Remove(_abilities);
            _magbootsSwitch.Remove(_abilities);
            _helmetSwitch.Remove(_abilities);
            _jetpackSwitch.Remove(_abilities);
            _helmetLightSwitch.Remove(_abilities);
        }

        /// <summary>One switch as an ability: green on the bar while on.</summary>
        private sealed class Switch : IAbilitySwitch
        {
            private readonly Action _toggle;
            private bool _registered;

            public Switch(AbilityDefinition definition, InputAction hotkey, Action toggle)
            {
                Definition = definition;
                Hotkey = hotkey;
                _toggle = toggle;
            }

            public AbilityDefinition Definition { get; }

            public InputAction Hotkey { get; }

            public bool IsActive { get; private set; }

            public bool IsLocked { get; private set; }

            public event Action StateChanged;

            public void Activate()
            {
                if (!IsLocked)
                    _toggle();
            }

            /// <summary>Puts the slot on the bar while its gear is worn, drawn as the switch stands.</summary>
            public void Show(AbilitySubSystem abilities, bool available, bool on, bool locked)
            {
                bool changed = IsActive != on || IsLocked != locked;
                IsActive = on;
                IsLocked = locked;

                if (!available || Definition == null)
                {
                    Remove(abilities);
                }
                else if (!_registered)
                {
                    _registered = true;
                    abilities.Register(this);
                }
                else if (changed)
                {
                    StateChanged?.Invoke();
                }
            }

            public void Remove(AbilitySubSystem abilities)
            {
                if (!_registered)
                    return;

                _registered = false;
                abilities.Unregister(this);
            }
        }
    }
}
