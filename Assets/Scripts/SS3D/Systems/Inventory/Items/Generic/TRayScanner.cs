using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Abilities;
using SS3D.Systems.Audio;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Inventory.Items.Generic
{
    /// <summary>
    /// The T-ray scanner (<c>fov.md</c> §6b; /tg/ <c>/obj/item/t_scanner</c>): while on and carried on the body, the
    /// carrier sees the cable, pipes and disposal under the floor around them. Use (E) in hand, Turn on / Turn off in its
    /// radial menu, or its slot on the ability bar switches it. The server holds the state; the vision system draws what
    /// it shows on the carrier's client only.
    /// </summary>
    public sealed class TRayScanner : InteractionTargetNetworkBehaviour, IToggleable, ICarriedAbilityProvider
    {
        /// <summary>Below pickup, so a click on a scanner lying about picks it up; in hand the toggle is the Use verb.</summary>
        private const int TogglePriority = 20;

        // /tg/ toggle_on: playsound(..., 20, TRUE, -2): quiet, heard by those right next to you.
        private const float SwitchVolume = 0.35f;
        private const float SwitchPitchOn = 1.25f;
        private const float SwitchPitchOff = 0.9f;
        private const float SwitchMinRange = 1f;
        private const float SwitchMaxRange = 4f;

        private readonly SyncVar<bool> _isOn = new();

        [SerializeField]
        private AbilityDefinition _ability;

        private IInteraction[] _interactions;
        private Item _item;
        private bool _clientStarted;

        public bool IsOn => _isOn.Value;

        public AbilityDefinition AbilityDefinition => _ability;

        public bool IsAbilityOn => _isOn.Value;

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

        /// <summary>Recipes: the slot's look.</summary>
        public void SetAbility(AbilityDefinition ability) => _ability = ability;

        /// <summary>Anywhere on the body counts, as /tg/ scans from any slot of the mob carrying it; a bag's contents never reach here.</summary>
        public bool OffersAbilityIn(ContainerType type) => type != ContainerType.None;

        public bool GetState() => _isOn.Value;

        public void Toggle()
        {
            if (IsServerInitialized)
                _isOn.Value = !_isOn.Value;
        }

        public void ServerToggleAbility() => Toggle();

        protected override void OnAwake()
        {
            base.OnAwake();
            _isOn.OnChange += HandleOnChanged;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _clientStarted = true;
        }

        public override void OnStopClient()
        {
            _clientStarted = false;
            base.OnStopClient();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                // The reach check refuses a held item (its colliders are off), so holding it is enough.
                new ToggleInteraction { Priority = TogglePriority, RangeCheck = false, CanInteractCallback = CanSwitch, Device = this },
            };

        private bool CanSwitch(InteractionEvent interactionEvent) =>
            HeldBy.BodyOf(interactionEvent.Source, Item) || InteractionExtensions.RangeCheck(interactionEvent);

        private void HandleOnChanged(bool previous, bool next, bool asServer)
        {
            // Values that arrive with the spawn are not a switch; only a change seen after it makes the sound.
            if (asServer || !_clientStarted || previous == next)
                return;

            if (!SubSystems.TryGet(out AudioSubSystem audio))
                return;

            audio.PlayAudioSourceLocal(AudioType.Sfx, AudioTrackIds.AlertCue, transform.position, null, false,
                SwitchVolume, next ? SwitchPitchOn : SwitchPitchOff, SwitchMinRange, SwitchMaxRange);
        }
    }
}
