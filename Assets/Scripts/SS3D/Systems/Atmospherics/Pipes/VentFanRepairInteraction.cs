using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Engineering;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// A screwdriver puts a vent's worn or broken fan right (/tg/ <c>vent_pump/screwdriver_act</c>): ten seconds for a broken
    /// one, less for less wear.
    /// </summary>
    internal sealed class VentFanRepairInteraction : DelayedInteraction, IInteraction, IToolInteraction
    {
        private readonly VentController _vent;

        public VentFanRepairInteraction(VentController vent)
        {
            _vent = vent;
            Delay = VentController.RepairSeconds(vent.FanWearPercent);
            CheckInterval = 0.1f;
        }

        public int Priority => 45;

        public override string GetName(InteractionEvent interactionEvent) => "Repair fan";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Wrench;

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _vent != null
            && _vent.FanWearPercent > 0
            && MaintenancePanel.IsHolding(interactionEvent, Items.ScrewdriverBlue)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            ConstructionToolAudio.ServerPlayScrewdriver(_vent.transform.position);
            return base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) =>
            _vent.ServerRepairFan();
    }
}
