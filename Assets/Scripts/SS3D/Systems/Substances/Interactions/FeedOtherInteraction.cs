using FishNet.Object;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Gives someone else a bite or a gulp of what you hold (hunger.md §3, chemistry §9; /tg/ <c>edible.dm</c>, <c>_cup.dm</c>):
    /// it takes <see cref="Seconds"/>, at their mouth all the while, everyone near is told as it starts, and it stops if either of
    /// you moves or it leaves the hand in use. The unconscious can be fed, the dead can't. In Harm the click is a hit, as in /tg/'s combat mode.
    /// </summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public abstract class FeedOtherInteraction : DelayedInteraction, IInteraction, IIntentRestrictedInteraction, INarratedInteraction, IHeldOutInteraction
    {
        /// <summary>/tg/'s <c>EAT_TIME_FORCE_FEED</c>, and its cup's <c>do_after(user, 3 SECONDS)</c>.</summary>
        public const float Seconds = 3f;

        private const byte Public = 0;

        private InteractionNarration? _line;
        private Transform _otherBody;
        private GroundedPoint _otherBodyStart;
        private HumanoidRigReferences _fed;
        private NetworkObject _fedBody;
        private IFeedingSource _hand;

        protected FeedOtherInteraction()
        {
            Delay = Seconds;
            CheckInterval = 0.25f;
        }

        /// <summary>After anything medical.</summary>
        public int Priority => 20;

        public IntentType AllowedIntent => IntentType.Help;

        /// <summary>Their mouth, wherever on them the click was.</summary>
        public Vector3? HoldOutPoint => _fed != null ? Mouth.Of(_fed) : null;

        public override InteractionClip Clip => InteractionClip.ToMouth;

        /// <summary>The line everyone reads as it starts.</summary>
        protected abstract string TryingLine { get; }

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Eat);

        /// <summary>Whether it can be given to whoever <paramref name="onTarget"/> is on, whom it is for from then on.</summary>
        public bool IsFor(InteractionEvent onTarget)
        {
            if (!CanInteract(onTarget) || !TryGetOther(onTarget, out IIngestor body))
            {
                return false;
            }

            _fed = body is Component other ? other.GetComponent<HumanoidRigReferences>() : null;
            return true;
        }

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            TryGetFood(interactionEvent, out Component food) && interactionEvent.Source.GetHeldObject() == food.gameObject
            && TryGetOther(interactionEvent, out IIngestor body) && body.CanSwallow
            && InteractionExtensions.RangeCheck(interactionEvent) && !OtherBodyMoved();

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            if (TryGetFood(interactionEvent, out Component food) && TryGetOther(interactionEvent, out IIngestor body) && body is Component other)
            {
                _otherBody = other.transform;
                _otherBodyStart = new GroundedPoint(_otherBody.gameObject, _otherBody.position);
                _fedBody = other.GetComponent<NetworkObject>();
                _line = Line(interactionEvent, TryingLine, food);
                _hand = interactionEvent.Source.GetRootSource() as IFeedingSource;
                HoldTo(_fedBody);
            }

            return base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => HoldTo(null);

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = _line ?? default;
            return _line.HasValue;
        }

        /// <summary>What the hand holds, when it can be given now.</summary>
        protected abstract bool TryGetFood(InteractionEvent interactionEvent, out Component food);

        /// <summary>Server: gives it, and returns the line that says how it went (null for none).</summary>
        protected abstract InteractionNarration? ServerFeed(InteractionEvent interactionEvent, Component food, IIngestor body);

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            HoldTo(null);
            if (!TryGetFood(interactionEvent, out Component food) || !TryGetOther(interactionEvent, out IIngestor body) || !body.CanSwallow)
            {
                return;
            }

            _line = ServerFeed(interactionEvent, food, body);
            InteractionNarration.TryRaise(this, interactionEvent);
            _line = null;
        }

        protected override DelayedCancelReason ResolveCannotInteractReason(InteractionEvent interactionEvent) =>
            OtherBodyMoved() ? DelayedCancelReason.Moved : DelayedCancelReason.Interrupted;

        /// <summary>A line about who is fed, not about what the click hit: that may be something they wear.</summary>
        protected InteractionNarration Line(InteractionEvent interactionEvent, string key, Component food) =>
            new(key, Public, InteractionNarration.ActorOf(interactionEvent), _fedBody,
                food != null ? food.GetComponent<NetworkObject>() : null);

        /// <summary>The body clicked, when it is somebody else's; what they hold is not them.</summary>
        private static bool TryGetOther(InteractionEvent interactionEvent, out IIngestor body)
        {
            body = interactionEvent.Target is IGameObjectProvider provider && provider.GameObject != null
                && provider.GameObject.GetComponentInParent<SubstanceContainer>() == null
                ? provider.GameObject.GetComponentInParent<IIngestor>()
                : null;
            return body != null && !ReferenceEquals(body, interactionEvent.Source.GetActorComponent<IIngestor>());
        }

        /// <summary>Server: the hand stays at the mouth of <paramref name="body"/>, or for null comes back.</summary>
        private void HoldTo(NetworkObject body) => _hand?.ServerFeed(body);

        private bool OtherBodyMoved() =>
            HasStarted && _otherBody != null && !InteractionExtensions.CharacterMoveCheck(_otherBodyStart.World, _otherBody.position);
    }
}
