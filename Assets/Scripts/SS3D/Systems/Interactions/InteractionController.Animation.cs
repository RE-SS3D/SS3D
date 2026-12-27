using System;
using FishNet.Object;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Shuttles;
using UnityEngine;
namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Interaction animations (animation pass Phase 4). The owner plays the clip at the click; the server picks the
    /// same clip and tells the other peers, with the yaw toward the target. For a clip with a contact frame
    /// (pickup, drop, lockers) the server holds the interaction as the one pending hand action and runs it when the
    /// hand gets there, if it is still allowed then; a knockdown, stun or hand swap before that cancels it. Doors
    /// stay instant. A delayed interaction that kneels (defuse, CPR) sets the replicated kneel bit while it runs.
    /// </summary>
    public sealed partial class InteractionController
    {
        private AnimationOrchestrator _animationOrchestrator;
        private HumanoidIkController _ikController;
        /// <summary>Server: the held loop (kneel, wall work) the body shows, or None.</summary>
        private int _serverHold = InteractionAnimation.None;

        private readonly PendingHandAction _pendingHandAction = new();

        private readonly OwnerActionGate _ownerHandActions = new();

        /// <summary>Server: a pickup, drop or locker is waiting for the hand to make contact.</summary>
        public bool HasPendingHandAction => _pendingHandAction.IsPending;

        /// <summary>The clip for <paramref name="interaction"/>, read before it runs (a locker door is as it was).</summary>
        private int ChooseInteractionClip(IInteraction interaction, InteractionEvent interactionEvent, out Vector3 targetPoint)
        {
            targetPoint = InteractionFacing.TargetPoint(interaction, interactionEvent);
            bool closesLocker = interaction is LockerDoorInteraction locker && !locker.OpensDoor;
            int clip = InteractionAnimation.ChooseClip(interaction.Clip, targetPoint.y - transform.position.y, closesLocker);

            // Using, eating, drinking or opening what the hand holds turns the body toward nothing.
            if (ItemActionClips.Plays(clip) || (clip == InteractionAnimation.None && InteractionFacing.ActsOnHeldItem(interactionEvent)))
            {
                targetPoint = transform.position;
            }

            return clip;
        }

        /// <summary>
        /// Owner, before sending an interaction: plays its clip and faces the target. False when a waiting hand
        /// action is still in flight and this one would wait too, so the caller drops the click (revised
        /// Decision 15, Q5: one pending hand action at a time).
        /// </summary>
        internal bool BeginOwnerInteraction(IInteraction interaction, InteractionEvent interactionEvent)
        {
            if (this.RefuseOffClient()) return false;
            int clip = ChooseInteractionClip(interaction, interactionEvent, out Vector3 targetPoint);
            return BeginOwnerHandAction(clip, targetPoint);
        }

        /// <summary>Owner: <see cref="BeginOwnerInteraction"/> for a clip chosen by the caller (drop hotkey, inventory drag).</summary>
        public bool BeginOwnerHandAction(int clip, Vector3 targetPoint)
        {
            if (this.RefuseOffClient()) return false;
            float contact = InteractionAnimation.ContactSeconds(clip);
            if (contact > 0f && !_ownerHandActions.TryBegin(contact, false))
            {
                return false;
            }

            // Every interaction turns the body toward what it acts on, with a clip or without one (Eiko's character
            // controller port). Something in the body's own hands or on its own tile gives no direction to turn to.
            if (clip != InteractionAnimation.None)
            {
                PlayInteractionLocally(clip, InteractionFacing.YawToward(transform, targetPoint), targetPoint);
            }

            InteractionFacing.HoldToward(this, targetPoint, contact);
            return true;
        }

        /// <summary>
        /// Owner: starts a replaceable action reaching for <paramref name="contactSeconds"/> (moving items about the body),
        /// turning toward <paramref name="worldPoint"/> when it is out in the world. False when another action that cannot
        /// be replaced is in flight.
        /// </summary>
        public bool BeginOwnerReplaceableAction(float contactSeconds, Vector3? worldPoint)
        {
            if (this.RefuseOffClient()) return false;
            if (!_ownerHandActions.TryBegin(contactSeconds, true))
            {
                return false;
            }

            if (worldPoint.HasValue)
            {
                InteractionFacing.HoldToward(this, worldPoint.Value, contactSeconds);
            }

            return true;
        }

        /// <summary>
        /// Server: runs <paramref name="run"/> after <paramref name="contactSeconds"/> as the one pending hand action, which a
        /// later replaceable action may land early. False when an action that cannot be replaced is pending.
        /// </summary>
        public bool ServerRunReplaceableAction(float contactSeconds, Func<bool> stillValid, Action run, Action cancelled = null)
        {
            if (this.RefuseOnClient()) return false;
            CompleteReplaceableAction();
            if (HasPendingHandAction)
            {
                return false;
            }

            _pendingHandAction.Hold(Time.time + contactSeconds, GetSelectedHand(), stillValid, run, true, cancelled);
            return true;
        }

        /// <summary>Server: lands a pending replaceable action now, with the same checks, so what comes next builds on it.</summary>
        public void CompleteReplaceableAction()
        {
            if (this.RefuseOnClient()) return;
            if (_pendingHandAction.IsPending && _pendingHandAction.Replaceable
                && !_pendingHandAction.CompleteNow(BodyCanAct, GetSelectedHand) && Owner != null)
            {
                TargetRejectInteraction(Owner);
            }
        }

        /// <summary>
        /// Server, for an interaction the dispatch has validated: tells the other peers to play its clip, then runs
        /// <paramref name="run"/> now (instant clip) or at the clip's contact frame. False when another hand action
        /// is still pending, so the caller rejects this one.
        /// </summary>
        private bool ServerRunWithAnimation(IInteraction interaction, InteractionEvent interactionEvent, Action run, IntentType? intent = null)
        {
            int clip = ChooseInteractionClip(interaction, interactionEvent, out Vector3 targetPoint);
            return ServerRunHandAction(clip, targetPoint, new GroundedHit(interactionEvent, ShuttleGrid.GroundNear(interactionEvent.Point))
                .Following(interactionEvent, () => interaction.CanInteract(interactionEvent) && TryValidateGameplayGates(interaction, interactionEvent, intent)), run);
        }

        /// <summary>
        /// Server: plays <paramref name="clip"/> on the other peers and runs <paramref name="run"/> at its contact
        /// frame, after <paramref name="stillValid"/> and the body and hand checks pass again (at once for an
        /// instant clip). False when another hand action is pending and this one would wait too.
        /// </summary>
        public bool ServerRunHandAction(int clip, Vector3 targetPoint, Func<bool> stillValid, Action run)
        {
            if (this.RefuseOnClient()) return false;
            float contact = InteractionAnimation.ContactSeconds(clip);
            if (contact > 0f && HasPendingHandAction)
            {
                return false;
            }

            if (clip != InteractionAnimation.None)
            {
                ShowToPeers(clip, targetPoint);
            }

            if (contact <= 0f)
            {
                run();
                return true;
            }

            _pendingHandAction.Hold(Time.time + contact, GetSelectedHand(), stillValid, run);
            return true;
        }

        /// <summary>Server, every frame: runs the pending hand action at contact unless something interrupted it.</summary>
        private void TickPendingHandAction()
        {
            if (!_pendingHandAction.Tick(Time.time, BodyCanAct, GetSelectedHand) && Owner != null)
            {
                TargetRejectInteraction(Owner);
            }
        }

        private bool BodyCanAct() => !TryGetComponent(out HumanoidBodyStateMachine body) || body.CanPerformAction();

        private Hand GetSelectedHand() => TryGetComponent(out Hands hands) ? hands.SelectedHand : null;

        /// <summary>Server: holds the kneel or wall-work loop while a delayed interaction that uses one runs.</summary>
        private void UpdateInteractionKneel(IInteraction interaction)
        {
            // Only a delayed interaction replaces the tracked one, so only it changes the hold.
            if (interaction is IDelayedInteraction)
            {
                int clip = InteractionAnimation.ChooseClip(interaction.Clip);
                SetServerHold(InteractionAnimation.IsHold(clip) ? clip : InteractionAnimation.None);
            }
        }

        /// <summary>
        /// Server, for a timed step that is not an <see cref="IInteraction"/> (a construction cell action): kneels
        /// for the step's duration when its clip is the kneel, else plays the clip on the other peers. The owner
        /// plays a oneshot itself through <see cref="BeginOwnerHandAction"/>.
        /// </summary>
        public void ServerBeginStepAnimation(InteractionClip stepClip, Vector3 targetPoint)
        {
            if (this.RefuseOnClient()) return;
            int clip = InteractionAnimation.ChooseClip(stepClip);
            if (InteractionAnimation.IsHold(clip))
            {
                SetServerHold(clip);
            }
            else if (clip != InteractionAnimation.None)
            {
                ShowToPeers(clip, targetPoint);
            }
        }

        /// <summary>Server: ends what <see cref="ServerBeginStepAnimation"/> started.</summary>
        public void ServerEndStepAnimation()
        {
            if (this.RefuseOnClient()) return;
            SetServerHold(InteractionAnimation.None);
        }

        /// <summary>Server: shows <paramref name="clip"/>'s held loop (kneel or wall work), or none.</summary>
        private void SetServerHold(int clip)
        {
            if (_serverHold == clip)
            {
                return;
            }

            _serverHold = clip;
            if (TryGetComponent(out HumanoidBodyStateMachine body))
            {
                body.SetInteractKneel(clip == InteractionAnimation.Kneel);
                body.SetInteractWork(clip == InteractionAnimation.WallWork);
            }
        }

        /// <summary>An interaction clip (after the moving fallback) started on this peer, and the point it acts on.</summary>
        public event System.Action<int, Vector3> OnInteractionAnimationPlayed;

        /// <summary>
        /// Server: the clip on the other peers, and on a dedicated server itself, whose hit tests must see the body move as
        /// players do (an observers RPC does not run there).
        /// </summary>
        private void ShowToPeers(int clip, Vector3 targetPoint)
        {
            float yaw = InteractionFacing.YawToward(transform, targetPoint);
            if (!IsClientInitialized)
            {
                PlayInteractionLocally(clip, yaw, targetPoint);
            }

            RpcPlayInteractionAnimation((byte)clip, yaw, targetPoint);
        }

        /// <summary>Peers other than the owner (who played it at the click): the clip or reach, and the torso twist.</summary>
        [ObserversRpc(ExcludeOwner = true)]
        private void RpcPlayInteractionAnimation(byte clip, float yaw, Vector3 point) => PlayInteractionLocally(clip, yaw, point);

        /// <summary>
        /// Plays the clip (or, for a pickup or put-down, the reach to <paramref name="point"/> with the active hand)
        /// if this body's upper body is free, and twists the torso toward the target.
        /// </summary>
        private void PlayInteractionLocally(int clip, float yaw, Vector3 point)
        {
            if (_animationOrchestrator == null)
            {
                _animationOrchestrator = GetComponent<AnimationOrchestrator>();
            }

            if (_ikController == null)
            {
                _ikController = GetComponentInChildren<HumanoidIkController>();
            }

            _ikController?.SetThrowAimYaw(yaw);
            if (!InteractionAnimation.UsesReachIk(clip))
            {
                int played = _animationOrchestrator != null ? _animationOrchestrator.PlayInteraction(clip) : InteractionAnimation.None;
                if (played != InteractionAnimation.None)
                {
                    OnInteractionAnimationPlayed?.Invoke(played, point);
                }
            }
            else if (TryGetComponent(out HumanoidReachIk reach))
            {
                reach.ReachFor(clip, point, GetSelectedHand() is not { Side: HandSide.Left });
            }
        }
    }
}
