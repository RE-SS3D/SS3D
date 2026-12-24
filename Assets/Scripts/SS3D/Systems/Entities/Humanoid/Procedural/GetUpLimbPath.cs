using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Where the end of a limb is in root space, which way its middle joint bends, and its toes' turn (a foot).</summary>
    internal struct GetUpLimbPose
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Quaternion Toes;
        public Vector3 Pole;
    }

    /// <summary>One move of a limb's end: when, and how far it swings off the straight line on the way (up, or out round the body).</summary>
    internal readonly struct GetUpMove
    {
        private readonly float _from;
        private readonly float _to;
        private readonly Vector3 _swing;

        public GetUpMove(float from, float to, float lift)
            : this(from, to, Vector3.up * lift)
        {
        }

        public GetUpMove(float from, float to, Vector3 swing)
        {
            _from = from;
            _to = to;
            _swing = swing;
        }

        /// <summary>Carries <paramref name="pose"/> toward <paramref name="target"/>, which may itself be moving.</summary>
        public void Carry(ref GetUpLimbPose pose, in GetUpLimbPose target, float time)
        {
            float t = GetUpCurve.Reach(_from, _to, time);
            if (t <= 0f)
            {
                return;
            }

            // The swing peaks half way and is flat at both ends, so the limb leaves and lands softly.
            float swing = 16f * t * t * (1f - t) * (1f - t);
            pose.Position = Vector3.Lerp(pose.Position, target.Position, t) + (_swing * swing);
            pose.Rotation = Quaternion.Slerp(pose.Rotation, target.Rotation, t);
            pose.Toes = Quaternion.Slerp(pose.Toes, target.Toes, t);
            pose.Pole = Vector3.Lerp(pose.Pole, target.Pole, t);
        }
    }
}
