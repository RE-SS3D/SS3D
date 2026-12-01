using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Takes the twin's root motion instead of letting its Animator move it, as <c>Ragdoll.OnAnimatorMove</c> does: the viewer
    /// applies a Downed fall's share and drops the rest (the twin's other clips play in place). Also what the capture reads a
    /// fall's travel from.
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
