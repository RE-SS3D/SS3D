using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Fills the held vessel from the clicked one by the held vessel's amount (/tg/'s <c>_cup.dm</c>
    /// <c>interact_with_atom_secondary</c>, <c>try_drain</c>): a mug from a bucket. The secondary verb, so it is picked
    /// from the wheel or the item row, never a plain click. Offered while the clicked vessel is drainable, open and holds
    /// something that pours, and the held one is refillable, open and not full.
    /// </summary>
    public sealed class FillFromInteraction : IInteraction, INarratedInteraction, IHeldItemInteraction, IMenuOnlyInteraction
    {
        private string _line;
        private SubstanceContainer _about;
        private float _moved;

        public int Priority => 30;

        public string GetName(InteractionEvent interactionEvent) =>
            !HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer held) ? "Fill from"
            : held.TryGetComponent(out Syringe _) ? PourSteps.DrawName(held.TransferAmountMl)
            : PourSteps.FillFromName(held.TransferAmountMl);

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        // A dropper draws up, and a tank fills, by a plain click instead (DrawUpInteraction, FillAtTankInteraction).
        public bool CanInteract(InteractionEvent interactionEvent) =>
            CanFill(interactionEvent) && !FillAtTankInteraction.IsAtTank(interactionEvent) && HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer held) && !held.TryGetComponent(out Dropper _);

        /// <summary>The clicked vessel gives out and holds something that pours, the held one takes in and has room, in reach.</summary>
        internal static bool CanFill(InteractionEvent interactionEvent)
        {
            return PourIntoInteraction.TryGetPair(interactionEvent, out SubstanceContainer held, out SubstanceContainer from)
                   && from.CanGiveOut && from.HasLoose
                   && held.CanTakeIn && held.RemainingVolumeMl > SubstanceConstants.VolumeEpsilonMl
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            if (!PourIntoInteraction.TryGetPair(interactionEvent, out SubstanceContainer held, out SubstanceContainer from))
            {
                return false;
            }

            _line = PourLines.RefusalFor(from, held, out _about);
            if (_line != null)
            {
                return false;
            }

            _moved = from.TransferVolume(held, from.Refillable ? held.TransferAmountMl : FillAtTankInteraction.AmountMl(held));
            _about = from;
            if (_moved > SubstanceConstants.VolumeEpsilonMl)
            {
                _line = PourLines.FilledFrom;
                HandPours.Raise(held);
            }
            else
            {
                _line = PourLines.IsFull;
                _about = held;
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_line == null || _about == null)
            {
                return false;
            }

            narration = PourLines.ToActor(interactionEvent, _line, _about.NetworkObject, _line == PourLines.FilledFrom ? _moved : float.NaN);
            return true;
        }
    }
}
