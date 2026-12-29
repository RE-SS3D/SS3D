using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Systems.Entities.Grabbing
{
    /// <summary>
    /// Someone held works their way out of it (/tg/ <c>resist_grab</c>): the resist key, or their own menu. It takes a set time
    /// (<see cref="GrabRules.ResistSeconds"/>, no roll) and stamina while it lasts. Being walked about or hurt doesn't stop it.
    /// </summary>
    public sealed class ResistGrabInteraction : GrabInteraction
    {
        private readonly bool _exhausted;
        private float _paidUntil;

        public ResistGrabInteraction(BodyDraggable body)
            : base(body, GrabRules.ResistSeconds(body.Grab.Stage, IsExhausted(body))) => _exhausted = IsExhausted(body);

        public override bool CancelOnDamage => false;

        /// <summary>The holder walks them about.</summary>
        protected override bool CancelOnMove => false;

        public override string GetName(InteractionEvent interactionEvent) => "Struggle free";

        public override Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Resist);

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            Body != null && IsActor(interactionEvent, Body.NetworkObject) && Body.Grab.CanResist
            && (HasStarted || !Body.Grab.IsStruggling);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // Two asked for in one frame both pass the check above. A second one, cancelled, would hide that the first goes on.
            if (Body.Grab.IsStruggling)
            {
                return false;
            }

            _paidUntil = Time.time;
            Body.Grab.ServerSetStruggling(true);
            Tell(GrabLines.Struggling, Body.NetworkObject, Body.DraggerObject);
            return base.Start(interactionEvent, reference);
        }

        public override bool Update(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (Body != null && Body.TryGetComponent(out StaminaController stamina))
            {
                stamina.ServerStrain(GrabRules.StruggleStaminaPerSecond * (Time.time - _paidUntil));
            }

            _paidUntil = Time.time;
            if (Body != null)
            {
                // The grip may have closed or eased since they began: the time they have put in counts against the one there is now.
                Delay = GrabRules.ResistSeconds(Body.Grab.Stage, _exhausted);
            }

            return base.Update(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (Body != null)
            {
                Body.Grab.ServerSetStruggling(false);
            }
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Tell(GrabLines.BrokeFree, Body.NetworkObject, Body.DraggerObject);
            Body.ServerBreakFree();
        }

        /// <summary>From the synced stamina, so the owner's ring and the server's clock agree.</summary>
        private static bool IsExhausted(BodyDraggable body) =>
            body.TryGetComponent(out StaminaController stamina) && GrabRules.IsExhausted(stamina.CurrentStamina);
    }
}
