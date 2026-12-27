using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// Dips the unlit smoke in your hand in an open vessel (smoking.md §2b, /tg/ <c>cigarettes.dm</c>) or in what lies wet on the
    /// floor: it soaks up as much as it can hold, and that is smoked with the tobacco. The clicked vessel offers it
    /// (<see cref="IDippable"/>), and the smoke does for a puddle.
    /// </summary>
    public sealed class DipSmokeInteraction : IInteraction, INarratedInteraction
    {
        // Less than this on a tile is a smear.
        private const float LeastLitres = 0.002f;

        private readonly Smokable _smoke;
        private readonly SubstanceContainer _vessel;
        private float _soaked;

        /// <param name="smoke">What is dipped.</param>
        /// <param name="vessel">What it is dipped in; null for the floor.</param>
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
            && (_vessel != null ? IsOpenVessel(interactionEvent) : IsPuddle(interactionEvent));

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _soaked = _vessel != null ? _smoke.ServerSoak(_vessel) : _smoke.ServerSoak(interactionEvent.Point);
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = _vessel != null
                ? PourLines.ToActor(interactionEvent, SmokingLines.Dipped, _vessel.NetworkObject, _soaked)
                : PourLines.ToActor(interactionEvent, SmokingLines.DippedInPuddle, null, _soaked);
            return _soaked > SubstanceConstants.VolumeEpsilonMl;
        }

        private bool IsOpenVessel(InteractionEvent interactionEvent) =>
            _vessel != _smoke.Contents && HeldVessel.IsUsable(_vessel) && _vessel.CanGiveOut && _vessel.HasLoose
            && !HeldVessel.IsOnAnotherBody(interactionEvent, _vessel) && InteractionExtensions.RangeCheck(interactionEvent);

        private static bool IsPuddle(InteractionEvent interactionEvent) =>
            interactionEvent.HasPoint && InteractionExtensions.RangeCheck(interactionEvent, pointMustReach: true)
            && FloorLiquidGround.IsFloorAt(interactionEvent.Point, interactionEvent.Normal)
            && SubSystems.TryGet(out FloorLiquidSubSystem liquids) && liquids.WetLitresAt(interactionEvent.Point) >= LeastLitres;
    }
}
