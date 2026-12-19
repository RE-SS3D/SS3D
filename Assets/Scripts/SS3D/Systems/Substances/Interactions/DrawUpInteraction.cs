using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// A held, empty <see cref="Dropper"/> or <see cref="Syringe"/> draws up its amount from the clicked vessel (/tg/'s
    /// <c>dropper.dm</c> <c>interact_with_atom</c>: an empty dropper fills, a full one squirts). The same move as
    /// <see cref="FillFromInteraction"/>, but a plain click: on a dropper it is the only way in, so it doesn't hide in the menu.
    /// /tg/'s syringe draws on a right click; with no right click here, an empty syringe draws as the dropper does, and its
    /// menu's Draw tops it up.
    /// </summary>
    public sealed class DrawUpInteraction : IInteraction, INarratedInteraction, IHeldItemInteraction
    {
        private readonly FillFromInteraction _fill = new();

        public int Priority => 35;

        public string GetName(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer held) ? PourSteps.DrawUpName(held.TransferAmountMl) : "Draw up";

        public string GetGenericName() => "DrawUp";

        public Sprite GetIcon(InteractionEvent interactionEvent) => _fill.GetIcon(interactionEvent);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer held) && (held.TryGetComponent(out Dropper _) || held.TryGetComponent(out Syringe _)) && held.IsEmpty
            && FillFromInteraction.CanFill(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference) => _fill.Start(interactionEvent, reference);

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration) =>
            _fill.TryGetNarration(interactionEvent, out narration);
    }
}
