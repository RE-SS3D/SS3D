using System;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Abilities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// A ghost's darkness toggle (<c>observer.md</c> §3), a slot on the ability bar: each use steps to the next
    /// <see cref="GhostLightingLevel"/>, as /tg/'s "Toggle Darkness" does. Client-only: what one ghost sees through
    /// changes nothing for anyone else, so the server is never asked. The level is kept between rounds, /tg/'s ghost
    /// lighting preference. Lives on the ghost prefab, so a living body never has it.
    /// </summary>
    public sealed class GhostDarknessAbility : NetworkBehaviour, IAbilitySource
    {
        public const string SavedLevelKey = "SS3D.Ghost.LightingLevel";

        [SerializeField]
        private AbilityDefinition _definition;

        private GhostLightingLevel _level = GhostLightingRules.Default;
        private bool _registered;

        public AbilityDefinition Definition => _definition;

        /// <summary>Lit up past the station's own lights.</summary>
        public bool IsActive => _registered && _level != GhostLightingLevel.Real;

        public bool IsLocked => false;

        public InputAction Hotkey => null;

        public GhostLightingLevel Level => _level;

        public event Action StateChanged;

        /// <summary>Recipes and tests: the slot's look.</summary>
        public void SetDefinition(AbilityDefinition definition) => _definition = definition;

        public void Activate() => SetLevel(GhostLightingRules.Next(_level));

        /// <summary>Owner: shows <paramref name="level"/> and keeps it for the next ghost.</summary>
        public void SetLevel(GhostLightingLevel level)
        {
            _level = level;
            PlayerPrefs.SetInt(SavedLevelKey, (int)level);
            if (_registered)
                ApplyLighting(level);

            StateChanged?.Invoke();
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

        // A ghost torn down without stopping as a client (a scene unload) still gives the light back.
        private void OnDestroy() => SetRegistered(false);

        private void UpdateRegistration() => SetRegistered(IsOwner && _definition != null);

        private void SetRegistered(bool registered)
        {
            if (_registered == registered)
                return;

            AbilitySubSystem abilities = SubSystems.GetOrNull<AbilitySubSystem>();
            if (registered && abilities == null)
                return;

            _registered = registered;
            if (registered)
            {
                _level = GhostLightingRules.FromSaved(PlayerPrefs.GetInt(SavedLevelKey, (int)GhostLightingRules.Default));
                ApplyLighting(_level);
                abilities.Register(this);
            }
            else
            {
                // The body after this ghost (a clone, a respawn) sees the station as the living do.
                ApplyLighting(GhostLightingLevel.Real);
                abilities?.Unregister(this);
            }

            StateChanged?.Invoke();
        }

        private void ApplyLighting(GhostLightingLevel level)
        {
            StationLightingRequests.SetAmbientFloor(this, GhostLightingRules.AmbientFloor(level));
            StationLightingRequests.SetFullbright(this, GhostLightingRules.IsFullbright(level));
        }
    }
}
