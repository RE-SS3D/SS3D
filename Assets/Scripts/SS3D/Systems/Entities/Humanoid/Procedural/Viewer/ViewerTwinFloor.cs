using System.Collections.Generic;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The twin's copy of <c>Ragdoll</c>'s timeline, Downed and ragdolled: the fall's cross-fade on Full Body Override with its
    /// root motion applied, the game's own bone blend (<see cref="RagdollPoseBlend"/>) into lying, the roll and the get-up, and
    /// control back at 80%. Its root keeps its own offset from the driver while the two differ.
    /// </summary>
    public sealed class ViewerTwinFloor
    {
        internal const int FullBodyOverrideLayer = DownedAnimation.Layer;

        private const float TwinOffsetFadeRate = 0.5f;
        private const float TwinYawFadeRate = 90f;

        private enum TwinRagdollState
        {
            Walking,
            Ragdoll,
            BonesReset,
            StandingUp,
        }

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerTwinFloor(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private ViewerRootMotionSink _twinSink;
        private RagdollPoseBlend _twinPoseBlend;
        private Transform _twinHips;
        private Transform _twinArmature;
        private TwinRagdollState _twinRagdoll;
        private bool _twinFalling;
        private bool _twinWasFalling;
        private bool _twinInDownedPose;
        private bool _twinDownedFaceUp;
        private bool _twinBlendIntoDowned;
        private bool _twinControllerOn = true;
        private bool _twinDriversOn = true;
        private string _twinDownedTarget = DownedAnimation.CrawlState;
        private int _twinFallHash;
        private int _twinFallFrame;
        private int _twinStandUpFrame;
        private GetUpAnimation.Clip _twinGetUp = GetUpAnimation.FaceUp;
        private Vector3 _twinRootOffset;
        private float _twinYawOffset;

        private bool _twinDead;
        private ProceduralPresentation _twinPresentation;

        /// <summary>The twin walks or stands under its own control: not ragdolled, blending or getting up.</summary>
        internal bool IsWalking => _twinRagdoll == TwinRagdollState.Walking;

        /// <summary>The twin's root away from the driver's, while a Downed sequence moves it differently from the procedural body's.</summary>
        internal Vector3 RootOffset => _twinRootOffset;

        internal float YawOffset => _twinYawOffset;
        internal Transform Hips => _twinHips;
        internal ViewerRootMotionSink Sink => _twinSink;

        /// <summary>Time the twin's fall ended (the game freezing it for the blend into lying), for the timing probes.</summary>
        public float TwinFallEndTime { get; private set; } = float.NegativeInfinity;

        /// <summary>Time the twin's get-up handed control back, for the timing probes.</summary>
        public float TwinControlBackTime { get; private set; } = float.NegativeInfinity;

        /// <summary>The twin's ragdoll is simulating (its <c>Ragdoll</c> state), so the procedural body copies it.</summary>
        public bool TwinRagdolled => _twinRagdoll == TwinRagdollState.Ragdoll;

        private static bool IsRagdolled(ProceduralPresentation presentation) =>
            presentation == ProceduralPresentation.Collapsed || presentation == ProceduralPresentation.Dead;

        internal void SetUp()
        {
            _twinSink = _viewer.Twin.Body.AddComponent<ViewerRootMotionSink>();
            _twinHips = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Hips);
            _twinArmature = _twinHips != null ? _twinHips.parent : null;
            List<Transform> bones = new();
            if (_viewer.Twin.Animator.isHuman)
            {
                for (int bone = 0; bone < (int)HumanBodyBones.LastBone; bone++)
                {
                    Transform found = _viewer.Twin.Animator.GetBoneTransform((HumanBodyBones)bone);
                    if (found != null)
                    {
                        bones.Add(found);
                    }
                }
            }

            _twinPoseBlend = new RagdollPoseBlend(bones.ToArray());
            _viewer.TwinRagdoll.SetUp();
        }

        /// <summary>The twin back on the driver, standing and animated (a restart).</summary>
        internal void Reset()
        {
            _twinRootOffset = Vector3.zero;
            _twinYawOffset = 0f;
            _twinRagdoll = TwinRagdollState.Walking;
            _twinFalling = false;
            _twinWasFalling = false;
            _twinInDownedPose = false;
            _twinDownedFaceUp = false;
            _twinBlendIntoDowned = false;
            _twinControllerOn = true;
            _twinDriversOn = true;
            _twinDead = false;
            _twinPresentation = ProceduralPresentation.Standing;
            if (_viewer.Twin.Animator != null)
            {
                _viewer.Twin.Animator.enabled = true;
                if (_viewer.Twin.Animator.layerCount > FullBodyOverrideLayer)
                {
                    _viewer.Twin.Animator.SetLayerWeight(FullBodyOverrideLayer, 0f);
                }
            }

            _twinSink?.Take();
        }

        /// <summary>The twin's root is the driver's again (its ragdoll moves the driver).</summary>
        internal void ClearRootOffset()
        {
            _twinRootOffset = Vector3.zero;
            _twinYawOffset = 0f;
        }

        /// <summary>
        /// Before the driver moves: the procedural body's fall travel and pose-blend root shifts move the driver (both bodies);
        /// the twin keeps its own root by taking them back off its offset, and adds its own fall's root motion.
        /// </summary>
        internal void ApplyRootMotion()
        {
            Vector3 travel = _viewer.ProceduralAnimator.TakeRootTravel();
            if (_viewer.ProceduralAnimator.TakeRootShift(out Vector3 shift, out float turn))
            {
                _viewer.Driver.Yaw += turn;
                _twinYawOffset -= turn;
            }

            Vector3 moved = travel + shift;
            moved.y = 0f;
            _viewer.Driver.Position += moved;
            _twinRootOffset -= moved;

            Vector3 twinTravel = _twinSink != null ? _twinSink.Take() : Vector3.zero;
            if (_twinWasFalling)
            {
                twinTravel.y = 0f;
                _twinRootOffset += twinTravel;
            }

            // Both standing again: the twin eases back onto the driver.
            bool bothUp = _viewer.ProceduralAnimator.FloorPhase == ProceduralFloorPhase.None && _twinRagdoll == TwinRagdollState.Walking
                && !_twinInDownedPose && !_twinFalling && _viewer.CurrentPresentation == ProceduralPresentation.Standing;
            if (bothUp)
            {
                _twinRootOffset = Vector3.MoveTowards(_twinRootOffset, Vector3.zero, TwinOffsetFadeRate * Time.deltaTime);
                _twinYawOffset = Mathf.MoveTowards(_twinYawOffset, 0f, TwinYawFadeRate * Time.deltaTime);
            }
        }

        /// <summary>
        /// The twin's copy of <c>Ragdoll</c>'s timeline (Downed and the ragdoll), run before its Animator evaluates. False while its
        /// drivers are off.
        /// </summary>
        internal bool Tick()
        {
            ProceduralPresentation presentation = _viewer.CurrentPresentation;
            if (_twinPresentation != presentation)
            {
                ProceduralPresentation previous = _twinPresentation;
                _twinPresentation = presentation;
                if (_twinRagdoll == TwinRagdollState.Ragdoll)
                {
                    // The pose both bodies get up from (decision 38), as the ragdoll leaves it this frame.
                    _viewer.TwinRagdoll.CopyToProcedural(1f);
                }

                TwinApplyPresentation(presentation, previous);
            }

            switch (_twinRagdoll)
            {
                case TwinRagdollState.Walking:
                    TwinTickDownedPose();
                    break;
                case TwinRagdollState.Ragdoll:
                    _viewer.TwinRagdoll.Follow();
                    break;
                case TwinRagdollState.BonesReset:
                    if (_twinPoseBlend.Tick(Time.deltaTime, GetUpAnimation.BlendInSeconds))
                    {
                        if (_twinBlendIntoDowned)
                        {
                            TwinPlayDownedPose(_twinDownedTarget);
                        }
                        else
                        {
                            TwinStandUp();
                        }
                    }

                    break;
                case TwinRagdollState.StandingUp:
                    TwinStandingUp();
                    break;
            }

            _twinWasFalling = _twinFalling;
            return _twinDriversOn;
        }

        /// <summary>As <c>Ragdoll.ApplyPresentation</c> (the push only from standing, as <c>ServerSetPresentation</c> decides it).</summary>
        private void TwinApplyPresentation(ProceduralPresentation next, ProceduralPresentation previous)
        {
            if (IsRagdolled(next))
            {
                if (next == ProceduralPresentation.Dead)
                {
                    _twinDead = true;
                }

                TwinApplyCollapse(next == ProceduralPresentation.Collapsed && previous == ProceduralPresentation.Standing);
                return;
            }

            if (_twinDead)
            {
                return;
            }

            if (next == ProceduralPresentation.Downed)
            {
                TwinEnterDowned();
                return;
            }

            if ((_twinInDownedPose || _twinFalling) && _twinRagdoll == TwinRagdollState.Walking)
            {
                _twinInDownedPose = false;
                _twinFalling = false;
                TwinFreezePose();
                TwinBonesReset(false);
            }
            else if (_twinRagdoll != TwinRagdollState.Walking)
            {
                TwinBonesReset(false);
            }
            else
            {
                _twinControllerOn = true;
                _twinDriversOn = true;
                _viewer.Twin.Animator.enabled = true;
                _viewer.TwinRagdoll.SetPhysics(false);
            }
        }

        /// <summary>As <c>Ragdoll.ApplyCollapseVisuals</c> and the push in <c>ApplyPresentation</c>.</summary>
        private void TwinApplyCollapse(bool push)
        {
            _twinRagdoll = TwinRagdollState.Ragdoll;
            _twinInDownedPose = false;
            _twinFalling = false;
            _twinControllerOn = false;
            _twinDriversOn = false;
            // Speed 0 keeps the Animator from picking a walk when it comes back.
            _viewer.Twin.Animator.SetFloat(Animations.Humanoid.MovementSpeed, 0f);
            _viewer.Twin.Animator.enabled = false;
            _viewer.TwinRagdoll.Simulate(push);
        }

        /// <summary>As <c>Ragdoll.EnterDowned</c>: fall from standing, blend a ragdoll straight into lying, or go back down mid get-up.</summary>
        private void TwinEnterDowned()
        {
            switch (_twinRagdoll)
            {
                case TwinRagdollState.Walking:
                    if (!_twinInDownedPose && !_twinFalling)
                    {
                        TwinStartFall();
                    }

                    return;
                case TwinRagdollState.Ragdoll:
                    // Critical or a knockdown already has the body on the floor.
                    TwinBonesReset(true);
                    return;
                default:
                    if (_twinRagdoll == TwinRagdollState.BonesReset && _twinBlendIntoDowned)
                    {
                        return;
                    }

                    // Mid get-up: back down from the current pose.
                    TwinFreezePose();
                    TwinBonesReset(true);
                    return;
            }
        }

        private void TwinStartFall()
        {
            DownedAnimation.Clip fall = DownedAnimation.FallFor(_viewer.Twin.Animator.GetFloat(Animations.Humanoid.MovementSpeed));
            _twinFalling = true;
            _twinFallHash = Animator.StringToHash(fall.StateName);
            _twinFallFrame = Time.frameCount;
            _twinControllerOn = false;
            _twinSink.Take();
            _viewer.Twin.Animator.SetLayerWeight(FullBodyOverrideLayer, 1f);
            _viewer.Twin.Animator.CrossFadeInFixedTime(fall.StateName, 0.15f, FullBodyOverrideLayer, 0f);
        }

        private void TwinTickDownedPose()
        {
            if (_twinFalling)
            {
                AnimatorStateInfo state = _viewer.Twin.Animator.GetCurrentAnimatorStateInfo(FullBodyOverrideLayer);
                if (Time.frameCount > _twinFallFrame + 1 && !_viewer.Twin.Animator.IsInTransition(FullBodyOverrideLayer)
                    && (state.shortNameHash != _twinFallHash || state.normalizedTime >= 1f))
                {
                    _twinFalling = false;
                    TwinFallEndTime = Time.time;
                    TwinFreezePose();
                    TwinBonesReset(true);
                }

                return;
            }

            bool wantsToCrawl = (_twinControllerOn && _viewer.Driver.HasMovementInput) || _viewer.Twin.Animator.GetFloat(Animations.Humanoid.MovementSpeed) > 0.05f;
            if (_twinInDownedPose && _twinDownedFaceUp && wantsToCrawl)
            {
                TwinFreezePose();
                TwinBonesReset(true);
            }
        }

        /// <summary>As <c>Ragdoll.BonesReset</c>: the game's bone blend into the lying frame (turning the root) or the get-up's first frame.</summary>
        private void TwinBonesReset(bool intoDowned)
        {
            if (_twinDead)
            {
                return;
            }

            _twinRagdoll = TwinRagdollState.BonesReset;
            _twinBlendIntoDowned = intoDowned;
            _viewer.TwinRagdoll.SetPhysics(false);
            bool facingDown = _twinHips.forward.y < 0f;
            _twinGetUp = GetUpAnimation.For(facingDown);
            string target = _twinGetUp.StateName;
            if (intoDowned)
            {
                bool rollToBelly = _twinInDownedPose && _twinDownedFaceUp;
                _twinDownedTarget = rollToBelly || facingDown ? DownedAnimation.CrawlState : DownedAnimation.FaceUpState;
                _twinInDownedPose = false;
                target = _twinDownedTarget;
            }

            Vector3 rootBefore = _viewer.Twin.Body.transform.position;
            float yawBefore = _viewer.Twin.Body.transform.eulerAngles.y;
            _twinPoseBlend.Begin(_viewer.Twin.Animator, _twinArmature, _twinHips, _viewer.Twin.Body.transform, target, intoDowned ? FullBodyOverrideLayer : 0, intoDowned);
            Vector3 moved = _viewer.Twin.Body.transform.position - rootBefore;
            moved.y = 0f;
            _twinRootOffset += moved;
            _twinYawOffset += Mathf.DeltaAngle(yawBefore, _viewer.Twin.Body.transform.eulerAngles.y);
        }

        private void TwinPlayDownedPose(string stateName)
        {
            _twinBlendIntoDowned = false;
            _twinRagdoll = TwinRagdollState.Walking;
            _twinInDownedPose = true;
            _twinDownedFaceUp = stateName == DownedAnimation.FaceUpState;
            _viewer.Twin.Animator.enabled = true;
            _viewer.Twin.Animator.SetLayerWeight(FullBodyOverrideLayer, 1f);
            _viewer.Twin.Animator.Play(stateName, FullBodyOverrideLayer, 0f);
            _twinControllerOn = true;
            _twinDriversOn = true;
        }

        private void TwinStandUp()
        {
            _twinRagdoll = TwinRagdollState.StandingUp;
            _viewer.Twin.Animator.enabled = true;
            _viewer.Twin.Animator.SetLayerWeight(FullBodyOverrideLayer, 0f);
            _viewer.Twin.Animator.Play(_twinGetUp.StateName, 0, 0f);
            _twinStandUpFrame = Time.frameCount;
        }

        private void TwinStandingUp()
        {
            if (Time.frameCount == _twinStandUpFrame)
            {
                return;
            }

            AnimatorStateInfo state = _viewer.Twin.Animator.GetCurrentAnimatorStateInfo(0);
            if (!state.IsName(_twinGetUp.StateName) || state.normalizedTime >= GetUpAnimation.BlendOutStart || _viewer.Twin.Animator.IsInTransition(0))
            {
                _twinRagdoll = TwinRagdollState.Walking;
                _twinControllerOn = true;
                _twinDriversOn = true;
                TwinControlBackTime = Time.time;
            }
        }

        private void TwinFreezePose()
        {
            _twinControllerOn = false;
            _twinDriversOn = false;
            _viewer.Twin.Animator.enabled = false;
        }

        internal string Status()
        {
            string where = _twinFalling ? "falling"
                : _twinRagdoll == TwinRagdollState.BonesReset ? (_twinBlendIntoDowned ? $"blending into {_twinDownedTarget}" : $"blending into {_twinGetUp.StateName}")
                : _twinRagdoll == TwinRagdollState.StandingUp ? _twinGetUp.StateName
                : _twinInDownedPose ? (_twinDownedFaceUp ? "lying face up" : "lying face down")
                : "standing";
            return where;
        }

        internal string RagdollStatus()
        {
            return _twinRagdoll == TwinRagdollState.Ragdoll ? (_twinDead ? "dead" : "ragdoll") : Status();
        }
    }
}
