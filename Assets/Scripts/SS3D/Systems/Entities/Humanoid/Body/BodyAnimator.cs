using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The one writer of a body's <see cref="Animator"/> being on and of its layer weights (contributor-scale debt F4), on
    /// every peer. Whoever needs the Animator to stop posing holds a reason (<see cref="SuppressPosing"/>) and takes only that
    /// one back; it poses while none stands. A layer's weight is what its driver last asked for, except while one state alone
    /// shows for a get-up (<see cref="SampleStart"/>), and what was asked for comes back after it.
    /// Added on first use (<see cref="Of"/>), not in the prefab.
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class BodyAnimator : MonoBehaviour
    {
        /// <summary>Why the Animator doesn't pose the bones.</summary>
        [Flags]
        public enum Suppression : byte
        {
            None = 0,

            /// <summary>The ragdoll has them, or blends them into the get-up or the Downed clip.</summary>
            Fallen = 1 << 0,

            /// <summary>The procedural body draws them all itself.</summary>
            DrawnProcedurally = 1 << 1,

            /// <summary>A skeleton is never animated: it is posed as its person was, then falls.</summary>
            Skeleton = 1 << 2,
        }

        /// <summary>Why the full body layer covers the others.</summary>
        [Flags]
        public enum FullBody : byte
        {
            None = 0,

            /// <summary>The ragdoll laid the body down in the Downed clip (<see cref="DownedAnimation"/>).</summary>
            Lying = 1 << 0,
            Seated = 1 << 1,
        }

        private const int NoLayer = -1;

        private Animator _animator;
        private Suppression _suppressed;
        private FullBody _fullBody;
        private float[] _wanted = Array.Empty<float>();

        /// <summary>The layer that shows alone, over what the drivers asked for.</summary>
        private int _shownAlone = NoLayer;

        /// <summary>The owner of <paramref name="animator"/>.</summary>
        public static BodyAnimator Of(Animator animator)
        {
            if (!animator.TryGetComponent(out BodyAnimator owner))
            {
                owner = animator.gameObject.AddComponent<BodyAnimator>();
            }

            // Not in Awake: an inactive body has none yet.
            owner._animator = animator;
            return owner;
        }

        /// <summary>Holds or takes back one reason for the Animator not to pose the bones.</summary>
        public void SuppressPosing(Suppression reason, bool held)
        {
            _suppressed = held ? _suppressed | reason : _suppressed & ~reason;
            bool poses = _suppressed == Suppression.None;
            if (_animator.enabled != poses)
            {
                _animator.enabled = poses;
            }
        }

        /// <summary>Asks for the full body layer, or takes that back; it covers the others while anyone asks.</summary>
        public void ShowFullBody(FullBody reason, bool held)
        {
            _fullBody = held ? _fullBody | reason : _fullBody & ~reason;
            SetLayerWeight(DownedAnimation.Layer, _fullBody == FullBody.None ? 0f : 1f);
        }

        /// <summary>The weight a layer's driver wants. It waits while another layer shows alone; a controller without the layer ignores it.</summary>
        public void SetLayerWeight(int layer, float weight)
        {
            ReadLayers();
            if (layer < 0 || layer >= _wanted.Length)
            {
                return;
            }

            _wanted[layer] = weight;
            if (_shownAlone == NoLayer)
            {
                _animator.SetLayerWeight(layer, weight);
            }
        }

        public void Play(string stateName, int layer) => _animator.Play(stateName, layer, 0f);

        /// <summary>
        /// Puts the bones in <paramref name="stateName"/>'s first frame, its layer alone weighted so that no other pose mixes
        /// in. The layer shows alone until <see cref="ShowAllLayers"/>.
        /// </summary>
        public void SampleStart(string stateName, int layer)
        {
            ReadLayers();
            _shownAlone = layer;
            bool posed = _animator.enabled;
            _animator.enabled = true;
            for (int other = 1; other < _wanted.Length; other++)
            {
                _animator.SetLayerWeight(other, other == layer ? 1f : 0f);
            }

            Play(stateName, layer);
            _animator.Update(0f);
            _animator.enabled = posed;
        }

        /// <summary>Back to the weights the drivers want.</summary>
        public void ShowAllLayers()
        {
            if (_shownAlone == NoLayer)
            {
                return;
            }

            _shownAlone = NoLayer;
            for (int layer = 1; layer < _wanted.Length; layer++)
            {
                _animator.SetLayerWeight(layer, _wanted[layer]);
            }
        }

        /// <summary>Starts from the controller's own weights, again when it is swapped for one with other layers.</summary>
        private void ReadLayers()
        {
            if (_wanted.Length == _animator.layerCount)
            {
                return;
            }

            _wanted = new float[_animator.layerCount];
            for (int layer = 0; layer < _wanted.Length; layer++)
            {
                _wanted[layer] = _animator.GetLayerWeight(layer);
            }
        }
    }
}
