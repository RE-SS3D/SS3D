using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The body with nothing to stand on: its legs hang under the hips in the stance's own shape, and no foot is placed; the rest
    /// poses as on the deck. As it lifts off or lands, the whole body crosses over from how it was held, wherever in a step that was:
    /// the gait stops and starts afresh at once. The bobbing is <see cref="FloatBob"/>'s, over the finished pose.
    /// </summary>
    internal sealed class FloatPose
    {
        /// <summary>Seconds the body takes to go limp, or to reach for the deck again.</summary>
        private const float CrossSeconds = 0.4f;

        private Transform[] _legs;
        private Quaternion[] _hang;
        private Transform[] _bones;
        private Quaternion[] _shown;
        private Quaternion[] _from;
        private Vector3 _shownHips;
        private Vector3 _fromHips;
        private Quaternion _shownHipsRotation = Quaternion.identity;
        private Quaternion _fromHipsRotation = Quaternion.identity;
        private float _crossed = 1f;
        private bool _floating;
        private bool _hasShown;

        /// <summary>The body lifts off or lands now: it poses every frame meanwhile.</summary>
        public bool Moving => _crossed < 1f;

        /// <summary>Something else had the bones (a ragdoll): the next pose crosses over from nothing.</summary>
        public void Forget() => _hasShown = false;

        /// <summary>Keeps the stance's legs, before the feet are placed and the legs bent to them.</summary>
        public void KeepStance(ProceduralFrame frame)
        {
            Ensure(frame);
            for (int i = 0; i < _legs.Length; i++)
            {
                _hang[i] = _legs[i].localRotation;
            }
        }

        /// <summary>Over the body posed on its feet: the legs hanging while it floats, everything crossing over as that changes.</summary>
        public void Apply(ProceduralFrame frame, float dt)
        {
            bool floating = frame.State.Floating;
            for (int i = 0; floating && i < _legs.Length; i++)
            {
                _legs[i].localRotation = _hang[i];
            }

            if (!_hasShown)
            {
                _crossed = 1f;
            }
            else if (floating != _floating)
            {
                System.Array.Copy(_shown, _from, _shown.Length);
                _fromHips = _shownHips;
                _fromHipsRotation = _shownHipsRotation;
                _crossed = 0f;
            }

            _floating = floating;
            _hasShown = true;
            _crossed = Mathf.MoveTowards(_crossed, 1f, dt / CrossSeconds);
            if (_crossed < 1f)
            {
                Cross(frame, ProceduralMath.SmoothStep(0f, 1f, _crossed));
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                _shown[i] = _bones[i].localRotation;
            }

            _shownHips = frame.Rig.ToRootSpace(frame.Rig.Hips.position);
            _shownHipsRotation = frame.Rig.ToRootSpace(frame.Rig.Hips.rotation);
        }

        private void Cross(ProceduralFrame frame, float share)
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = Quaternion.Slerp(_from[i], _bones[i].localRotation, share);
            }

            // Against the root, so the body keeps drifting, and turning, as it crosses over.
            Transform root = frame.Root;
            Transform hips = frame.Rig.Hips;
            Vector3 position = Vector3.Lerp(_fromHips, frame.Rig.ToRootSpace(hips.position), share);
            Quaternion rotation = Quaternion.Slerp(_fromHipsRotation, frame.Rig.ToRootSpace(hips.rotation), share);
            hips.SetPositionAndRotation(root.position + (root.rotation * position), root.rotation * rotation);
        }

        private void Ensure(ProceduralFrame frame)
        {
            if (_bones != null)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            frame.Bones.Ensure(rig);
            _bones = frame.Bones.Whole;
            _legs = new[]
            {
                rig.LegLeft.Upper, rig.LegLeft.Lower, rig.LegLeft.End, rig.ToesLeft,
                rig.LegRight.Upper, rig.LegRight.Lower, rig.LegRight.End, rig.ToesRight,
            };
            _hang = new Quaternion[_legs.Length];
            _shown = new Quaternion[_bones.Length];
            _from = new Quaternion[_bones.Length];
        }
    }
}
