using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Downed presentation (health.md §4), on the Full Body Override layer (<see cref="DownedAnimation"/>). A standing body
    /// falls as a ragdoll, Collapsed until it settles (<see cref="DownedRagdollFall"/>), then blends straight in as a body
    /// already on the floor (Critical, a knockdown) does. It lies on its belly whichever way it landed, still or crawling.
    /// Leaving Downed stands up with the get-up for its facing.
    /// </summary>
    public partial class Ragdoll
    {
        /// <summary>A standing body goes Downed through a ragdoll fall.</summary>
        [SerializeField]
        private DownedRagdollFall _downedFall = new();

        /// <summary>The running bone blend ends in a Downed state rather than a get-up.</summary>
        private bool _blendIntoDowned;
        /// <summary>The animator holds the body in a lying state; leaving Downed has to stand up from it.</summary>
        private bool _inDownedPose;

        /// <summary>Downed, but still falling or blending into the lying pose: hands and movement wait for it.</summary>
        public bool IsFallingDowned => IsDowned && _currentState != RagdollState.Walking;

        /// <summary>Server: ragdolling on the way to Downed. It reads Collapsed, but lies down Downed unless another state is written.</summary>
        public bool IsRagdollingIntoDowned => _downedFall.Falling;

        private void EnterDowned(bool snap)
        {
            switch (_currentState)
            {
                case RagdollState.Walking:
                    if (_inDownedPose)
                    {
                        return;
                    }

                    if (snap)
                    {
                        PlayDownedPose(DownedAnimation.CrawlState);
                        return;
                    }

                    // Standing, not through the server's ragdoll fall: blend into lying from the current pose.
                    FreezePose();
                    BonesReset(intoDowned: true);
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

        /// <summary>The lying state the blend ends in: on the belly, whichever way the body landed (no face-up state since 2026-12-08).</summary>
        private string ChooseDownedTarget()
        {
            _inDownedPose = false;
            return DownedAnimation.CrawlState;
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

        /// <summary>Freeze the lying pose and blend it into the get-up clip, as a ragdoll recovery does.</summary>
        private void StandUpFromDownedPose()
        {
            _inDownedPose = false;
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
