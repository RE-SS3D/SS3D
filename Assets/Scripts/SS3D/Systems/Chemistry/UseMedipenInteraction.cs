using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// Presses the held <see cref="Medipen"/> to a body: the whole dose into its blood with no wait, whoever it is (/tg/
    /// <c>hypospray.dm</c> <c>inject</c>). The needle goes to the spot clicked on someone else, and into your own thigh.
    /// </summary>
    public sealed class UseMedipenInteraction : IInteraction, INarratedInteraction, IHeldOutInteraction
    {
        private const byte Close = 1;

        private InteractionNarration? _line;

        /// <param name="on">The spot clicked on someone else, or null for yourself.</param>
        public UseMedipenInteraction(Vector3? on)
        {
            HoldOutPoint = on;
        }

        public int Priority => 40;

        public Vector3? HoldOutPoint { get; }

        public InteractionClip Clip => HoldOutPoint.HasValue ? InteractionClip.Jab : InteractionClip.IntoThigh;

        public string GetName(InteractionEvent interactionEvent) => "Inject";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Transfer);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetHeld(interactionEvent, out Medipen pen) && !pen.Dose.IsEmpty && TryGetBody(interactionEvent, out _, out _)
            && (interactionEvent.TryGetHeldTarget(out Medipen _) || InteractionExtensions.RangeCheck(interactionEvent));

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            if (!HeldVessel.TryGetHeld(interactionEvent, out Medipen pen) || !TryGetBody(interactionEvent, out IInjectable body, out bool self))
            {
                return false;
            }

            if (!pen.ServerInject(body))
            {
                _line = PourLines.ToActor(interactionEvent, pen.Dose.HasLoose ? InjectInteraction.BloodFull : PourLines.IsFrozen, pen.Dose.NetworkObject);
                return false;
            }

            HandPours.Raise(pen.Dose);
            _line = new InteractionNarration(self ? MedipenLines.IntoYourself : MedipenLines.IntoOther, Close, InteractionNarration.ActorOf(interactionEvent),
                self ? null : InteractionNarration.TargetOf(interactionEvent), pen.Dose.NetworkObject);
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = _line ?? default;
            return _line.HasValue;
        }

        /// <summary>The body targeted, or the holder's own when the target is the pen in their hand.</summary>
        private static bool TryGetBody(InteractionEvent interactionEvent, out IInjectable body, out bool self)
        {
            if (!interactionEvent.TryGetHeldTarget(out Medipen _))
            {
                return InjectInteraction.TryGetBody(interactionEvent, out body, out self);
            }

            body = interactionEvent.Source.GetActorComponent<IInjectable>();
            self = body != null;
            return self;
        }
    }
}
