using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// Dips the unlit smoke in your hand in an open vessel (smoking.md §2b, /tg/ <c>cigarettes.dm</c>): it soaks up as much as it
    /// can hold, and that is smoked with the tobacco. The smoke offers it for a clicked vessel (<see cref="Smokable"/>).
    /// </summary>
    public sealed class DipSmokeInteraction : IInteraction, INarratedInteraction
    {
        private readonly Smokable _smoke;
        private readonly SubstanceContainer _vessel;
        private float _soaked;

        public DipSmokeInteraction(Smokable smoke, SubstanceContainer vessel)
        {
            _smoke = smoke;
            _vessel = vessel;
        }

        public int Priority => 40;

        public string GetName(InteractionEvent interactionEvent) => "Dip";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Transfer);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            !_smoke.IsLit && _smoke.SoakRoomMl > SubstanceConstants.VolumeEpsilonMl
            && HeldItems.GetHeldItem(interactionEvent) == _smoke.Item
            && HeldVessel.IsUsable(_vessel) && _vessel.CanGiveOut && _vessel.HasLoose
            && !HeldVessel.IsOnAnotherBody(interactionEvent, _vessel) && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _soaked = _smoke.ServerSoak(_vessel);
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = PourLines.ToActor(interactionEvent, SmokingLines.Dipped, _vessel.NetworkObject, _soaked);
            return _soaked > SubstanceConstants.VolumeEpsilonMl;
        }
    }
}
