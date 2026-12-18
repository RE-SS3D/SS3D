using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Liquids;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Mops the floor tile someone clicked, dirty or not, after a moment's work (cleaning.md §3). What a click with a mop on the
    /// floor does, over Drop, even with a dry mop: that says so rather than dropping it. One mid-round click would otherwise
    /// put the mop down on the tile it was meant to clean.
    /// </summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public sealed class MopFloorInteraction : DelayedInteraction, IInteraction, IToolInteraction
    {
        private readonly Mop _mop;

        public MopFloorInteraction(Mop mop)
        {
            _mop = mop;
            Delay = mop.Seconds;
            CheckInterval = 0.1f;
        }

        public int Priority => 20;

        public override string GetName(InteractionEvent interactionEvent) => "Mop";

        public override string GetGenericName() => "MopFloor";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Clean;

        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            return interactionEvent.HasPoint && _mop != null
                   && interactionEvent.Source.GetRootSource() is Hand
                   && InteractionExtensions.RangeCheck(interactionEvent, pointMustReach: true)
                   && FloorLiquidGround.IsFloorAt(interactionEvent.Point, interactionEvent.Normal);
        }

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (!TryGetBody(interactionEvent, out NetworkObject body, out Hand hand))
            {
                return false;
            }

            if (_mop.IsDry)
            {
                if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Narrate(ActionMessageKeys.MopIsDry, null, body, null, ActionVisibility.TargetOnly);
                }

                return false;
            }

            _mop.ServerBeginStroke(body, hand.Side == HandSide.Left, interactionEvent.Point);
            return base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (_mop != null && TryGetBody(interactionEvent, out NetworkObject body, out _))
            {
                _mop.ServerEndStroke(body);
            }
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (_mop.IsDry || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return;
            }

            Vector3 point = interactionEvent.Point;
            FloorLitter.ServerClear(point);
            Vector3 along = point - ResolveMoveCheckPosition(interactionEvent);
            float yaw = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
            liquids.ServerMop(point, yaw, _mop.Container, _mop.TileMl);
        }

        /// <summary>The body's feet: the stroke moves the hand.</summary>
        protected override Vector3 ResolveMoveCheckPosition(InteractionEvent interactionEvent) =>
            TryGetBody(interactionEvent, out NetworkObject body, out _) ? body.transform.position : base.ResolveMoveCheckPosition(interactionEvent);

        private static bool TryGetBody(InteractionEvent interactionEvent, out NetworkObject body, out Hand hand)
        {
            hand = interactionEvent.Source.GetRootSource() as Hand;
            Entity entity = hand != null ? hand.GetComponentInParent<Entity>() : null;
            body = entity != null ? entity.NetworkObject : null;
            return body != null;
        }
    }
}
