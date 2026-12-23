using System;
using System.Collections.Generic;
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
    /// A ghost's Hide ghosts toggle (<c>observer.md</c> §3), a slot on the ability bar: each use steps to the next
    /// <see cref="GhostsShown"/>. Client-only: what one ghost sees changes nothing for anyone else, so the server is never
    /// asked. Every ghost carries it: the local player's holds the step, and each one hides its own body. The chips over a
    /// ghost's head (dead chat, action lines) ask <see cref="IsHidden"/>. Every new ghost starts with all shown.
    /// </summary>
    public sealed class GhostHideAbility : NetworkBehaviour, IAbilityStateLabel
    {
        [SerializeField]
        private AbilityDefinition _definition;

        private GhostsShown _shown = GhostHideRules.Default;
        private bool _registered;
        private bool _hidden;

        public AbilityDefinition Definition => _definition;

        /// <summary>Some ghosts are hidden.</summary>
        public bool IsActive => _registered && _shown != GhostsShown.All;

        public bool IsLocked => false;

        public InputAction Hotkey => null;

        public string StateLabel => GhostHideRules.Label(_shown);

        public GhostsShown Shown => _shown;

        public event Action StateChanged;

        /// <summary>Client: whether <paramref name="body"/> is a ghost the local player has hidden.</summary>
        public static bool IsHidden(Component body) =>
            body != null && body.TryGetComponent(out GhostHideAbility ghost) && ghost._hidden;

        /// <summary>Hides and shows <paramref name="ghosts"/> as <paramref name="mine"/>, the local player's (null for none), has it.</summary>
        public static void Apply(IReadOnlyList<GhostHideAbility> ghosts, GhostHideAbility mine)
        {
            GhostsShown shown = mine != null ? mine._shown : GhostsShown.All;
            foreach (GhostHideAbility ghost in ghosts)
            {
                if (ghost != null)
                    ghost.SetHidden(GhostHideRules.IsHidden(shown, ghost == mine));
            }
        }

        /// <summary>Recipes and tests: the slot's look.</summary>
        public void SetDefinition(AbilityDefinition definition) => _definition = definition;

        public void Activate() => SetShown(GhostHideRules.Next(_shown));

        /// <summary>Owner: shows only the ghosts <paramref name="shown"/> leaves.</summary>
        public void SetShown(GhostsShown shown)
        {
            _shown = shown;
            ApplyToAll();
            StateChanged?.Invoke();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            SceneRegistry<GhostHideAbility>.Register(this);
            UpdateRegistration();
            // A ghost that arrives after the player chose is hidden like the rest.
            ApplyToAll();
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            UpdateRegistration();
        }

        public override void OnStopClient()
        {
            Leave();
            base.OnStopClient();
        }

        // A ghost torn down without stopping as a client (a scene unload) still shows the others again.
        private void OnDestroy() => Leave();

        private void Leave()
        {
            SetRegistered(false);
            SceneRegistry<GhostHideAbility>.Unregister(this);
            SetHidden(false);
        }

        private void UpdateRegistration() => SetRegistered(IsOwner && _definition != null);

        private void SetRegistered(bool registered)
        {
            if (_registered == registered)
                return;

            AbilitySubSystem abilities = SubSystems.GetOrNull<AbilitySubSystem>();
            if (registered && abilities == null)
                return;

            _registered = registered;
            _shown = GhostHideRules.Default;
            if (registered)
                abilities.Register(this);
            else
                abilities?.Unregister(this);

            ApplyToAll();
            StateChanged?.Invoke();
        }

        private static void ApplyToAll()
        {
            IReadOnlyList<GhostHideAbility> ghosts = SceneRegistry<GhostHideAbility>.All;
            GhostHideAbility mine = null;
            foreach (GhostHideAbility ghost in ghosts)
            {
                if (ghost != null && ghost._registered)
                    mine = ghost;
            }

            Apply(ghosts, mine);
        }

        private void SetHidden(bool hidden)
        {
            if (_hidden == hidden)
                return;

            _hidden = hidden;
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
                RendererHiding.Set(renderer, RendererHiding.Reason.GhostHidden, hidden);
        }
    }
}
