using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Fills the held vessel from one that only gives out, a water or fuel tank: a plain click (/tg/'s <c>_cup.dm</c>
    /// <c>interact_with_atom</c>, <c>try_drain</c>). The same move as <see cref="FillFromInteraction"/>, which stays in the menu
    /// for a vessel a click pours into. Offered to a full vessel and at a dry tank too, to say so: Drop would otherwise put the
    /// bucket down on the tank. A dropper or syringe draws up its own way.
    /// </summary>
    public sealed class FillAtTankInteraction : IInteraction, INarratedInteraction, IHeldItemInteraction
    {
        private readonly FillFromInteraction _fill = new();

        public int Priority => 35;

        public string GetName(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer held) ? PourSteps.FillFromName(AmountMl(held)) : "Fill from";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            IsAtTank(interactionEvent) && InteractionExtensions.RangeCheck(interactionEvent);

        /// <summary>The clicked vessel gives out but never takes in, and the held one is an open vessel that takes in.</summary>
        internal static bool IsAtTank(InteractionEvent interactionEvent) =>
            PourIntoInteraction.TryGetPair(interactionEvent, out SubstanceContainer held, out SubstanceContainer from)
            && from.CanGiveOut && !from.Refillable && held.CanTakeIn
            && !held.TryGetComponent(out Dropper _) && !held.TryGetComponent(out Syringe _);

        /// <summary>Millilitres a click at a tank fills a vessel by.</summary>
        internal static float AmountMl(SubstanceContainer held) => held.TryGetComponent(out ITankFilled own) ? own.TankFillMl : held.TransferAmountMl;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference) => _fill.Start(interactionEvent, reference);

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration) =>
            _fill.TryGetNarration(interactionEvent, out narration);
    }
}
