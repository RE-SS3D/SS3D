using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The Animator's pose under a procedural body in the game (Phase 5, decision 48): read off the bones after the Animator
    /// has written them and before the procedural layers do, then laid back over the procedural result by the share the
    /// procedural body does not cover yet, so a state it does not draw shows the Animator's pose and a change fades.
    /// </summary>
    internal sealed class AnimatorUnderlay
    {
        private Transform[] _bones;
        private Transform _hips;
        private Quaternion[] _rotations;
        private Vector3[] _positions;
        private Vector3 _hipsPosition;
        private Quaternion _hipsRotation = Quaternion.identity;

        /// <summary>Reads the pose the bones hold now (the Animator's, this frame).</summary>
        public void Capture(Transform[] bones, Transform hips)
        {
            if (_bones != bones)
            {
                _bones = bones;
                _rotations = new Quaternion[bones.Length];
                _positions = new Vector3[bones.Length];
            }

            for (int b = 0; b < bones.Length; b++)
            {
                bones[b].GetLocalPositionAndRotation(out _positions[b], out _rotations[b]);
            }

            _hips = hips;
            hips.GetPositionAndRotation(out _hipsPosition, out _hipsRotation);
        }

        /// <summary>
        /// Puts the captured pose back on <paramref name="limb"/> and every bone under it, whole: one limb shows the Animator's
        /// pose while the rest stays procedural (a hovering body's legs take the floating clip's).
        /// </summary>
        public void Restore(Transform limb)
        {
            if (_bones == null || limb == null)
            {
                return;
            }

            for (int b = 0; b < _bones.Length; b++)
            {
                Transform bone = _bones[b];
                if (bone == limb || bone.IsChildOf(limb))
                {
                    bone.SetLocalPositionAndRotation(_positions[b], _rotations[b]);
                }
            }
        }

        /// <summary>
        /// Lays the captured pose back over the bones, <paramref name="share"/> of the way (1: the Animator's pose alone), then
        /// the legs of <paramref name="hovering"/> whole: a body hovering on a jetpack keeps the floating clip's legs.
        /// </summary>
        public void Blend(float share, ProceduralRig hovering = null)
        {
            if (hovering != null)
            {
                Restore(hovering.LegLeft.Upper);
                Restore(hovering.LegRight.Upper);
            }

            if (share <= 0f || _bones == null)
            {
                return;
            }

            for (int b = 0; b < _bones.Length; b++)
            {
                Transform bone = _bones[b];
                bone.GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
                bone.SetLocalPositionAndRotation(Vector3.Lerp(position, _positions[b], share), Quaternion.Slerp(rotation, _rotations[b], share));
            }

            _hips.GetPositionAndRotation(out Vector3 hipsPosition, out Quaternion hipsRotation);
            _hips.SetPositionAndRotation(Vector3.Lerp(hipsPosition, _hipsPosition, share), Quaternion.Slerp(hipsRotation, _hipsRotation, share));
        }
    }
}
