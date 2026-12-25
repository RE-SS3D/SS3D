using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Restraints
{
    /// <summary>
    /// Held cuffs go on someone else's wrists after <see cref="Seconds"/> beside them (/tg/ <c>attempt_to_cuff</c>). Someone on
    /// their feet can step away; someone stunned or down can't.
    /// </summary>
    public sealed class CuffInteraction : RestraintInteraction
    {
        /// <summary>/tg/ <c>handcuff_time = 4 SECONDS</c>.</summary>
        public const float Seconds = 4f;

        public const string Trying = "action.cuff_trying";
        public const string Done = "action.cuff_done";

        public CuffInteraction()
            : base(Seconds)
        {
        }

        public override string GetName(InteractionEvent interactionEvent) => "Handcuff";

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            interactionEvent.Source is Item item && item != null && !item.Deleting && item.TryGetComponent(out Handcuffs _)
            && HeldItems.GetActingHand(interactionEvent) is { } hand && hand != null && hand.ItemInHand == item
            && Body(interactionEvent) is { } body && body != null && body.CanBeCuffed && !IsOwn(interactionEvent, body)
            && InteractionExtensions.RangeCheck(interactionEvent)
            && !OtherMoved();

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Body(interactionEvent).ServerPlayRatchet();
            Say(Trying);
            return base.Start(interactionEvent, reference);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Source is Item cuffs && Body(interactionEvent).ServerCuff())
            {
                SayNow(interactionEvent, Done);
                ItemLifecycle.ServerDelete(cuffs);
            }
        }
    }
}
