using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>A verb on a tray or a botany machine that happens at once and says a line.</summary>
    internal abstract class BotanyVerb : IInteraction, INarratedInteraction
    {
        private readonly NetworkBehaviour _on;

        private string _line;
        private bool _private;
        private float _ml;

        protected BotanyVerb(NetworkBehaviour on) => _on = on;

        public virtual int Priority => 40;

        public virtual InteractionId Id => InteractionId.Of(GetType());

        public abstract string GetName(InteractionEvent interactionEvent);

        public abstract Sprite GetIcon(InteractionEvent interactionEvent);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _on != null && Applies(interactionEvent) && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            if (_on != null && Applies(interactionEvent))
            {
                Do(interactionEvent);
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = _line == null ? default
                : _private ? BotanyLines.ToActor(interactionEvent, _line, _on.NetworkObject, _ml)
                : BotanyLines.ToAll(interactionEvent, _line, _on.NetworkObject);
            return _line != null;
        }

        protected abstract bool Applies(InteractionEvent interactionEvent);

        protected abstract void Do(InteractionEvent interactionEvent);

        protected void Say(string line, bool onlyToActor = false, float ml = float.NaN)
        {
            _line = line;
            _private = onlyToActor;
            _ml = ml;
        }

        /// <summary>Where what it makes goes: at the feet of who did it.</summary>
        protected static Vector3 FeetOf(InteractionEvent interactionEvent, Component on)
        {
            NetworkObject actor = InteractionNarration.ActorOf(interactionEvent);
            return actor != null ? actor.transform.position : on.transform.position + on.transform.forward;
        }
    }
}
