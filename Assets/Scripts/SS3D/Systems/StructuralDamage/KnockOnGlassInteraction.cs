using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Help, with an empty hand on a window: a knock everyone near hears, on both sides of it (/tg/ <c>window.dm</c>
    /// <c>attack_hand</c>). In Harm the same click is a punch, which does break glass.
    /// </summary>
    public sealed class KnockOnGlassInteraction : IUseInteraction, IIntentRestrictedInteraction, INarratedInteraction, IHeldOutInteraction
    {
        /// <summary>/tg/'s click cooldown, <c>CLICK_CD_MELEE</c>, so nobody drums.</summary>
        private const float RecoverySeconds = 0.8f;

        private const float Volume = 0.7f;

        public KnockOnGlassInteraction(Vector3? on)
        {
            HoldOutPoint = on;
        }

        public int Priority => 1;

        public IntentType AllowedIntent => IntentType.Help;

        /// <summary>The short tap of a card on a lock, with the knuckles.</summary>
        public InteractionClip Clip => InteractionClip.LockerTap;

        public Vector3? HoldOutPoint { get; }

        public string GetName(InteractionEvent interactionEvent) => "Knock";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

        /// <summary>The sound plays at the spot clicked, which a client sends, so the hand must reach the spot itself.</summary>
        public bool CanInteract(InteractionEvent interactionEvent) =>
            interactionEvent?.Source is Hand hand && hand.IsEmpty() && InteractionExtensions.RangeCheck(interactionEvent, pointMustReach: true)
            && !(hand.TryGetComponent(out MeleeRecoveryTracker recovery) && recovery.IsBusy);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Source is not Hand hand)
            {
                return false;
            }

            Vector3 at = HoldOutPoint ?? hand.InteractionOrigin;
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, FireSafetyAudioTrackIds.Knock, at, null, false, Volume, SoundPitch.Vary());
            }

            MeleeRecoveryTracker.On(hand).BeginSwingCycle(0f, RecoverySeconds);
            CombatInteractionNetwork combat = hand.GetComponentInParent<CombatInteractionNetwork>();
            if (combat != null)
            {
                combat.ServerNotifyMeleeRecovery(hand, RecoverySeconds);
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = new InteractionNarration(ActionMessageKeys.Knock, (byte)ActionVisibility.Public,
                InteractionNarration.ActorOf(interactionEvent), InteractionNarration.TargetOf(interactionEvent), null);
            return narration.Actor != null;
        }
    }
}
