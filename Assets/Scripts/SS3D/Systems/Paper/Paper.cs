using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// A sheet of paper: a two-sided <see cref="NetworkedCanvas"/> you read, or write on with a
    /// <see cref="WritingUtensil"/>. Click it with a pen, or use it while the other hand holds one, to write;
    /// use it with nothing to write with to read it.
    /// </summary>
    [RequireComponent(typeof(NetworkedCanvas))]
    public sealed class Paper : InteractionTargetBehaviour
    {
        private NetworkedCanvas _canvas;

        public NetworkedCanvas Canvas => _canvas != null ? _canvas : _canvas = GetComponent<NetworkedCanvas>();

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new OpenPaperInteraction(this) };

        /// <summary>The utensil an interaction writes with: the item clicked with, else whatever the other hand holds.</summary>
        public static WritingUtensil UtensilFor(InteractionEvent interactionEvent, Item paper)
        {
            if (interactionEvent.Source is Component source && source.TryGetComponent(out WritingUtensil held))
            {
                return held;
            }

            Hand hand = interactionEvent.Source?.GetRootSource() as Hand;
            if (hand == null || hand.HandsController == null)
            {
                return null;
            }

            foreach (Hand other in hand.HandsController.PlayerHands)
            {
                Item item = other != null ? other.ItemInHand : null;
                if (item != null && item != paper && item.TryGetComponent(out WritingUtensil utensil))
                {
                    return utensil;
                }
            }

            return null;
        }

        private sealed class OpenPaperInteraction : IInteraction
        {
            private readonly Paper _paper;

            public OpenPaperInteraction(Paper paper) => _paper = paper;

            /// <summary>Writing with a pen in hand beats picking up (which needs an empty hand anyway); reading stays below pickup.</summary>
            public int Priority => 5;

            public string GetGenericName() => "Paper";

            public string GetName(InteractionEvent interactionEvent) =>
                UtensilFor(interactionEvent, _paper.GetComponent<Item>()) != null ? "Write" : "Read";

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                InteractionIconLookup.Get(UtensilFor(interactionEvent, _paper.GetComponent<Item>()) != null ? InteractionIcons.Type : InteractionIcons.Look);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _paper != null
                && interactionEvent.Source?.GetRootSource() is Hand
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!CanInteract(interactionEvent) || !_paper.Canvas.IsServer)
                {
                    return false;
                }

                Hand hand = interactionEvent.Source.GetRootSource() as Hand;
                _paper.Canvas.ServerOpenEditor(hand, UtensilFor(interactionEvent, _paper.GetComponent<Item>()));
                return false;
            }
        }
    }
}
