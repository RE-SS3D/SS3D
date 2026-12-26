using System;
using System.Collections;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Keeps an airlock animating off-camera while its panels move, for <see cref="AirLockOpener"/>. The solid colliders
    /// ride on the animated panels, so a culled animator leaves an open door physically shut, and a dedicated server never
    /// has a camera to un-cull it. A door that has settled puts its animator to sleep until the next <see cref="Begin"/>:
    /// culled or not, every enabled animator costs each frame, and big maps hold hundreds in their doors.
    /// </summary>
    public sealed class AirlockPanelMotion
    {
        /// <summary>
        /// Least seconds a door keeps animating off-camera after a state change. Covers the standard open/close clip
        /// (1.08 s) plus a margin; a door with longer clips keeps animating for those.
        /// </summary>
        public const float MinSeconds = 1.5f;

        /// <summary>Margin past the longest clip before the door counts as settled.</summary>
        public const float Margin = 0.2f;

        /// <summary>Seconds the leaves take to turn round: the opening isn't quite the closing backward on every door, and would jump.</summary>
        private const float TurnSeconds = 0.12f;

        private const string Opening = "Opening";
        private const string Closing = "Closing";

        private readonly MonoBehaviour _host;
        private readonly Animator _animator;
        private readonly AnimatorCullingMode _resting;
        private readonly float _seconds;
        private readonly Action _settled;
        private Coroutine _timer;
        private bool _moves;

        /// <param name="settled">Called each time the panels have come to rest.</param>
        public AirlockPanelMotion(MonoBehaviour host, Animator animator, Action settled = null)
        {
            _settled = settled;
            _host = host;
            _animator = animator;
            _resting = animator.cullingMode;
            // Asleep, it must remember its state and parameters, or it wakes up in the default one.
            animator.keepAnimatorStateOnDisable = true;
            _seconds = SecondsFor(animator.runtimeAnimatorController);
        }

        /// <summary>True while the panels move, camera or no camera.</summary>
        public bool InMotion => _timer != null && _moves;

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

        /// <summary>
        /// The panels start moving: animate whatever the camera sees, until they've settled. Call it before setting the
        /// animator's state, which may be asleep. A door just spawned that is already as it should be has
        /// <paramref name="moves"/> false: its animator gets the same time to settle, but it isn't <see cref="InMotion"/>.
        /// </summary>
        public void Begin(bool moves = true)
        {
            _moves = moves;
            _animator.enabled = true;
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

        /// <summary>
        /// Caught shutting, the leaves open again from where they are. The controller would first shut them all the way, onto
        /// whatever stopped them.
        /// </summary>
        public void OpenFromHere()
        {
            AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
            if (state.IsName(Closing) && _animator.HasState(0, Animator.StringToHash(Opening)))
            {
                // The turn must be over before the opening ends: a clip that ends inside it misses its exit and plays again,
                // which shuts the leaves.
                float turn = TurnSeconds / Mathf.Max(state.length, TurnSeconds);
                _animator.CrossFade(Opening, turn, 0, Mathf.Clamp(1f - state.normalizedTime, 0f, 1f - (1.5f * turn)));
            }
        }

        private IEnumerator Run()
        {
            yield return new WaitForSeconds(_seconds);
            _animator.cullingMode = _resting;
            _animator.enabled = false;
            _timer = null;
            _settled?.Invoke();
        }
    }
}
