#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Inventory.Items.Generic
{
    /// <summary>
    /// A carried light, such as the flashlight: Use (E) with it in hand, or Turn on / Turn off in its radial menu,
    /// switches it. The server holds the state; each client shows it through <see cref="HandheldLightVisuals"/>.
    /// It needs no power (rendering-lighting.md §3, Hero tier).
    /// </summary>
    public sealed class HandheldLight : InteractionTargetNetworkBehaviour, IToggleable
    {
        /// <summary>
        /// Below <see cref="Interactions.PickupInteraction"/>, so a click on a light lying about picks it up. In hand,
        /// where pickup is not offered, the toggle is the Use verb.
        /// </summary>
        private const int TogglePriority = 20;

        private readonly SyncVar<bool> _isOn = new();

        private IInteraction[] _interactions;
        private Item _item;

        public bool IsOn => _isOn.Value;

        public bool GetState() => _isOn.Value;

        [Server]
        public void Toggle() => _isOn.Value = !_isOn.Value;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                // The reach check refuses a held item (its colliders are off), so holding it is enough.
                new ToggleInteraction { Priority = TogglePriority, RangeCheck = false, CanInteractCallback = CanSwitch },
            };

        private bool CanSwitch(InteractionEvent interactionEvent) =>
            HeldBy.BodyOf(interactionEvent.Source, Item) || InteractionExtensions.RangeCheck(interactionEvent);

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();
    }
}
