using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Cleaning;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Help-intent "Analyze gas" from a held gas analyzer (/tg/ <c>/obj/item/analyzer</c>, atmospherics.md §5): on a canister,
    /// a tank or a pipe it reads what is in it, on the floor the air over it. Resolves instantly. Doors, lockers and other
    /// machines keep their own click.
    /// </summary>
    public sealed class GasScanInteraction : IToolInteraction, IIntentRestrictedInteraction
    {
        private readonly GasAnalyzerInterfaceController _analyzer;
        private readonly bool _air;

        public GasScanInteraction(GasAnalyzerInterfaceController analyzer, bool air)
        {
            _analyzer = analyzer;
            _air = air;
        }

        public IntentType AllowedIntent => IntentType.Help;

        /// <summary>Above a canister's or a pump's own panel (60): with the analyzer in hand a click means reading it.</summary>
        public int Priority => _air ? FloorClick.Priority : 62;

        public string GetName(InteractionEvent interactionEvent) => _air ? "Analyze air" : "Analyze gas";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Examine;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _analyzer != null && TryGetSubject(interactionEvent, out _);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (TryGetSubject(interactionEvent, out GasAnalyzerSubject subject))
            {
                _analyzer.ServerScan(interactionEvent, subject);
            }

            return false;
        }

        private bool TryGetSubject(InteractionEvent interactionEvent, out GasAnalyzerSubject subject)
        {
            subject = null;
            if (_air)
            {
                if (!FloorClick.TryGetSpot(interactionEvent, out Vector3 spot))
                {
                    return false;
                }

                subject = GasAnalyzerSubject.AirAt(spot);
                return true;
            }

            subject = GasAnalyzerSubject.Of(interactionEvent?.Target);
            return subject != null && InteractionExtensions.RangeCheck(interactionEvent);
        }
    }
}
