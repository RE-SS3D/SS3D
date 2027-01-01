using FishNet.Object;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Furniture.LockerHiding
{
    /// <summary>
    /// Somebody in a locked or wrapped locker forces it open from inside (/tg/ <c>container_resist_act</c>): the resist key, or
    /// their own body's menu. The locker shakes and bangs meanwhile. Being hurt or dragged about doesn't stop it, passing out does.
    /// </summary>
    public sealed class LockerBreakOutInteraction : DelayedInteraction, IBreakOutInteraction, IHandsFreeInteraction, IAnyIntentInteraction, IMenuOnlyInteraction
    {
        private readonly LockerOccupants _people;
        private readonly NetworkObject _body;
        private readonly LockerBar _bar;

        public LockerBreakOutInteraction(LockerOccupants people, NetworkObject body)
        {
            _people = people;
            _body = body;
            _bar = people.Bar;
            Delay = people.BreakOutSeconds;
            CheckInterval = 0.1f;
        }

        public override bool CancelOnDamage => false;

        /// <summary>The locker may be dragged with them in it.</summary>
        protected override bool CancelOnMove => false;

        public override string GetName(InteractionEvent interactionEvent) => "Force the door";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Resist);

        /// <summary>Only for as long as what it began on still bars the door: unlocked from outside, it opens with a push.</summary>
        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _people != null && _people.Bar == _bar && InteractionActor.Of(interactionEvent) == _body && _people.MayForce(_body, HasStarted);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // Two asked for in one frame both pass the check above.
            if (!_people.MayForce(_body, false))
            {
                return false;
            }

            _people.ServerBeginForcing(_body);
            return base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // The locker may be gone.
            if (_people != null)
            {
                _people.ServerStopForcing(_body);
            }
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) => _people.ServerForceOpen(_body);
    }
}
