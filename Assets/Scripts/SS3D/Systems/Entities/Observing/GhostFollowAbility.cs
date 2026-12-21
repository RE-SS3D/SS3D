using System;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Abilities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// A ghost's follow (<c>observer.md</c> §3, follow-lock), its own slot on the ability bar. Using it opens the jump's
    /// player list for a follow (/tg/'s orbit menu lists the same people); a pick sets the ghost circling them
    /// (<see cref="GhostOrbit"/>) with the camera on them. Using it while following stops. Lives on the ghost prefab
    /// beside <see cref="GhostJumpAbility"/> and <see cref="GhostOrbit"/>.
    /// </summary>
    [RequireComponent(typeof(GhostJumpAbility), typeof(GhostOrbit))]
    public sealed class GhostFollowAbility : NetworkBehaviour, IAbilitySource
    {
        [SerializeField]
        private AbilityDefinition _definition;

        private GhostJumpAbility _jump;
        private GhostOrbit _orbit;
        private bool _registered;

        public AbilityDefinition Definition => _definition;

        /// <summary>Following someone, or choosing whom to follow.</summary>
        public bool IsActive => (_orbit != null && _orbit.IsOrbiting)
            || (_jump != null && _jump.PickerOpen && _jump.Mode == GhostPickerMode.Follow);

        public bool IsLocked => false;

        public InputAction Hotkey => null;

        public event Action StateChanged;

        /// <summary>Recipes and tests: the slot's look.</summary>
        public void SetDefinition(AbilityDefinition definition) => _definition = definition;

        public void Activate()
        {
            if (!Resolve())
                return;

            if (_orbit.IsOrbiting)
                _orbit.Stop();
            else if (_jump.PickerOpen && _jump.Mode == GhostPickerMode.Follow)
                _jump.SetPickerOpen(false);
            else
                _jump.OpenPicker(GhostPickerMode.Follow);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            UpdateRegistration();
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            UpdateRegistration();
        }

        public override void OnStopClient()
        {
            SetRegistered(false);
            base.OnStopClient();
        }

        private bool Resolve()
        {
            if (_jump == null)
                TryGetComponent(out _jump);
            if (_orbit == null)
                TryGetComponent(out _orbit);

            return _jump != null && _orbit != null;
        }

        private void RaiseStateChanged() => StateChanged?.Invoke();

        private void UpdateRegistration() => SetRegistered(IsOwner && _definition != null && Resolve());

        private void SetRegistered(bool registered)
        {
            if (_registered == registered)
                return;

            AbilitySubSystem abilities = SubSystems.GetOrNull<AbilitySubSystem>();
            if (abilities == null)
                return;

            _registered = registered;
            if (registered)
            {
                _jump.StateChanged += RaiseStateChanged;
                _orbit.Changed += RaiseStateChanged;
                abilities.Register(this);
            }
            else
            {
                if (_jump != null)
                    _jump.StateChanged -= RaiseStateChanged;
                if (_orbit != null)
                    _orbit.Changed -= RaiseStateChanged;

                abilities.Unregister(this);
            }
        }
    }
}
