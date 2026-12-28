using FishNet.Object;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// A held <see cref="Syringe"/> injects its amount into a body's blood (/tg/'s <c>syringes.dm</c> <c>interact_with_atom</c>):
    /// at once into yourself; into someone else after <see cref="OtherSeconds"/>, warned as it starts, and cancelled if either
    /// of you moves. No more goes in than the blood has room for. One is made per offer, since its delay depends on whose body.
    /// </summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public sealed class InjectInteraction : DelayedInteraction, IInteraction, INarratedInteraction
    {
        /// <summary>Seconds to inject someone else: /tg/'s <c>CHEM_INTERACT_DELAY(3 SECONDS)</c>.</summary>
        public const float OtherSeconds = 3f;

        public const string Trying = "action.inject_trying";
        public const string IntoYourself = "action.inject_self";
        public const string IntoOther = "action.inject_other";
        public const string BloodFull = "action.blood_full";

        /// <summary>The visibility levels (<c>ActionVisibility</c>): close, target-only.</summary>
        private const byte Close = 1;
        private const byte TargetOnly = 2;

        private string _line;
        private byte _level;
        private float _moved;
        private NetworkObject _syringe;
        private bool _toActor;
        private Transform _otherBody;
        private GroundedPoint _otherBodyStart;

        public InjectInteraction(float delaySeconds)
        {
            Delay = delaySeconds;
            CheckInterval = 0.25f;
        }

        public int Priority => 40;

        public override string GetName(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer syringe) ? PourSteps.InjectName(syringe.TransferAmountMl) : "Inject";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Transfer);

        /// <summary>The body the event's target belongs to, if it takes injections, and whether it's the one holding the syringe.</summary>
        public static bool TryGetBody(InteractionEvent interactionEvent, out IInjectable body, out bool self)
        {
            body = null;
            self = false;
            if (interactionEvent.Target is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return false;
            }

            body = provider.GameObject.GetComponentInParent<IInjectable>();
            self = body != null && ReferenceEquals(body, interactionEvent.Source.GetActorComponent<IInjectable>());
            return body != null;
        }

        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            return HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer syringe) && syringe.TryGetComponent(out Syringe _)
                   && HeldVessel.IsUsable(syringe) && syringe.CanGiveOut && syringe.HasLoose
                   && TryGetBody(interactionEvent, out _, out _)
                   && InteractionExtensions.RangeCheck(interactionEvent)
                   && !OtherBodyMoved();
        }

        /// <summary>A step by the one being injected stops it, as the injector's own step does (/tg/'s <c>do_after</c> on the target).</summary>
        protected override DelayedCancelReason ResolveCannotInteractReason(InteractionEvent interactionEvent) =>
            OtherBodyMoved() ? DelayedCancelReason.Moved : DelayedCancelReason.Interrupted;

        private bool OtherBodyMoved() =>
            HasStarted && _otherBody != null && !InteractionExtensions.CharacterMoveCheck(_otherBodyStart.World, _otherBody.position);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            _otherBody = null;
            if (TryGetBody(interactionEvent, out IInjectable body, out bool self) && !self && body is Component component)
            {
                _otherBody = component.transform;
                _otherBodyStart = new GroundedPoint(_otherBody.gameObject, _otherBody.position);
            }

            if (Delay > 0f)
            {
                Say(interactionEvent, Trying, TargetOnly, float.NaN);
            }

            return base.Start(interactionEvent, reference);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (!HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer syringe) || !TryGetBody(interactionEvent, out IInjectable body, out bool self))
            {
                return;
            }

            float moved = body.ServerInjectFrom(syringe, syringe.TransferAmountMl);
            if (moved <= SubstanceConstants.VolumeEpsilonMl)
            {
                Say(interactionEvent, BloodFull, TargetOnly, float.NaN, toActor: true);
            }
            else
            {
                HandPours.Raise(syringe);
                Say(interactionEvent, self ? IntoYourself : IntoOther, self ? TargetOnly : Close, moved, toActor: self);
            }

            InteractionNarration.TryRaise(this, interactionEvent);
            _line = null;
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_line == null)
            {
                return false;
            }

            narration = _toActor
                ? PourLines.ToActor(interactionEvent, _line, _syringe, _moved)
                : new InteractionNarration(_line, _level, InteractionNarration.ActorOf(interactionEvent),
                    InteractionNarration.TargetOf(interactionEvent), _syringe, _moved);
            return true;
        }

        /// <summary>Sets the line the runtime asks for next: about the victim, or to the actor alone.</summary>
        private void Say(InteractionEvent interactionEvent, string key, byte level, float amountMl, bool toActor = false)
        {
            _line = key;
            _level = level;
            _moved = amountMl;
            _toActor = toActor;
            _syringe = HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer syringe) ? syringe.NetworkObject : null;
        }
    }
}
