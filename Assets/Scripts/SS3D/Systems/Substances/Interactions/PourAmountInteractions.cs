using System.Collections.Generic;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// One of the held vessel's pour amounts, in its menu's Amount list (chemistry §11, owner 2026-12-16): every step listed,
    /// the set one said to be set in words, one pick sets it. Menu-only, so the use key never runs it.
    /// </summary>
    public sealed class SetPourAmountInteraction : IInteraction, INarratedInteraction, IMenuOnlyInteraction, IRadialCategoryProvider
    {
        /// <summary>The Amount list in the wheel and the item row.</summary>
        public static readonly RadialCategorySegment AmountCategory = new("pour-amount", "Amount", InteractionIcons.Configure, order: 10);

        private static readonly IReadOnlyList<RadialCategorySegment> Path = new[] { AmountCategory };

        private readonly int _index;
        private SubstanceContainer _set;

        public SetPourAmountInteraction(int index) => _index = index;

        // Below the vessel's other verbs, so the list sits after them.
        public int Priority => 1;

        public string GetName(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetHeldTarget(interactionEvent, out SubstanceContainer vessel) && _index < vessel.TransferStepsMl.Count
                ? PourSteps.ListEntryName(vessel.TransferStepsMl[_index], vessel.StepIndex == _index)
                : "Amount";

        public InteractionId Id => InteractionId.Of(GetType(), "PourAmount" + _index);

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent) => Path;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetHeldTarget(interactionEvent, out SubstanceContainer vessel) && HeldVessel.IsUsable(vessel)
            && vessel.TransferStepsMl.Count > 1 && _index < vessel.TransferStepsMl.Count;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _set = null;
            if (HeldVessel.TryGetHeldTarget(interactionEvent, out SubstanceContainer vessel))
            {
                vessel.ServerSetStep(_index);
                _set = vessel;
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration) =>
            PourAmountLine.TryGet(interactionEvent, _set, out narration);
    }

    /// <summary>
    /// Steps the held vessel's pour amount: the use key's next step, wrapping (/tg/'s <c>attack_self</c>), on any vessel with
    /// more than one amount (owner, 2026-12-18: E means the same on a mug as on a beaker); and one up or one down, stopping at
    /// the ends, for the two pour amount keys. None is listed in a
    /// menu (<see cref="IAmountStepInteraction"/>), which lists the amounts themselves.
    /// </summary>
    public sealed class StepPourAmountInteraction : IInteraction, INarratedInteraction, IAmountStepInteraction
    {
        private SubstanceContainer _set;

        public StepPourAmountInteraction(int direction) => Direction = direction;

        public int Direction { get; }

        // Over drinking, so the use key steps; the keys' steps never run on the use key (menu-only below).
        public int Priority => 45;

        public string GetName(InteractionEvent interactionEvent) =>
            Direction > 0 ? "Pour amount up" : Direction < 0 ? "Pour amount down" : "Next pour amount";

        public InteractionId Id => InteractionId.Of(GetType(), Direction > 0 ? "PourAmountUp" : Direction < 0 ? "PourAmountDown" : "PourAmountNext");

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Configure;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetHeldTarget(interactionEvent, out SubstanceContainer vessel) && HeldVessel.IsUsable(vessel)
            && vessel.TransferStepsMl.Count > 1;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _set = null;
            if (HeldVessel.TryGetHeldTarget(interactionEvent, out SubstanceContainer vessel))
            {
                int count = vessel.TransferStepsMl.Count;
                vessel.ServerSetStep(Direction == 0 ? PourSteps.Next(vessel.StepIndex, count) : PourSteps.Step(vessel.StepIndex, count, Direction));
                _set = vessel;
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration) =>
            PourAmountLine.TryGet(interactionEvent, _set, out narration);
    }

    /// <summary>The pour amount keys' steps: as <see cref="StepPourAmountInteraction"/>, but never on the use key.</summary>
    public sealed class KeyStepPourAmountInteraction : IInteraction, INarratedInteraction, IAmountStepInteraction, IMenuOnlyInteraction
    {
        private readonly StepPourAmountInteraction _step;

        public KeyStepPourAmountInteraction(int direction) => _step = new StepPourAmountInteraction(direction);

        public int Direction => _step.Direction;

        public int Priority => 0;

        public string GetName(InteractionEvent interactionEvent) => _step.GetName(interactionEvent);

        public InteractionId Id => InteractionId.Of(GetType(), ((IInteraction)_step).Id.Name);

        public Sprite GetIcon(InteractionEvent interactionEvent) => _step.GetIcon(interactionEvent);

        public bool CanInteract(InteractionEvent interactionEvent) => _step.CanInteract(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference) => _step.Start(interactionEvent, reference);

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration) =>
            _step.TryGetNarration(interactionEvent, out narration);
    }

    /// <summary>"Pouring 10 mL": every change of the amount says the new one, in words.</summary>
    internal static class PourAmountLine
    {
        public static bool TryGet(InteractionEvent interactionEvent, SubstanceContainer vessel, out InteractionNarration narration)
        {
            narration = default;
            if (vessel == null)
            {
                return false;
            }

            narration = PourLines.ToActor(interactionEvent, PourLines.AmountSet, vessel.NetworkObject, vessel.TransferAmountMl);
            return true;
        }
    }
}
