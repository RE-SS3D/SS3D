using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The twin's torso twist toward a throw's or reach's target, as <c>HumanoidIkController</c> twists the game's body.</summary>
    public sealed class ViewerTwinTwist
    {
        // HumanoidIkController's throw twist (its defaults on the Human); the twin has no IK controller in the viewer.
        private const float TwinThrowMaxTwist = 70f;
        private const float TwinThrowTwistSpineShare = 0.4f;
        private const float TwinThrowTwistBlendRate = 8f;
        private const float TwinThrowTwistSmoothing = 14f;

        private static readonly int[] TwistStateHashes = BuildTwistStateHashes();

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerTwinTwist(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private float _twinThrowTwistBlend;
        private float _twinThrowTwistApplied;
        private Transform _twinSpine;
        private Transform _twinChest;

        /// <summary>The yaw the twin's torso twists toward: the last throw's or interaction's, from the feet to its target.</summary>
        internal float Yaw { get; set; }

        /// <summary>
        /// As <c>HumanoidIkController.ApplyThrowTwist</c> on the twin: while its Upper Body plays a throw or a reach, the spine
        /// and chest turn toward its yaw by whatever the body's facing leaves, up to 70°.
        /// </summary>
        internal void Apply()
        {
            if (_viewer.Twin.Animator == null || !_viewer.Twin.Body.activeSelf || _viewer.Twin.Animator.layerCount <= ViewerTwin.UpperBodyLayer)
            {
                return;
            }

            if (_twinSpine == null)
            {
                _twinSpine = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Spine);
                _twinChest = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Chest);
            }

            bool throwing = IsTwinUpperBodyIn(TwistStateHashes);
            _twinThrowTwistBlend = Mathf.MoveTowards(_twinThrowTwistBlend, throwing ? 1f : 0f, Time.deltaTime * TwinThrowTwistBlendRate);
            if (_twinThrowTwistBlend <= 0.001f || _twinSpine == null || _twinChest == null)
            {
                _twinThrowTwistApplied = 0f;
                return;
            }

            float target = ThrowTwistLayer.ThrowTwistTarget(_viewer.Twin.Body.transform.eulerAngles.y, Yaw, TwinThrowMaxTwist, _twinThrowTwistBlend);
            _twinThrowTwistApplied = Mathf.Lerp(_twinThrowTwistApplied, target, 1f - Mathf.Exp(-TwinThrowTwistSmoothing * Time.deltaTime));
            _twinSpine.rotation = Quaternion.AngleAxis(_twinThrowTwistApplied * TwinThrowTwistSpineShare, Vector3.up) * _twinSpine.rotation;
            _twinChest.rotation = Quaternion.AngleAxis(_twinThrowTwistApplied * (1f - TwinThrowTwistSpineShare), Vector3.up) * _twinChest.rotation;
        }

        /// <summary>The twin's throw twist this frame, degrees.</summary>
        public float TwinThrowTwist => _twinThrowTwistApplied;

        private bool IsTwinUpperBodyIn(int[] stateHashes)
        {
            int current = _viewer.Twin.Animator.GetCurrentAnimatorStateInfo(ViewerTwin.UpperBodyLayer).shortNameHash;
            int next = _viewer.Twin.Animator.IsInTransition(ViewerTwin.UpperBodyLayer) ? _viewer.Twin.Animator.GetNextAnimatorStateInfo(ViewerTwin.UpperBodyLayer).shortNameHash : 0;
            return System.Array.IndexOf(stateHashes, current) >= 0 || System.Array.IndexOf(stateHashes, next) >= 0;
        }

        /// <summary>The Upper Body states the game's throw twist turns the torso in: both throws, and the reaches with their returns.</summary>
        private static int[] BuildTwistStateHashes()
        {
            List<int> hashes = new();
            foreach (ThrowAnimation.Clip clip in ThrowAnimation.Variants)
            {
                hashes.Add(Animator.StringToHash(clip.StateName));
            }

            foreach (InteractionAnimation.Clip clip in InteractionAnimation.All)
            {
                if (!clip.FullBody)
                {
                    hashes.Add(Animator.StringToHash(clip.StateName));
                    if (clip.HasReturn)
                    {
                        hashes.Add(Animator.StringToHash(clip.ReturnStateName));
                    }
                }
            }

            return hashes.ToArray();
        }
    }
}
