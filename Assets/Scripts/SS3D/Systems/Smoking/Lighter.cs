using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// A Zippo (smoking.md §4, /tg/ <c>lighter.dm</c>): the use key flips it open and lights it, lights the smoke in your hand or
    /// mouth, and flips it shut. An open flame, so plasma and spilled fuel catch from it. The server holds the state;
    /// <see cref="LighterVisuals"/> shows it.
    /// </summary>
    public sealed class Lighter : InteractionTargetNetworkBehaviour, IToggleable, IInteractionSourceExtension, ISmokeLight
    {
        /// <summary>Below picking it up; in hand, where that is not offered, it is the use key's verb.</summary>
        private const int TogglePriority = 20;

        private readonly SyncVar<bool> _isLit = new();
        private readonly CarriedFlame _flame = new();

        private Item _item;

        public bool IsBurning => _isLit.Value;

        public bool GetState() => _isLit.Value;

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

        public void Toggle()
        {
            if (this.RefuseOnClient()) return;
            _isLit.Value = !_isLit.Value && CanBurn(out _);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            LightSmokeInteraction.WithClicked(Item, interactionEvent),
            new ToggleInteraction
            {
                Device = this, Priority = TogglePriority, RangeCheck = false, OffName = "Light", OnName = "Close", CanInteractCallback = CanSwitch,
            },
        };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context) =>
            LightSmokeInteraction.AddFor(Item, targets, interactions);

        // Put away it can only be shut: lit there, it would go out again at once.
        private bool CanSwitch(InteractionEvent interactionEvent) =>
            (_isLit.Value || CarriedFlame.IsInTheOpen(Item, out _))
            && (HeldItems.IsItemInActorHands(interactionEvent.Source, Item)
                || (!HeldBy.AnotherBodyThan(interactionEvent.Source, Item) && InteractionExtensions.RangeCheck(interactionEvent)));

        // Not put away, and with air to burn in.
        private bool CanBurn(out Vector3 at) => CarriedFlame.IsInTheOpen(Item, out at) && SmokeAirCheck.CanBurnAt(at);

        private void Update()
        {
            if (!IsServerInitialized || !_isLit.Value || !_flame.IsDue(Time.deltaTime))
            {
                return;
            }

            // Put away, or without air, it shuts.
            if (!CanBurn(out Vector3 at))
            {
                _isLit.Value = false;
                return;
            }

            CarriedFlame.HeatAt(at);
        }
    }
}
