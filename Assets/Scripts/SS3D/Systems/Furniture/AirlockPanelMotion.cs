using System.Collections;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Keeps an airlock animating off-camera while its panels move, for <see cref="AirLockOpener"/>. The solid colliders
    /// ride on the animated panels, so a culled animator leaves an open door physically shut, and a dedicated server never
    /// has a camera to un-cull it. Idle doors go back to the prefab's culling mode, because big maps hold too many of them
    /// to animate all the time.
    /// </summary>
    public sealed class AirlockPanelMotion
    {
        /// <summary>
        /// Least seconds a door keeps animating off-camera after a state change. Covers the standard open/close clip
        /// (1.08 s) plus a margin; a door with longer clips keeps animating for those.
        /// </summary>
        public const float MinSeconds = 1.5f;

        /// <summary>Margin past the longest clip before an off-camera door is culled again.</summary>
        public const float Margin = 0.2f;

        private readonly MonoBehaviour _host;
        private readonly Animator _animator;
        private readonly AnimatorCullingMode _resting;
        private readonly float _seconds;
        private Coroutine _timer;

        public AirlockPanelMotion(MonoBehaviour host, Animator animator)
        {
            _host = host;
            _animator = animator;
            _resting = animator.cullingMode;
            _seconds = SecondsFor(animator.runtimeAnimatorController);
        }

        /// <summary>True while the door animates regardless of camera visibility.</summary>
        public bool InMotion => _timer != null;

        /// <summary>How long a state change animates off-camera: the longest clip plus <see cref="Margin"/>, at least <see cref="MinSeconds"/>.</summary>
        public static float SecondsFor(RuntimeAnimatorController controller)
        {
            float longest = 0f;
            if (controller != null)
            {
                AnimationClip[] clips = controller.animationClips;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null)
                    {
                        longest = Mathf.Max(longest, clips[i].length);
                    }
                }
            }

            return Mathf.Max(MinSeconds, longest + Margin);
        }

        /// <summary>The panels started moving: animate whatever the camera sees, until they've settled.</summary>
        public void Begin()
        {
            if (!_host.isActiveAndEnabled)
            {
                return;
            }

            if (_timer != null)
            {
                _host.StopCoroutine(_timer);
            }

            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _timer = _host.StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return new WaitForSeconds(_seconds);
            _animator.cullingMode = _resting;
            _timer = null;
        }
    }
}
