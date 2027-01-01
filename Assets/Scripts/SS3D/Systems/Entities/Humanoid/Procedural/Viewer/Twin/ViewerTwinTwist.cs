using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The twin's torso twist toward a throw's or reach's target: the game's own (<see cref="ThrowTwist"/>), on the twin's bones.</summary>
    public sealed class ViewerTwinTwist
    {
        private readonly ProceduralAnimationViewer _viewer;
        private readonly ThrowTwist _twist = new();
        private Transform _spine;
        private Transform _chest;

        internal ViewerTwinTwist(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        /// <summary>The twin's throw twist this frame, degrees.</summary>
        public float TwinThrowTwist => _twist.Applied;

        /// <summary>The yaw the twin's torso twists toward: the last throw's or interaction's, from the feet to its target.</summary>
        internal float Yaw { get; set; }

        internal void Apply()
        {
            if (_viewer.Twin.Animator == null || !_viewer.Twin.Body.activeSelf || _viewer.Twin.Animator.layerCount <= ViewerTwin.UpperBodyLayer)
            {
                return;
            }

            if (_spine == null)
            {
                _spine = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Spine);
                _chest = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Chest);
            }

            _twist.Apply(_viewer.Human.Ik.ThrowTwistTuning, _spine, _chest, _viewer.Twin.Body.transform.eulerAngles.y, Yaw, IsUpperBodyIn(ThrowTwist.StateHashes),
                Time.deltaTime);
        }

        private bool IsUpperBodyIn(int[] stateHashes)
        {
            Animator animator = _viewer.Twin.Animator;
            int current = animator.GetCurrentAnimatorStateInfo(ViewerTwin.UpperBodyLayer).shortNameHash;
            int next = animator.IsInTransition(ViewerTwin.UpperBodyLayer) ? animator.GetNextAnimatorStateInfo(ViewerTwin.UpperBodyLayer).shortNameHash : 0;
            return System.Array.IndexOf(stateHashes, current) >= 0 || System.Array.IndexOf(stateHashes, next) >= 0;
        }
    }
}
