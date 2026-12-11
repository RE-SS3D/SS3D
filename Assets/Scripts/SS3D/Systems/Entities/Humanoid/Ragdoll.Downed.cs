using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Downed presentation (health.md §4), on the Full Body Override layer (<see cref="DownedAnimation"/>). A standing body
    /// falls as a ragdoll, Collapsed until it settles (<see cref="DownedRagdollFall"/>), then blends straight in as a body
    /// already on the floor (Critical, a knockdown) does; with that off it plays the fall for its gait, whose travel moves the
    /// controller (walls stop it), and at its end the bones blend in. It lies on its belly whichever way it landed, still or
    /// crawling. Leaving Downed stands up with the get-up for its facing.
    /// </summary>
    public partial class Ragdoll
    {
        /// <summary>A standing body goes Downed through a ragdoll fall, or (off) by the fall clips below.</summary>
        [SerializeField]
        private DownedRagdollFall _downedFall = new();

        /// <summary>The running bone blend ends in a Downed state rather than a get-up.</summary>
        private bool _blendIntoDowned;
        /// <summary>The animator holds the body in a lying state; leaving Downed has to stand up from it.</summary>
        private bool _inDownedPose;
        /// <summary>A fall clip is playing: its root motion moves the body and its end starts the blend.</summary>
        private bool _downedFalling;
        private int _downedFallHash;
        private int _downedFallFrame;

        /// <summary>Downed, but still falling or blending into the lying pose: hands and movement wait for it.</summary>
        public bool IsFallingDowned => IsDowned && (_currentState != RagdollState.Walking || _downedFalling);

        /// <summary>The fall clip plays: its root motion moves the body (on the server, for a body an owner steps).</summary>
        public bool IsPlayingDownedFall => _downedFalling && _currentState == RagdollState.Walking;

        /// <summary>Server: ragdolling on the way to Downed. It reads Collapsed, but lies down Downed unless another state is written.</summary>
        public bool IsRagdollingIntoDowned => _downedFall.Falling;

        private void EnterDowned(bool snap)
        {
            switch (_currentState)
            {
                case RagdollState.Walking:
                    if (_inDownedPose || _downedFalling)
                    {
                        return;
                    }

                    if (snap)
                    {
                        PlayDownedPose(DownedAnimation.CrawlState);
                        return;
                    }

                    StartDownedFall();
                    return;
                case RagdollState.Ragdoll:
                    // Critical or a knockdown already has the body on the floor.
                    BonesReset(intoDowned: true);
                    return;
                default:
                    if (_currentState == RagdollState.BonesReset && _blendIntoDowned)
                    {
                        return;
                    }

                    // Mid get-up: go back down from the current pose.
                    FreezePose();
                    BonesReset(intoDowned: true);
                    return;
            }
        }

        private void StartDownedFall()
        {
            EnsureAnimatorCached();
            DownedAnimation.Clip fall = DownedAnimation.FallFor(_animator.GetFloat(Animations.Humanoid.MovementSpeed));
            _downedFalling = true;
            _downedFallHash = Animator.StringToHash(fall.StateName);
            _downedFallFrame = Time.frameCount;
            // Input stops; the controller stays on for the owner so the fall's root motion collides.
            if (_humanoidLivingController != null)
            {
                _humanoidLivingController.enabled = false;
            }

            SetDownedLayerWeight(1f);
            _animator.CrossFadeInFixedTime(fall.StateName, 0.15f, DownedAnimation.Layer, 0f);
        }

        /// <summary>Walking-state tick: end a finished fall.</summary>
        private void TickDownedPose()
        {
            if (_downedFalling)
            {
                AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(DownedAnimation.Layer);
                if (Time.frameCount > _downedFallFrame + 1 && !_animator.IsInTransition(DownedAnimation.Layer)
                    && (state.shortNameHash != _downedFallHash || state.normalizedTime >= 1f))
                {
                    _downedFalling = false;
                    FreezePose();
                    BonesReset(intoDowned: true);
                }
            }
        }

        /// <summary>The lying state the blend ends in: on the belly, whichever way the body landed (no face-up state since 2026-12-08).</summary>
        private string ChooseDownedTarget()
        {
            _inDownedPose = false;
            return DownedAnimation.CrawlState;
        }

        /// <summary>
        /// Move the body by the fall clip's travel. A body an owner steps falls on the server only (P4.5, Decision 23): the
        /// server's step takes the travel, and the owner sees it with the reconcile. A body no one owns is the server's to move
        /// here. Others follow its root.
        /// </summary>
        private void OnAnimatorMove()
        {
            if (!_downedFalling || _animator == null)
            {
                return;
            }

            Vector3 delta = _animator.deltaPosition;
            delta.y = -2f * Time.deltaTime; // a body that falls off a ledge still lands
            if (Owner.IsValid)
            {
                if (IsServerInitialized && _humanoidLivingController != null)
                {
                    _humanoidLivingController.ServerAddFallMotion(delta);
                }
            }
            else if (IsServerInitialized)
            {
                if (_characterController != null && _characterController.enabled)
                {
                    _characterController.Move(delta);
                }
                else
                {
                    transform.position += new Vector3(delta.x, 0f, delta.z);
                }
            }
        }

        private void PlayDownedPose(string stateName)
        {
            _blendIntoDowned = false;
            _currentState = RagdollState.Walking;
            _inDownedPose = true;
            ToggleKinematic(true);
            ToggleAnimator(true);
            SetDownedLayerWeight(1f);
            _animator.Play(stateName, DownedAnimation.Layer, 0f);
            ToggleController(true);
            EnableAnimationDrivers();
        }

        /// <summary>Freeze the lying (or falling) pose and blend it into the get-up clip, as a ragdoll recovery does.</summary>
        private void StandUpFromDownedPose()
        {
            _inDownedPose = false;
            _downedFalling = false;
            FreezePose();
            BonesReset();
        }

        /// <summary>Hold the bones where the animator left them, with input and drivers off, ready for a bone blend.</summary>
        private void FreezePose()
        {
            ToggleController(false);
            DisableAnimationDrivers();
            ToggleAnimator(false);
        }

        private void SetDownedLayerWeight(float weight)
        {
            if (_animator != null && _animator.layerCount > DownedAnimation.Layer)
            {
                _animator.SetLayerWeight(DownedAnimation.Layer, weight);
            }
        }
    }
}
