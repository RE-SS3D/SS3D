using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>Hooks the held trash bag on, or puts the held upgrade in. Offered with one there too, which says so, or a click would drop it.</summary>
    public sealed class FitOnJanicartInteraction : IPlaceInteraction, IHeldItemInteraction
    {
        private readonly Janicart _cart;

        public FitOnJanicartInteraction(Janicart cart) => _cart = cart;

        public int Priority => 46;

        public string GetName(InteractionEvent interactionEvent) =>
            Janicart.IsUpgrade(interactionEvent.Source as Item) ? "Install upgrade" : "Hook on";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _cart != null && _cart.Takes(interactionEvent.Source as Item) && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _cart.ServerFit(interactionEvent.Source as Item, InteractionActor.Of(interactionEvent));
            return false;
        }
    }

    /// <summary>
    /// Takes the trash bag off its hook. From the menu, for a click on the cart gets on it; a click on the bag itself takes it
    /// too (/tg/'s right click).
    /// </summary>
    public sealed class UnhookBagInteraction : TakeFromCartInteraction, IMenuOnlyInteraction
    {
        public UnhookBagInteraction(CartSlot slot)
            : base(slot)
        {
        }
    }

    /// <summary>/tg/ <c>screwdriver_act</c>: takes the upgrade out, at once.</summary>
    public sealed class RemoveUpgradeInteraction : IInteraction, IToolInteraction
    {
        private readonly Janicart _cart;

        public RemoveUpgradeInteraction(Janicart cart) => _cart = cart;

        public int Priority => 45;

        public string GetName(InteractionEvent interactionEvent) => "Remove upgrade";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _cart != null && _cart.Upgrade != null
            && AssemblyToolCheck.MatchesTool(interactionEvent.Source as Item, AssemblyToolKind.Screwdriver)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _cart.ServerRemoveUpgrade(AssemblyToolCheck.GetActingHand(interactionEvent));
            return false;
        }
    }
}
