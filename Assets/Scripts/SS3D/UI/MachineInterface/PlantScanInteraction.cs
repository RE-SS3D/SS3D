using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>Help-intent "Analyze plant" from a held plant analyzer (botany.md §7), on a tray, seeds, produce or a graft.</summary>
    public sealed class PlantScanInteraction : IUseInteraction, IIntentRestrictedInteraction
    {
        private readonly PlantAnalyzerInterfaceController _analyzer;

        public PlantScanInteraction(PlantAnalyzerInterfaceController analyzer) => _analyzer = analyzer;

        public IntentType AllowedIntent => IntentType.Help;

        /// <summary>As the gas analyzer's: with it in hand a click means reading.</summary>
        public int Priority => 62;

        public string GetName(InteractionEvent interactionEvent) => "Analyze plant";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Examine;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _analyzer != null && PlantAnalyzerSubject.Of(interactionEvent?.Target) != null
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent))
            {
                _analyzer.ServerScan(interactionEvent, PlantAnalyzerSubject.Of(interactionEvent.Target));
            }

            return false;
        }
    }
}
