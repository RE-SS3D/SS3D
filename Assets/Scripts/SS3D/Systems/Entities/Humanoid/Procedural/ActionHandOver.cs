using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Smooths over an action that ends in a single frame because another took its place (a throw over a swing, anything over a
    /// throw or a floor bend), where the new one does not blend in from its pose. The difference between the pose last shown and
    /// the new one, measured when it changes, fades out on top of the live pose, as <see cref="GameBodyGunSwitch"/> does for the guns.
    /// Applied and kept at one place in the frame, before the head, the hits and the hold poses, which go on over it.
    /// </summary>
    internal sealed class ActionHandOver
    {
        /// <summary>Seconds the old pose takes to go: over before a throw lets go or a swing lands.</summary>
        private const float Seconds = 0.15f;

        private Quaternion[] _shown;
        private Quaternion[] _offset;
        private Vector3 _shownHips;
        private Quaternion _shownHipsRotation = Quaternion.identity;
        private Vector3 _hipsOffset;
        private Quaternion _hipsRotationOffset = Quaternion.identity;
        private bool _hasShown;
        private bool _starts;
        private bool _fading;
        private float _elapsed;

        /// <summary>The playing action is dropped this frame.</summary>
        public void Start() => _starts = true;

        /// <summary>
        /// Once the actions have posed the body: fades out what is left of a dropped one, and keeps the pose while one is
        /// <paramref name="playing"/>, to fade from when it is dropped.
        /// </summary>
        public void Apply(ProceduralFrame frame, bool playing, float dt)
        {
            bool starts = _starts && _hasShown;
            _starts = false;
            if (!starts && !_fading && !playing)
            {
                _hasShown = false;
                return;
            }

            ProceduralRig rig = frame.Rig;
            frame.Bones.Ensure(rig);
            Transform[] bones = frame.Bones.Whole;
            _shown ??= new Quaternion[bones.Length];
            _offset ??= new Quaternion[bones.Length];
            if (starts)
            {
                Measure(rig, bones);
            }

            if (_fading)
            {
                _elapsed += dt;
                float remaining = 1f - ProceduralMath.SmoothStep(0f, Seconds, _elapsed);
                _fading = remaining > 0f;
                Fade(frame.Root, rig, bones, remaining);
            }

            for (int b = 0; b < bones.Length; b++)
            {
                _shown[b] = bones[b].localRotation;
            }

            _shownHips = rig.ToRootSpace(rig.Hips.position);
            _shownHipsRotation = rig.ToRootSpace(rig.Hips.rotation);
            _hasShown = true;
        }

        private void Measure(ProceduralRig rig, Transform[] bones)
        {
            for (int b = 0; b < bones.Length; b++)
            {
                _offset[b] = _shown[b] * Quaternion.Inverse(bones[b].localRotation);
            }

            _hipsOffset = _shownHips - rig.ToRootSpace(rig.Hips.position);
            _hipsRotationOffset = _shownHipsRotation * Quaternion.Inverse(rig.ToRootSpace(rig.Hips.rotation));
            _elapsed = 0f;
            _fading = true;
        }

        private void Fade(Transform root, ProceduralRig rig, Transform[] bones, float remaining)
        {
            Vector3 hips = rig.ToRootSpace(rig.Hips.position) + (_hipsOffset * remaining);
            Quaternion turn = Quaternion.Slerp(Quaternion.identity, _hipsRotationOffset, remaining) * rig.ToRootSpace(rig.Hips.rotation);
            rig.Hips.SetPositionAndRotation(root.position + (root.rotation * hips), root.rotation * turn);
            for (int b = 0; b < bones.Length; b++)
            {
                bones[b].localRotation = Quaternion.Slerp(Quaternion.identity, _offset[b], remaining) * bones[b].localRotation;
            }
        }
    }
}
