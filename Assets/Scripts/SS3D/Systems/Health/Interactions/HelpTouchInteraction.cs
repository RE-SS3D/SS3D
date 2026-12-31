using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Health.Interactions
{
    /// <summary>
    /// Help-intent, empty-handed, on another person: a hug, a pat on the head or a shake (<see cref="HelpTouchRules"/>).
    /// A shake shortens a knockdown and wakes a body that has nearly slept off what it took. It comes after
    /// <see cref="CprInteraction"/> and <see cref="HelpUpInteraction"/>, so a plain click does what the body needs first. One
    /// of these each: which one is offered depends on the body and on where it was clicked.
    /// </summary>
    public sealed class HelpTouchInteraction : IInteraction, IIntentRestrictedInteraction, INarratedInteraction
    {
        /// <summary>How high above the feet a hug goes when the body's chest can't be found, metres.</summary>
        private const float ChestHeight = 1.1f;

        private readonly HelpTouch _touch;

        /// <summary>Server: the line the last start earned; null when it did nothing.</summary>
        private string _line;

        public HelpTouchInteraction(HelpTouch touch)
        {
            _touch = touch;
        }

        public int Priority => -1;

        public IntentType AllowedIntent => IntentType.Help;

        /// <summary>A shake is the open-handed reach to the spot touched, the floor bend for someone lying there.</summary>
        public InteractionClip Clip => _touch switch
        {
            HelpTouch.Hug => InteractionClip.Hug,
            HelpTouch.PatHead => InteractionClip.PatHead,
            _ => InteractionClip.PickUp,
        };

        public string GetName(InteractionEvent interactionEvent) => HelpTouchRules.NameOf(_touch);

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source is not Hand hand || !hand.IsEmpty()
                || (hand.TryGetComponent(out MeleeRecoveryTracker recovery) && recovery.IsBusy))
            {
                return false;
            }

            HumanHealthController health = MedicalInteractionUtility.ResolveHealth(interactionEvent);
            HumanHealthController helper = hand.GetComponentInParent<HumanHealthController>();
            return health != null && helper != null && helper != health
                && Resolve(interactionEvent, health) == _touch && HelpTouchRules.IsPossible(_touch, IsLying(helper), IsGettingUp(health))
                && InteractionExtensions.RangeCheck(interactionEvent);
        }

        /// <summary>Where it goes: their chest for a hug and their head for a pat, wherever the click was, else the spot clicked.</summary>
        public Vector3 TouchPoint(InteractionEvent interactionEvent)
        {
            HumanHealthController health = MedicalInteractionUtility.ResolveHealth(interactionEvent);
            if (health == null || (_touch == HelpTouch.Shake && interactionEvent.HasPoint))
            {
                return interactionEvent.Point;
            }

            HumanoidRigReferences rig = health.GetComponentInParent<HumanoidRigReferences>();
            Transform part = rig == null ? null : _touch == HelpTouch.PatHead ? rig.Head : rig.Chest;
            return part != null ? part.position : health.transform.position + (Vector3.up * ChestHeight);
        }

        /// <summary>
        /// Owner: a Help click with an empty hand along <paramref name="ray"/>, near enough to the head of someone standing
        /// (<see cref="HelpTouchRules.HeadClickRadius"/>), goes to the head. Its own collider is small, and just past its edge a
        /// click landed on the body behind it.
        /// </summary>
        public static bool TryPointAtHead(IInteractionSource source, GameObject target, Ray ray, out Vector3 point)
        {
            point = default;
            HumanHealthController health = target.GetComponentInParent<HumanHealthController>();
            return health != null && source is Hand hand && hand.IsEmpty() && hand.GetComponentInParent<HumanHealthController>() != health
                && !IsLying(health) && ZoneTargetResolver.TryGetHeadCenter(health, out point)
                && HelpTouchRules.PointsAtHead(ray, point);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            if (PeerGuard.RefuseOnClient(this)) return false;
            HumanHealthController health = MedicalInteractionUtility.ResolveHealth(interactionEvent);
            if (health == null || interactionEvent.Source is not Hand hand)
            {
                return false;
            }

            _line = HelpTouchRules.LineFor(_touch);
            if (_touch == HelpTouch.Shake)
            {
                Shake(health);
            }

            Show(health, hand);
            HealthVocalAudio.PlayHelpUp(health.transform.position);

            // The hand's melee recovery, as a shove's: one cooldown for everything a bare hand does to someone.
            MeleeRecoveryTracker.On(hand).BeginSwingCycle(0f, HelpTouchRules.RecoverySeconds);
            CombatInteractionNetwork combat = hand.GetComponentInParent<CombatInteractionNetwork>();
            if (combat != null)
            {
                combat.ServerNotifyMeleeRecovery(hand, HelpTouchRules.RecoverySeconds);
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = new InteractionNarration(_line, HelpTouchRules.Everyone, InteractionNarration.ActorOf(interactionEvent),
                InteractionNarration.TargetOf(interactionEvent), null);
            return _line != null && narration.Actor != null;
        }

        private static void Shake(HumanHealthController health)
        {
            Ragdoll ragdoll = health.GetComponentInParent<Ragdoll>();
            if (ragdoll != null)
            {
                ragdoll.ServerShortenKnockdown(HelpTouchRules.ShakeSeconds);
            }

            // At once: with the time run out, a body playing dead or rolling a fire out could get up before it tops it up again.
            FallDownAction fall = health.GetComponentInParent<FallDownAction>();
            if (fall != null)
            {
                fall.ServerHoldDown();
            }

            FireRoll roll = health.GetComponentInParent<FireRoll>();
            if (roll != null)
            {
                roll.ServerHoldDown();
            }

            BodyReagents reagents = health.GetComponentInParent<BodyReagents>();
            if (reagents != null)
            {
                reagents.ServerShakeAwake();
            }
        }

        /// <summary>The body touched shows it to everyone: a ragdoll is pushed about, one on its feet or crawling plays it.</summary>
        private void Show(HumanHealthController health, Hand hand)
        {
            Vector3 from = hand.GetComponentInParent<HumanHealthController>().transform.position;
            Ragdoll ragdoll = health.GetComponentInParent<Ragdoll>();
            if (_touch == HelpTouch.Shake && ragdoll != null && ragdoll.IsKnockedDown)
            {
                RagdollJostle.Begin(ragdoll, from);
                return;
            }

            HumanoidBodyStateMachine body = health.GetComponentInParent<HumanoidBodyStateMachine>();
            if (body != null)
            {
                body.ServerTouch(TouchCode.Encode(_touch, hand.Side == HandSide.Left), from);
            }
        }

        private static bool IsLying(HumanHealthController health)
        {
            Ragdoll ragdoll = health.GetComponentInParent<Ragdoll>();
            return ragdoll != null && ragdoll.Presentation != BodyPresentationState.Locomotion;
        }

        private static bool IsGettingUp(HumanHealthController health)
        {
            Ragdoll ragdoll = health.GetComponentInParent<Ragdoll>();
            return ragdoll != null && ragdoll.IsGettingUp;
        }

        // By height, not by the nearest collider: whoever is patted may have walked on by the time the server hears of it.
        private static HelpTouch Resolve(InteractionEvent interactionEvent, HumanHealthController health)
        {
            bool atHead = interactionEvent.HasPoint && ZoneTargetResolver.TryGetHeadCenter(health, out Vector3 head)
                && HelpTouchRules.IsAtHead(interactionEvent.Point, head);
            return HelpTouchRules.Choose(IsLying(health), atHead);
        }
    }
}
