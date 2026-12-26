using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Shoving
{
    /// <summary>
    /// The shove (<see cref="ShoveRules"/>): F, in Help or Harm (owner, 2026-12-12), runs this entry on what is under the cursor
    /// (<c>HumanoidCombatController</c>, through <c>InteractionController.TryRunViableEntryOf</c>), so it takes the
    /// click's Discover/RPC path and the server checks it again. Bodies, loose items and unbolted furniture offer it, each
    /// with its own <see cref="IShoveTarget"/>. Whatever the hand holds, the shove is the body's: the reach clip plays and
    /// the push lands when the hand gets there (<c>InteractionAnimation.ChooseClip</c>). It never runs on a plain click
    /// (<see cref="IMenuOnlyInteraction"/>).
    /// </summary>
    public sealed class ShoveInteraction : IInteraction, IAnyIntentInteraction, IMenuOnlyInteraction
    {
        /// <summary>The menu's name for it.</summary>
        public const string DisplayName = "Shove";

        private readonly IShoveTarget _target;

        public ShoveInteraction(IShoveTarget target)
        {
            _target = target;
        }

        public InteractionClip Clip => InteractionClip.Shove;

        public string GetName(InteractionEvent interactionEvent) => DisplayName;

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Throw);

        /// <summary>
        /// A hand that can act now, on a body that isn't Downed, and isn't still recovering from a swing or a
        /// shove, a target in reach that isn't the
        /// shover, and the target's own rules (<see cref="IShoveTarget.CanBeShovedBy"/>).
        /// </summary>
        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand hand = ResolveHand(interactionEvent?.Source);
            Entity shover = interactionEvent?.Source?.GetActorComponent<Entity>();
            if (_target == null || _target.Root == null || hand == null || shover == null || !hand.CanActNow()
                || !MeleeHitInteraction.MayStrike(hand))
            {
                return false;
            }

            if (hand.TryGetComponent(out MeleeRecoveryTracker recovery) && recovery.IsBusy)
            {
                return false;
            }

            return !_target.Root.IsChildOf(shover.transform)
                && _target.CanBeShovedBy(shover.transform)
                && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Hand hand = ResolveHand(interactionEvent.Source);
            Entity shover = interactionEvent.Source.GetActorComponent<Entity>();
            if (hand == null || shover == null || _target?.Root == null)
            {
                return false;
            }

            Transform shoverRoot = shover.transform;
            Vector3 direction = ShoveRules.Direction(shoverRoot.position, _target.Root.position, shoverRoot.forward);
            _target.ServerShove(shoverRoot, direction);
            MeleeAudio.ServerPlayShove(_target.Root.position);

            // The hand's melee recovery, so a shove and a punch wait for each other, and the owner's HUD shows the wait.
            if (!hand.TryGetComponent(out MeleeRecoveryTracker recovery))
            {
                recovery = hand.gameObject.AddComponent<MeleeRecoveryTracker>();
            }

            recovery.BeginSwingCycle(0f, ShoveRules.RecoverySeconds);
            CombatInteractionNetwork combat = hand.GetComponentInParent<CombatInteractionNetwork>();
            if (combat != null)
            {
                combat.ServerNotifyMeleeRecovery(hand, ShoveRules.RecoverySeconds);
            }

            return false;
        }

        /// <summary>The hand that shoves: the root source, or the hand holding the item that is the source.</summary>
        private static Hand ResolveHand(IInteractionSource source)
        {
            if (source == null)
            {
                return null;
            }

            return source.GetRootSource() is Hand hand ? hand : source.GetComponentInTree<Hand>();
        }
    }
}
