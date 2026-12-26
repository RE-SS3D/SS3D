using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Inventory.Restraints
{
    /// <summary>
    /// An empty hand takes the cuffs off someone else, and keeps them. As long as any other worn thing takes to strip in /tg/
    /// (<c>strip_delay = 4 SECONDS</c>). From the menu only: a click on a prisoner searches them, and must not free them.
    /// </summary>
    public sealed class UncuffInteraction : RestraintInteraction, IMenuOnlyInteraction
    {
        public const float Seconds = 4f;

        public const string Trying = "action.uncuff_trying";
        public const string Done = "action.uncuff_done";

        private readonly BodyRestraint _body;

        public UncuffInteraction(BodyRestraint body)
            : base(Seconds) => _body = body;

        public override string GetName(InteractionEvent interactionEvent) => "Remove handcuffs";

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _body != null && _body.IsCuffed && interactionEvent.Source is Hand hand && hand.IsEmpty() && !IsOwn(interactionEvent, _body)
            && InteractionExtensions.RangeCheck(interactionEvent)
            && !OtherMoved();

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Say(Trying);
            return base.Start(interactionEvent, reference);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _body.ServerRelease(interactionEvent.Source as Hand);
            SayNow(interactionEvent, Done);
        }
    }
}
