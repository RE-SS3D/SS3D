using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Takes the twin's root motion instead of letting its Animator move it: the viewer drops it, so the twin's clips play in
    /// place and the driver moves its root.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ViewerRootMotionSink : MonoBehaviour
    {
        private Animator _animator;
        private Vector3 _travel;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
        }

        private void OnAnimatorMove()
        {
            if (_animator != null)
            {
                _travel += _animator.deltaPosition;
            }
        }

        /// <summary>The root motion since the last call, world space.</summary>
        public Vector3 Take()
        {
            Vector3 travel = _travel;
            _travel = Vector3.zero;
            return travel;
        }
    }
}
