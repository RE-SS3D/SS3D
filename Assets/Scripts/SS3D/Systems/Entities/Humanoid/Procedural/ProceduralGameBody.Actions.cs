using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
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

        /// <summary>How far whoever is hugged may have gone by the time this peer hears of it, metres.</summary>
        private const float TouchedRadius = 0.5f;

        /// <summary>
        /// Seconds before its contact a swing is last asked what it meets: once the server has landed it, what it broke or killed is
        /// gone, and it would read as a miss.
        /// </summary>
        private const float ContactMargin = 0.02f;

        private AnimationOrchestrator _orchestrator;
        private InteractionController _interactions;
        private CombatInteractionNetwork _combatNetwork;
        private ProceduralAction _action;
        private byte _actionVariant;
        private int _actionSequence;
        private float _actionWindup;
        private bool _hasActionTarget;
        private SwingContact _contact;
        /// <summary>Until when the swing's contact is asked anew (<see cref="Time.time"/>).</summary>
        private float _contactAsksUntil;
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
        private int _touchSequence;
        private HelpTouch _touch;
        private bool _touchLeftHanded;
        private bool _touchLeftFree;
        private bool _touchRightFree;
        /// <summary>The bone a hug, a pat or a meal goes to, followed while it plays: whoever it is may walk, or step in to hug back.</summary>
        private Transform _touchedBone;
        private ProceduralGameBody _touchedBody;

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

            if (TryGetComponent(out _reach))
            {
                _reach.PlaysClipInstead = PlayReachClip;
                _reach.Posed += PointReachedNeedle;
                _onFloor ??= new FloorHoldOut(_reach, transform);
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

            if (_reach != null)
            {
                _reach.PlaysClipInstead = null;
                _reach.Posed -= PointReachedNeedle;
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
                    float seconds = MeleeSwingAnimation.DequantizeWindup(windup);
                    SwingContact atClick = SwingTarget.Find(transform, SwingingHand(), _procedural, _ik);
                    Begin(ProceduralAction.Swing, (byte)(variant & 0x3), seconds, atClick.Meets, atClick.Point);
                    _contact = atClick;
                    _contactAsksUntil = Time.time + seconds - ContactMargin;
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
                    if (TouchCode.TryDecode(windup, out _touch, out _touchLeftHanded))
                    {
                        _touchSequence++;
                        _touchLeftFree = IsFree(HandSide.Left);
                        _touchRightFree = IsFree(HandSide.Right);
                        _hitDirection = _state != null ? _state.HitDirection : HitDirectionCode.Unknown;
                        break;
                    }

                    // A stagger sends one at strength 3; the replicated state says whether the body staggers.
                    _flinchSequence++;
                    _flinchStrength = (byte)(variant & 0x3);
                    _flinchHolds = windup == MeleeSwingAnimation.StruckFlinchCode;
                    ThrownHit.ShowInView(_state, windup, _flinchStrength);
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
        /// The last action started is one of <see cref="HeldItemGestures"/> (a drink, a can opening, a hug), so the hands keep
        /// their grip points while it has the arms (<see cref="HumanoidHoldPoses"/>).
        /// </summary>
        internal bool KeepsGrips => _action == ProceduralAction.Interact && HeldItemGestures.TryGet(_actionVariant, out _);

        private void OnInteractionPlayed(int clip, Vector3 point)
        {
            // What is done with the held item turns toward nothing, and plays that item's own clip.
            bool item = ItemActionClips.Plays(clip);
            Begin(ProceduralAction.Interact, (byte)clip, 0f, !item, point);
            if (InteractionAnimation.TouchesSomeone(clip))
            {
                _touchedBone = TouchedBone(clip, point);
                _touchedBody = _touchedBone != null ? _touchedBone.GetComponentInParent<ProceduralGameBody>() : null;
            }

            if (item)
            {
                _actionClip = HeldItemClip(clip);
            }
            else
            {
                BeginHeldOut(clip, point);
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
            if (BeginOnFloor(clip, point))
            {
                return false;
            }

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

        /// <summary>The chest, or for a pat or a meal the head, of the person nearest to <paramref name="point"/>, where it was sent; null without one.</summary>
        private Transform TouchedBone(int clip, Vector3 point)
        {
            Transform nearest = null;
            float least = float.PositiveInfinity;
            foreach (Collider other in Physics.OverlapSphere(point, TouchedRadius, LayerMask.GetMask("Characters", "BodyParts"), QueryTriggerInteraction.Collide))
            {
                HumanoidRigReferences rig = other.GetComponentInParent<HumanoidRigReferences>();
                Transform bone = rig == null || rig.transform == transform ? null : clip is InteractionAnimation.PatHead or InteractionAnimation.ToMouth ? rig.Head : rig.Chest;
                if (bone != null && (bone.position - point).sqrMagnitude < least)
                {
                    least = (bone.position - point).sqrMagnitude;
                    nearest = bone;
                }
            }

            return nearest;
        }

        /// <summary>Where they are shown: a body on its feet as it was last posed, a ragdoll by its bone.</summary>
        private Vector3 TouchedPoint()
        {
            Vector3 bone = _touchedBody != null && _touchedBody.HidesAnimatorPose && _touchedBody._procedural.BodyState.Presentation == ProceduralPresentation.Standing
                ? _touchedBody._procedural.ShownPoint(_fed != null || _actionVariant == InteractionAnimation.PatHead)
                : _touchedBone.position;
            return _fed != null ? FedMouth(bone) : bone;
        }

        private Hand SwingingHand() =>
            TwoHandedWeaponRules.FindHand(_hands, _state != null && _state.Snapshot.MirrorUpperBody ? HandSide.Left : HandSide.Right);

        private bool IsFree(HandSide side)
        {
            Hand hand = _hands != null ? _hands.PlayerHands.Find(candidate => candidate != null && candidate.Side == side) : null;
            return hand != null && hand.IsEmpty();
        }

        private void Begin(ProceduralAction action, byte variant, float windup, bool hasTarget, Vector3 target)
        {
            _action = action;
            _actionVariant = variant;
            _actionWindup = windup;
            _hasActionTarget = hasTarget;
            _contact = default;
            _contactAsksUntil = float.NegativeInfinity;
            _actionTarget = target;
            _actionClip = null;
            _touchedBone = null;
            _touchedBody = null;
            _throwTargetsYaw = false;
            EndHeldOut();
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
            FillHeldOut(ref state);
            state.ShotSequence = _shotSequence;
            state.FlinchSequence = _flinchSequence;
            state.FlinchStrength = _flinchStrength;
            state.FlinchHolds = _flinchHolds;
            state.TouchSequence = _touchSequence;
            state.Touch = _touch;
            state.TouchLeftHanded = _touchLeftHanded;
            state.TouchLeftFree = _touchLeftFree;
            state.TouchRightFree = _touchRightFree;
            if (Time.time < _contactAsksUntil)
            {
                _contact = SwingTarget.Find(transform, SwingingHand(), _procedural, _ik);
            }

            state.Contact = _contact;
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
                state.ActionTarget = _touchedBone != null ? TouchedPoint() : _actionTarget;
            }
        }
    }
}
