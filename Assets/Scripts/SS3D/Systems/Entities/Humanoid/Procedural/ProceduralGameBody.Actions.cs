using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The game's one-shots and hit reactions as the procedural body's inputs (Phase 5 group 3). Each starts where the game's
    /// Animator starts it, so the procedural action keeps the same clock: <see cref="AnimationOrchestrator.OnOneShotStarted"/>
    /// (the owner's prediction, else the replicated trigger) for swings (at what they strike, <see cref="SwingTarget"/>), throws,
    /// the rifle reload, flinches and staggers and the injured wave; <see cref="InteractionController.OnInteractionAnimationPlayed"/>
    /// for an interaction clip and the point it acts on; <see cref="HumanoidIkController.OnShotKick"/> for every shot. A pickup or a put-down plays no clip here: the
    /// game's <see cref="HumanoidReachIk"/> reaches over the procedural pose (decision 44). A hit's push comes from the
    /// replicated <see cref="HumanoidBodyStateMachine.HitDirection"/> (decision 51).
    /// </summary>
    public sealed partial class ProceduralGameBody
    {
        /// <summary>How far out along the throw's yaw the torso turns toward, and at what height.</summary>
        private const float ThrowTargetDistance = 10f;
        private const float ThrowTargetHeight = 1.3f;

        private AnimationOrchestrator _orchestrator;
        private InteractionController _interactions;
        private CombatInteractionNetwork _combatNetwork;
        private ProceduralAction _action;
        private byte _actionVariant;
        private int _actionSequence;
        private float _actionWindup;
        private bool _hasActionTarget;
        private bool _actionConnects;
        private Vector3 _actionTarget;
        /// <summary>The held item's clip for a drink or a can opening; null for every other action.</summary>
        private string _actionClip;
        private bool _throwTargetsYaw;
        private int _shotSequence;
        private int _flinchSequence;
        private byte _flinchStrength;
        private bool _flinchHolds;
        private byte _hitDirection;
        private int _waveSequence;

        private void SubscribeActions()
        {
            _orchestrator = GetComponent<AnimationOrchestrator>();
            _interactions = GetComponent<InteractionController>();
            _combatNetwork = GetComponent<CombatInteractionNetwork>();
            if (_orchestrator != null)
            {
                _orchestrator.OnOneShotStarted += OnOneShotStarted;
            }

            if (_interactions != null)
            {
                _interactions.OnInteractionAnimationPlayed += OnInteractionPlayed;
            }

            if (TryGetComponent(out HumanoidReachIk reach))
            {
                reach.PlaysClipInstead = PlayReachClip;
            }

            if (_ik != null)
            {
                _ik.OnShotKick += OnShot;
            }
        }

        private void UnsubscribeActions()
        {
            if (_orchestrator != null)
            {
                _orchestrator.OnOneShotStarted -= OnOneShotStarted;
            }

            if (_interactions != null)
            {
                _interactions.OnInteractionAnimationPlayed -= OnInteractionPlayed;
            }

            if (TryGetComponent(out HumanoidReachIk reach))
            {
                reach.PlaysClipInstead = null;
            }

            if (_ik != null)
            {
                _ik.OnShotKick -= OnShot;
            }
        }

        private void OnOneShotStarted(AnimationTriggerId trigger, byte variant, byte windup)
        {
            switch (trigger)
            {
                case AnimationTriggerId.AttackSwing:
                    Begin(ProceduralAction.Swing, (byte)(variant & 0x3), MeleeSwingAnimation.DequantizeWindup(windup),
                        SwingTarget.TryFind(transform, _procedural, _ik, out Vector3 struck, out bool connects), struck);
                    _actionConnects = connects;
                    break;
                case AnimationTriggerId.Throw:
                    Begin(ProceduralAction.Throw, (byte)(variant & 0x3), 0f, false, default);
                    _throwTargetsYaw = true;
                    break;
                case AnimationTriggerId.Reload:
                    // The pistol has no reload clip, nor has a gun aimed in one hand; the game skips its trigger too.
                    if (_state == null || (!_state.Snapshot.PistolHold && !_state.Snapshot.OneHandedAim))
                    {
                        Begin(ProceduralAction.Reload, 0, 0f, false, default);
                    }

                    break;
                case AnimationTriggerId.Flinch:
                    // A stagger sends one at strength 3; the replicated state says whether the body staggers.
                    _flinchSequence++;
                    _flinchStrength = (byte)(variant & 0x3);
                    _flinchHolds = windup == MeleeSwingAnimation.StruckFlinchCode;
                    _hitDirection = _state != null ? _state.HitDirection : HitDirectionCode.Unknown;
                    break;
                case AnimationTriggerId.Emote:
                    // The emote is the injured wave: only a limping body sends one.
                    if (_state != null && _state.Snapshot.LimpSide != LimpSide.None)
                    {
                        _waveSequence++;
                    }

                    break;
            }
        }

        /// <summary>
        /// The last action started is done with the held item (a drink, a can opening), so the hands keep their grip points
        /// while it has the arms (<see cref="HumanoidHoldPoses"/>).
        /// </summary>
        internal bool PlaysItemAction => _action == ProceduralAction.Interact && ItemActionClips.Plays(_actionVariant);

        private void OnInteractionPlayed(int clip, Vector3 point)
        {
            // What is done with the held item turns toward nothing, and plays that item's own clip.
            bool item = ItemActionClips.Plays(clip);
            Begin(ProceduralAction.Interact, (byte)clip, 0f, !item, point);
            if (item)
            {
                _actionClip = HeldItemClip(clip);
            }
        }

        private string HeldItemClip(int clip)
        {
            Hand hand = _hands != null ? _hands.SelectedHand : null;
            Item held = hand != null ? hand.ItemInHand : null;
            return held != null && _procedural != null ? ItemActionClips.For(_procedural.ActionLibrary, clip, held.gameObject) : null;
        }

        /// <summary>
        /// A reach (a shove, a pickup) plays through the action player once its clip is saved in the action library, the hand pulled
        /// onto the point; until then the game's <see cref="HumanoidReachIk"/> reaches (decision 44) and this returns false.
        /// </summary>
        private bool PlayReachClip(int clip, Vector3 point)
        {
            HumanoidActionLibrary library = _procedural != null && _procedural.isActiveAndEnabled ? _procedural.ActionLibrary : null;
            // The server lands what was asked for, whichever take shows it.
            float contact = InteractionAnimation.ContactSeconds(clip);
            BodyAnimationSnapshot snapshot = _state != null ? _state.Snapshot : BodyAnimationSnapshot.Default;
            bool standing = !snapshot.IsFloating && !snapshot.IsCrawling;
            // Setting off counts too: the bend would be cut off a moment later.
            bool moving = _procedural != null && (_procedural.Gait?.Speed > InteractionAnimation.MoveExitSpeed
                || (_procedural.BodyState.HasIntent && _procedural.BodyState.IntendedVelocity.magnitude > InteractionAnimation.MoveExitSpeed));
            // A floor bend on a walking body would be thrown out as it starts: it reaches down in its stride instead.
            clip = clip == InteractionAnimation.Shove ? clip : InteractionAnimation.ResolvePlayback(clip, moving, standing);
            if (library == null || !InteractionAnimation.TryGetClip(clip, out InteractionAnimation.Clip entry)
                || !library.TryGet(entry.StateName, out _) || !library.TryGetClip(InteractionAnimation.ActionName(clip), out _))
            {
                return false;
            }

            OnInteractionPlayed(clip, point);
            _actionWindup = contact;
            return true;
        }

        private void OnShot() => _shotSequence++;

        private void Begin(ProceduralAction action, byte variant, float windup, bool hasTarget, Vector3 target)
        {
            _action = action;
            _actionVariant = variant;
            _actionWindup = windup;
            _hasActionTarget = hasTarget;
            _actionConnects = false;
            _actionTarget = target;
            _actionClip = null;
            _throwTargetsYaw = false;
            _actionSequence++;
        }

        /// <summary>The action, shot, hit and held-loop part of the procedural state.</summary>
        private void FillActions(ref ProceduralCombatState state, BodyAnimationSnapshot snapshot)
        {
            state.Action = _action;
            state.ActionVariant = _actionVariant;
            state.ActionSequence = _actionSequence;
            state.ActionClip = _actionClip;
            state.ActionWindup = _actionWindup;
            state.ShotSequence = _shotSequence;
            state.FlinchSequence = _flinchSequence;
            state.FlinchStrength = _flinchStrength;
            state.FlinchHolds = _flinchHolds;
            state.ActionConnects = _actionConnects;
            state.Staggered = snapshot.State == BodyState.Staggered;
            state.HasHitDirection = HitDirectionCode.TryGetPush(_hitDirection, transform.rotation, out state.HitDirection);
            state.Kneeling = snapshot.InteractKneel;
            state.WorkingAtWall = snapshot.InteractWork;
            if (_combatNetwork != null && _combatNetwork.TryGetThrowReady(out ThrowReadyState ready, out float aimYaw, out float aimPitch))
            {
                state.ThrowReady = true;
                state.ThrowReadyVariant = ready.Variant;
                state.ThrowReach = ready.Reach / 255f;
                state.ThrowAimYaw = aimYaw;
                state.ThrowAimPitch = aimPitch;
            }

            if (_throwTargetsYaw)
            {
                // As the game's throw twist: the owner's throw yaw while it lasts, else the synced aim yaw.
                float yaw = _ik != null && _ik.TryGetThrowAimYaw(out float local) ? local : snapshot.AimYaw;
                state.HasActionTarget = true;
                state.ActionTarget = transform.position + (Vector3.up * ThrowTargetHeight)
                    + (Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * ThrowTargetDistance);
            }
            else
            {
                state.HasActionTarget = _hasActionTarget;
                state.ActionTarget = _actionTarget;
            }
        }
    }
}
