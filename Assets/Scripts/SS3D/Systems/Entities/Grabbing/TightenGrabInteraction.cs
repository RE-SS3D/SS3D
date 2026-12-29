using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Entities.Grabbing
{
    /// <summary>
    /// A second Ctrl + click on the person you drag: the grip closes a stage (<see cref="GrabRules.TryTighten"/>). The one held
    /// offers it to whoever drags them. A shove on the holder meanwhile stops it (<see cref="BodyGrab.ServerLoosenGripOf"/>).
    /// </summary>
    public sealed class TightenGrabInteraction : GrabInteraction
    {
        private readonly GrabStage _next;
        private int _looseningsAtStart;

        public TightenGrabInteraction(BodyDraggable body, GrabStage next)
            : base(body, GrabRules.SecondsTo(next)) => _next = next;

        /// <summary>Someone is caught hold of on the move; a choke takes standing still.</summary>
        protected override bool CancelOnMove => _next == GrabStage.Choke;

        public override string GetName(InteractionEvent interactionEvent) => _next == GrabStage.Choke ? "Choke" : "Hold";

        public override Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Grab);

        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            if (Body == null || !Body.Dragged || !IsActor(interactionEvent, Body.DraggerObject)
                || (HasStarted && Body.Grab.Loosenings != _looseningsAtStart))
            {
                return false;
            }

            Vector3 apart = Body.BodyPosition - Body.DraggerObject.transform.position;
            apart.y = 0f;
            return apart.sqrMagnitude <= GrabRules.TightenReach * GrabRules.TightenReach
                && Body.Grab.MayTighten(Body.DraggerObject, out GrabStage next) && next == _next;
        }

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _looseningsAtStart = Body.Grab.Loosenings;
            if (_next == GrabStage.Choke)
            {
                // Three seconds of warning, for them and for whoever could shove the holder off.
                Tell(GrabLines.Tightening, Body.DraggerObject, Body.NetworkObject);
            }

            return base.Start(interactionEvent, reference);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Body.Grab.ServerTighten(_next);
            Tell(_next == GrabStage.Choke ? GrabLines.Choked : GrabLines.Held, Body.DraggerObject, Body.NetworkObject);
        }
    }
}
