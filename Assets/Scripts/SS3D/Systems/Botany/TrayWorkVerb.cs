using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// Work on what grows in a tray, which takes a moment (botany.md §3): it stops when the one doing it steps away, is hurt or
    /// puts the tool down. Says a line when it is done.
    /// </summary>
    internal abstract class TrayWorkVerb : DelayedInteraction, IInteraction, INarratedInteraction
    {
        private string _line;
        private bool _private;

        protected TrayWorkVerb(PlantTray tray, float seconds)
        {
            Tray = tray;
            Delay = seconds;
            CheckInterval = 0.1f;
        }

        public virtual int Priority => 40;

        public override InteractionClip Clip => InteractionClip.Reach;

        protected PlantTray Tray { get; }

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            Tray != null && Applies(interactionEvent) && InteractionExtensions.RangeCheck(interactionEvent);

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = _line == null ? default
                : _private ? BotanyLines.ToActor(interactionEvent, _line, Tray.NetworkObject)
                : BotanyLines.ToAll(interactionEvent, _line, Tray.NetworkObject);
            return _line != null;
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Do(interactionEvent);
            InteractionNarration.TryRaise(this, interactionEvent);
        }

        protected abstract bool Applies(InteractionEvent interactionEvent);

        protected abstract void Do(InteractionEvent interactionEvent);

        protected void Say(string line, bool onlyToActor = false)
        {
            _line = line;
            _private = onlyToActor;
        }
    }
}
