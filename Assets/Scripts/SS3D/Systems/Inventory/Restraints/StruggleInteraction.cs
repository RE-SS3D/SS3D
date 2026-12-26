using SS3D.Interactions;
using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Inventory.Restraints
{
    /// <summary>
    /// A cuffed body works its own cuffs off (/tg/ <c>cuff_resist</c>): it has to stand still for <see cref="Seconds"/>, and
    /// everyone near is told and sees it. Being hurt doesn't stop it, being moved does.
    /// </summary>
    public sealed class StruggleInteraction : RestraintInteraction, IHandsFreeInteraction, IMenuOnlyInteraction
    {
        /// <summary>/tg/ <c>breakouttime = 1 MINUTES</c>.</summary>
        public const float Seconds = 60f;

        public const string Trying = "action.cuff_resist";
        public const string Done = "action.cuff_escape";

        private readonly BodyRestraint _body;

        public StruggleInteraction(BodyRestraint body)
            : base(Seconds) => _body = body;

        public override bool CancelOnDamage => false;

        public override string GetName(InteractionEvent interactionEvent) => "Struggle free";

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _body != null && _body.CanStruggle && IsOwn(interactionEvent, _body)
            && (HasStarted || !_body.IsStruggling);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // Two asked for in one frame both pass the check above. A second one, cancelled, would hide that the first goes on.
            if (_body.IsStruggling)
            {
                return false;
            }

            _body.ServerSetStruggling(true);
            Say(Trying);
            return base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) =>
            _body.ServerSetStruggling(false);

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _body.ServerRelease();
            SayNow(interactionEvent, Done);
        }
    }
}
