using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// Help intent with a switched-on stun baton in hand: a click on someone in reach stuns them without hurting them, as
    /// /tg/'s baton does on a left click out of combat mode (force 0: only the stun's sound, its stamina drain and its
    /// knockdown). It spends the same charge and starts the same cooldown as a Harm swing's stun
    /// (<see cref="StunBaton.ServerOnLivingConnect"/>); while the baton is still charging it only says so (/tg/
    /// <c>wait_desc</c>). It is instant, as /tg/'s click is: no windup, and the body shows it with a light swing, a tap of the
    /// baton (<see cref="HumanoidBodyStateMachine.ServerPlayLightSwing"/>).
    /// It doesn't ask whether the target is alive (the owner, 2026-12-25): the dead take the hit and its arcs, but don't spasm.
    /// </summary>
    public sealed class BatonStunInteraction : IInteraction, IIntentRestrictedInteraction
    {
        /// <summary>Above Search (20), so a Help click on someone with a live baton stuns them.</summary>
        public const int StunPriority = 30;

        private readonly StunBaton _baton;

        public BatonStunInteraction(StunBaton baton) => _baton = baton;

        public IntentType AllowedIntent => IntentType.Help;

        public int Priority => StunPriority;

        public string GetName(InteractionEvent interactionEvent) => "Stun";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand hand = ActingHand(interactionEvent);
            return hand != null && TryResolveVictim(interactionEvent, hand, out _, out _) && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Hand hand = ActingHand(interactionEvent);
            if (hand == null || !TryResolveVictim(interactionEvent, hand, out HumanHealthController human, out ICreatureHealth creature))
            {
                return false;
            }

            Entity attacker = hand.GetComponentInParent<Entity>();
            if (_baton.IsRecharging)
            {
                WarnCharging(attacker);
                return false;
            }

            HumanoidBodyStateMachine body = hand.GetComponentInParent<HumanoidBodyStateMachine>();
            if (body != null)
            {
                body.ServerPlayLightSwing();
            }

            GameObject victim = human != null ? human.gameObject : creature.Root.gameObject;
            MeleeWeaponProfile stun = _baton.ServerOnLivingConnect(StunBatonRules.StunOnly(BaseProfile()),
                attacker != null ? attacker.gameObject : hand.gameObject, victim);
            if (stun.KnockdownSeconds <= 0f)
            {
                return false;
            }

            if (human != null)
            {
                human.ServerNoteHitFrom(hand.transform.position);
                MeleeHitInteraction.ServerApplyLivingHit(stun, human, BodyZone.Chest);
            }
            else if (!MeleeHitInteraction.ServerApplyCreatureHit(stun, creature, hand.transform.position))
            {
                // A corpse takes nothing, but the baton still cracks.
                MeleeAudio.ServerPlayHit(stun, creature.Root.position);
            }

            return false;
        }

        /// <summary>The hand holding the switched-on baton, if it can act now.</summary>
        private Hand ActingHand(InteractionEvent interactionEvent)
        {
            if (_baton == null || !_baton.IsOn)
            {
                return null;
            }

            Hand hand = HeldItems.GetActingHand(interactionEvent);
            return hand != null && hand.CanActNow() && MeleeHitInteraction.MayStrike(hand) && hand.ItemInHand == _baton.Item ? hand : null;
        }

        /// <summary>The baton's own melee profile, whose stamina drain and knockdown the stun lands.</summary>
        private MeleeWeaponProfile BaseProfile() =>
            _baton.TryGetComponent(out MeleeWeaponItemExtension melee) ? melee.Profile : MeleeWeaponProfile.StunBaton;

        /// <summary>A body that isn't the actor's own, alive or dead: a person or a creature.</summary>
        internal static bool TryResolveVictim(InteractionEvent interactionEvent, Hand hand, out HumanHealthController human,
            out ICreatureHealth creature)
        {
            human = null;
            creature = null;
            if (interactionEvent?.Target is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return false;
            }

            GameObject target = provider.GameObject;
            Entity entity = target.GetComponentInParent<Entity>();
            if (entity != null && entity == hand.GetComponentInParent<Entity>())
            {
                return false;
            }

            human = entity != null ? entity.GetComponentInChildren<HumanHealthController>() : null;
            if (human != null)
            {
                return true;
            }

            creature = target.GetComponentInParent<ICreatureHealth>();
            return creature != null;
        }

        private void WarnCharging(Entity attacker)
        {
            if (attacker != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(ActionMessageKeys.BatonCharging, attacker.NetworkObject, null, _baton.NetworkObject);
            }
        }
    }
}
