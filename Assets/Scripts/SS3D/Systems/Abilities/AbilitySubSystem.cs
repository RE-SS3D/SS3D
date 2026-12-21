using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Inputs;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Abilities
{
    /// <summary>
    /// Client: the local player's abilities (<c>main-hud.md</c> §8a). Sources on what the local player controls
    /// register here while they do, and unregister when they despawn or change hands, so the slots follow the local
    /// entity through death, respawn and round end without this system knowing what an entity is. Keys Ability 1–9
    /// use the slot of the same number, and a source's own <see cref="IAbilitySource.Hotkey"/> uses it wherever it
    /// sits. The bar view reads <see cref="Slots"/> and listens to <see cref="AbilitiesChanged"/>.
    /// </summary>
    [ProcessScoped("ability key bindings, process-wide")]
    public sealed class AbilitySubSystem : SubSystem
    {
        private readonly AbilitySlotModel _slots = new();
        private readonly List<(InputAction Action, Action<InputAction.CallbackContext> Handler)> _keys = new();
        private readonly Dictionary<IAbilitySource, (InputAction Action, Action<InputAction.CallbackContext> Handler)> _hotkeys = new();

        /// <summary>Raised when a slot is added or removed, or turns active or locked.</summary>
        public event Action AbilitiesChanged;

        public AbilitySlotModel Slots => _slots;

        protected override void OnAwake()
        {
            base.OnAwake();
            _slots.Changed += RaiseChanged;
        }

        protected override void OnStart()
        {
            base.OnStart();
            BindKeys();
        }

        protected override void OnDestroyed()
        {
            foreach ((InputAction action, Action<InputAction.CallbackContext> handler) in _keys)
                action.performed -= handler;

            _keys.Clear();
            foreach ((InputAction action, Action<InputAction.CallbackContext> handler) in _hotkeys.Values)
                action.performed -= handler;

            _hotkeys.Clear();
            _slots.Changed -= RaiseChanged;
            _slots.Clear();
            base.OnDestroyed();
        }

        /// <summary>A source the local player now controls puts its ability on the bar.</summary>
        public void Register(IAbilitySource source)
        {
            if (!_slots.Add(source) || source.Hotkey == null)
                return;

            void Handler(InputAction.CallbackContext _) => source.Activate();
            source.Hotkey.performed += Handler;
            _hotkeys.Add(source, (source.Hotkey, Handler));
        }

        public void Unregister(IAbilitySource source)
        {
            if (!_slots.Remove(source) || !_hotkeys.Remove(source, out (InputAction Action, Action<InputAction.CallbackContext> Handler) hotkey))
                return;

            hotkey.Action.performed -= hotkey.Handler;
        }

        /// <summary>Uses the ability in <paramref name="slot"/> (0-based), as its key or a click does.</summary>
        public bool Activate(int slot) => _slots.TryActivate(slot);

        /// <summary>
        /// The key printed on <paramref name="slot"/>: the ability's own key when it has one bound, else the slot's
        /// key, as the player bound it or by default.
        /// </summary>
        public string KeyLabel(int slot)
        {
            string own = _slots.SourceAt(slot)?.Hotkey?.GetBindingDisplayString();
            if (!string.IsNullOrEmpty(own))
                return own;

            InputSubSystem input = SubSystems.GetOrNull<InputSubSystem>();
            if (input == null || slot < 0 || slot >= input.AbilityActions.Count)
                return AbilitySlotModel.DefaultKeyLabel(slot);

            string bound = input.AbilityActions[slot].GetBindingDisplayString();
            return string.IsNullOrEmpty(bound) ? string.Empty : bound;
        }

        private void BindKeys()
        {
            InputSubSystem input = SubSystems.GetOrNull<InputSubSystem>();
            if (input == null)
                return;

            IReadOnlyList<InputAction> actions = input.AbilityActions;
            for (int i = 0; i < actions.Count; i++)
            {
                int slot = i;
                void Handler(InputAction.CallbackContext _) => Activate(slot);
                actions[i].performed += Handler;
                _keys.Add((actions[i], Handler));
            }
        }

        private void RaiseChanged() => AbilitiesChanged?.Invoke();
    }
}
