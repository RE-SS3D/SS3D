using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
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

        /// <summary>Seconds between the flame's heat on its tile.</summary>
        private const float FlameSeconds = 0.5f;

        private readonly SyncVar<bool> _isLit = new();

        private Item _item;
        private float _sinceFlame;

        public bool IsBurning => _isLit.Value;

        public bool GetState() => _isLit.Value;

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

        public void Toggle()
        {
            if (this.RefuseOnClient()) return;
            _isLit.Value = !_isLit.Value && SmokeAirCheck.CanBurnAt(transform.position);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new LightSmokeInteraction(SmokerBody.UnlitSmokeFor(HeldItems.GetActingHand(interactionEvent)), Item),
            new ToggleInteraction
            {
                Device = this, Priority = TogglePriority, RangeCheck = false, OffName = "Light", OnName = "Close", CanInteractCallback = CanSwitch,
            },
        };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context) =>
            LightSmokeInteraction.AddFor(Item, targets, interactions);

        private bool CanSwitch(InteractionEvent interactionEvent) =>
            HeldItems.IsItemInActorHands(interactionEvent.Source, Item)
            || (!HeldBy.AnotherBodyThan(interactionEvent.Source, Item) && InteractionExtensions.RangeCheck(interactionEvent));

        private void Update()
        {
            if (!IsServerInitialized || !_isLit.Value)
            {
                return;
            }

            _sinceFlame += Time.deltaTime;
            if (_sinceFlame < FlameSeconds)
            {
                return;
            }

            _sinceFlame = 0f;
            Entity carrier = SmokerBody.Carrier(Item);
            if (Item.Container != null && carrier == null)
            {
                // Put away, it shuts.
                _isLit.Value = false;
                return;
            }

            Vector3 at = transform.position;
            if (carrier != null)
            {
                at = new Vector3(carrier.transform.position.x, at.y, carrier.transform.position.z);
            }

            if (!SmokeAirCheck.CanBurnAt(at))
            {
                _isLit.Value = false;
            }
            else if (SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.ServerExposeHeat(at, AtmosIgnition.OpenFlameTemperature, openFlame: true);
            }
        }
    }
}
