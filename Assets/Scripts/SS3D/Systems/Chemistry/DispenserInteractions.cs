using System.Collections.Generic;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// A dispenser's verbs until its panel lands (liquid-transfer-foundation PR3): put a vessel in (swapping one already
    /// there), take it out, a Dispense list with one entry per tap, and an Amount list over the vessel's own amounts.
    /// </summary>
    public static class DispenserVerbs
    {
        public static readonly RadialCategorySegment DispenseCategory = new("dispense", "Dispense", InteractionIcons.Fill, order: 0);

        /// <summary>The verbs for what is in it now: the amount list follows the vessel's own steps.</summary>
        public static IInteraction[] For(ReagentDispenser dispenser)
        {
            int steps = dispenser.Vessel != null ? dispenser.Vessel.TransferStepsMl.Count : 0;
            var verbs = new List<IInteraction>(2 + dispenser.TapCount + steps)
            {
                new PutVesselInInteraction(),
                new TakeVesselOutInteraction(),
            };

            for (int i = 0; i < dispenser.TapCount; i++)
            {
                verbs.Add(new DispenseInteraction(i));
            }

            for (int i = 0; i < steps; i++)
            {
                verbs.Add(new SetDispenserAmountInteraction(i));
            }

            return verbs.ToArray();
        }

        /// <summary>The hand an event came through.</summary>
        public static Hand HandOf(InteractionEvent interactionEvent)
        {
            IInteractionSource source = interactionEvent?.Source;
            return source is Hand hand ? hand : source?.GetComponentInTree<Hand>();
        }

        /// <summary>The dispenser an event targets and the vessel in it, if there is one.</summary>
        public static bool TryGetVessel(InteractionEvent interactionEvent, out ReagentDispenser dispenser, out SubstanceContainer vessel)
        {
            vessel = null;
            dispenser = interactionEvent?.Target as ReagentDispenser;
            if (dispenser != null)
            {
                vessel = dispenser.Vessel;
            }

            return vessel != null;
        }
    }

    /// <summary>Puts the held open vessel in; one already there comes back to the hand (/tg/ <c>replace_beaker</c>).</summary>
    public sealed class PutVesselInInteraction : IInteraction
    {
        // Over a plain use of the machine, as the charger's insert.
        public int Priority => 61;

        public string GetName(InteractionEvent interactionEvent) =>
            interactionEvent?.Target is ReagentDispenser { Vessel: not null } ? "Swap vessel" : "Put in";

        public string GetGenericName() => "PutVesselIn";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.ContainerStore;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand hand = DispenserVerbs.HandOf(interactionEvent);
            return interactionEvent?.Target is ReagentDispenser dispenser && interactionEvent.Source is Item held && dispenser.Fits(held)
                   && held.TryGetComponent(out SubstanceContainer vessel) && ReagentDispenser.Accepts(vessel)
                   && hand != null && hand.CanActNow() && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is ReagentDispenser dispenser && interactionEvent.Source is Item held)
            {
                dispenser.ServerPutIn(held, DispenserVerbs.HandOf(interactionEvent));
            }

            return false;
        }
    }

    /// <summary>Takes the vessel out into the empty hand.</summary>
    public sealed class TakeVesselOutInteraction : IInteraction
    {
        public int Priority => 61;

        public string GetName(InteractionEvent interactionEvent) => "Take out";

        public string GetGenericName() => "TakeVesselOut";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            DispenserVerbs.TryGetVessel(interactionEvent, out _, out _) && interactionEvent.Source is Hand hand && hand.IsEmpty()
            && hand.CanActNow() && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is ReagentDispenser dispenser && interactionEvent.Source is Hand hand)
            {
                dispenser.ServerTakeOut(hand);
            }

            return false;
        }
    }

    /// <summary>
    /// One tap, in the Dispense list: pours the vessel's amount of its reagent at once (/tg/). Says how much went in, or that
    /// the store needs to recharge; it refuses with no power, no vessel or a full one.
    /// </summary>
    public sealed class DispenseInteraction : IInteraction, INarratedInteraction, IMenuOnlyInteraction, IRadialCategoryProvider
    {
        public const string Dispensed = "action.dispense";
        public const string Drained = "action.dispenser_drained";

        private static readonly IReadOnlyList<RadialCategorySegment> Path = new[] { DispenserVerbs.DispenseCategory };

        private readonly int _tap;
        private string _line;
        private SubstanceContainer _vessel;
        private float _added;

        public DispenseInteraction(int tap) => _tap = tap;

        public int Priority => 10 - Mathf.Min(_tap, 9);

        public string GetName(InteractionEvent interactionEvent) =>
            interactionEvent?.Target is ReagentDispenser dispenser ? dispenser.TapName(_tap) : "Tap";

        public string GetGenericName() => "Dispense" + _tap;

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent) => Path;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            DispenserVerbs.TryGetVessel(interactionEvent, out ReagentDispenser dispenser, out SubstanceContainer vessel)
            && dispenser.IsPowered && ReagentDispenser.Accepts(vessel)
            && vessel.RemainingVolumeMl > SubstanceConstants.VolumeEpsilonMl
            && dispenser.TapReagent(_tap) != ReagentRegistry.None && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            if (DispenserVerbs.TryGetVessel(interactionEvent, out ReagentDispenser dispenser, out SubstanceContainer vessel))
            {
                _vessel = vessel;
                _added = dispenser.ServerDispense(_tap);
                _line = _added > 0f ? Dispensed
                    : DispenserRules.PourMl(vessel.TransferAmountMl, vessel.RemainingVolumeMl) > dispenser.ChargeMl ? Drained
                    : null;
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_line == null || _vessel == null)
            {
                return false;
            }

            narration = PourLines.ToActor(interactionEvent, _line, _vessel.NetworkObject, _line == Dispensed ? _added : float.NaN);
            return true;
        }
    }

    /// <summary>One of the vessel's own amounts, in the dispenser's Amount list: the same setting E steps on the vessel.</summary>
    public sealed class SetDispenserAmountInteraction : IInteraction, INarratedInteraction, IMenuOnlyInteraction, IRadialCategoryProvider
    {
        private static readonly IReadOnlyList<RadialCategorySegment> Path = new[] { SetPourAmountInteraction.AmountCategory };

        private readonly int _index;
        private SubstanceContainer _set;

        public SetDispenserAmountInteraction(int index) => _index = index;

        public int Priority => 1;

        public string GetName(InteractionEvent interactionEvent) =>
            DispenserVerbs.TryGetVessel(interactionEvent, out _, out SubstanceContainer vessel) && _index < vessel.TransferStepsMl.Count
                ? PourSteps.ListEntryName(vessel.TransferStepsMl[_index], vessel.StepIndex == _index)
                : "Amount";

        public string GetGenericName() => "DispenserAmount" + _index;

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent) => Path;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            DispenserVerbs.TryGetVessel(interactionEvent, out _, out SubstanceContainer vessel)
            && vessel.TransferStepsMl.Count > 1 && _index < vessel.TransferStepsMl.Count
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _set = null;
            if (DispenserVerbs.TryGetVessel(interactionEvent, out _, out SubstanceContainer vessel))
            {
                vessel.ServerSetStep(_index);
                _set = vessel;
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration) =>
            PourAmountLine.TryGet(interactionEvent, _set, out narration);
    }
}
