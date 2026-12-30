using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Climb onto furniture (catalog U45): in the right-click menu only, whatever the intent, and with hands full or cuffed. It
    /// takes a couple of seconds at the edge; walking off, being hurt or knocked down stops it.
    /// </summary>
    public sealed class ClimbInteraction : DelayedInteraction, IInteraction, IHandsFreeInteraction, IAnyIntentInteraction, IMenuOnlyInteraction
    {
        public const string GenericName = "Climb onto";

        private readonly Climbable _furniture;

        /// <summary>
        /// Who began it. The event finds its body through the item it was begun with, and finds nobody once that is dropped.
        /// </summary>
        private HumanoidBodyStateMachine _climber;

        public ClimbInteraction(Climbable furniture, float seconds)
        {
            _furniture = furniture;
            Delay = seconds;
        }

        /// <summary>Below everything a table is for.</summary>
        public int Priority => 5;

        public override string GetName(InteractionEvent interactionEvent) => GenericName;

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Climb);

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _furniture != null && _furniture.CanStart(InteractionActor.BodyOf(interactionEvent))
            && InteractionExtensions.RangeCheck(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // First to the edge, then the clock: a step away from there is what cancels it.
            _climber = InteractionActor.BodyOf(interactionEvent);
            return _furniture.ServerBegin(_climber) && base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
            ReleaseCancelHooks();
            if (_furniture != null)
            {
                _furniture.ServerCancel(_climber);
            }
        }

        protected override bool CanContinue(InteractionEvent interactionEvent) =>
            _furniture != null && _furniture.CanGoOn(InteractionActor.BodyOf(interactionEvent));

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) =>
            _furniture.ServerFinish(InteractionActor.BodyOf(interactionEvent));

        /// <summary>Where the server has the body: a host draws someone else's a moment behind the step to the edge.</summary>
        protected override Vector3 ResolveMoveCheckPosition(InteractionEvent interactionEvent)
        {
            HumanoidBodyStateMachine body = InteractionActor.BodyOf(interactionEvent);
            return body != null ? ClimbSpace.RootOf(body.gameObject) : base.ResolveMoveCheckPosition(interactionEvent);
        }
    }
}
