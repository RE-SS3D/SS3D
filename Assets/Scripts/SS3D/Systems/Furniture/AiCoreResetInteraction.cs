using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Anyone at the AI's core can give it back its standard laws, without a tool (ai-cyborgs.md §4). It is offered whatever its laws are, so
    /// that the menu gives nothing away.
    /// </summary>
    public sealed class AiCoreResetInteraction : DelayedInteraction, INarratedInteraction
    {
        /// <summary>Long enough for the AI to call for help, or to beg.</summary>
        public const float Seconds = 15f;

        private readonly AiCore _core;

        public AiCoreResetInteraction(AiCore core)
        {
            _core = core;
            Delay = Seconds;
            CheckInterval = 0.2f;
        }

        public override string GetName(InteractionEvent interactionEvent) => "Reset its laws";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Configure;

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _core != null && _core.IsInhabited && InteractionExtensions.RangeCheck(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _core.Resident?.NoticeReset();
            return base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = new InteractionNarration(ActionMessageKeys.AiCoreReset, (byte)ActionVisibility.Public,
                InteractionNarration.ActorOf(interactionEvent), InteractionNarration.TargetOf(interactionEvent), null);
            return narration.Actor != null;
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _core.Resident?.ResetLaws();
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                messages.Narrate(ActionMessageKeys.AiCoreResetDone, null, _core.NetworkObject, null, ActionVisibility.Public);
        }
    }
}
