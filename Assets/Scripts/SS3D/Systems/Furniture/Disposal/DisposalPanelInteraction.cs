using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Engineering;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>A screwdriver takes out or puts back the screws around a unit's power connection (/tg/).</summary>
    internal sealed class DisposalPanelInteraction : IInteraction
    {
        private readonly DisposalUnit _unit;

        public DisposalPanelInteraction(DisposalUnit unit) => _unit = unit;

        public int Priority => 45;

        public string GetName(InteractionEvent interactionEvent) => _unit.PanelOpen ? "Screw panel shut" : "Unscrew panel";

        public string GetGenericName() => "DisposalPanel";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Wrench;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _unit != null
            && MaintenancePanel.IsHolding(interactionEvent, Items.ScrewdriverBlue)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent))
            {
                // A unit that can't be opened says so, rather than taking the screwdriver in.
                if (_unit.CanOpenUp)
                {
                    ConstructionToolAudio.ServerPlayScrewdriver(_unit.transform.position);
                }

                _unit.ServerTogglePanel(DisposalActor.Of(interactionEvent));
            }

            return false;
        }
    }
}
