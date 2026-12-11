using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The bones one part of a gesture turns on top of the animation. Where nothing posed a bone again since the last
    /// time (a body posed less often than it is drawn), <see cref="Begin"/> puts the animation's pose back first, so the
    /// turns never build up; <see cref="Release"/> does the same once when the gesture lets go.
    /// </summary>
    internal sealed class BoneSet
    {
        private readonly Transform[] _bones;
        private readonly Pose[] _animated;
        private readonly Pose[] _written;
        private bool _hasWritten;

        public BoneSet(List<Transform> bones)
        {
            _bones = bones.ToArray();
            _animated = new Pose[_bones.Length];
            _written = new Pose[_bones.Length];
        }

        /// <summary>The set was written since it was last put back.</summary>
        public bool Dirty { get; private set; }

        public void Begin()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
                if (_hasWritten && position == _written[i].position && rotation == _written[i].rotation)
                {
                    _bones[i].SetLocalPositionAndRotation(_animated[i].position, _animated[i].rotation);
                }
                else
                {
                    _animated[i] = new Pose(position, rotation);
                }
            }
        }

        /// <summary>Keeps <paramref name="weight"/> (0 to 1) of what was turned since <see cref="Begin"/>, over the animation's pose.</summary>
        public void Blend(float weight)
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = Quaternion.Slerp(_animated[i].rotation, _bones[i].localRotation, weight);
            }
        }

        public void End()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
                _written[i] = new Pose(position, rotation);
            }

            _hasWritten = true;
            Dirty = true;
        }

        public void Release()
        {
            if (!Dirty)
            {
                return;
            }

            Begin();
            _hasWritten = false;
            Dirty = false;
        }
    }
}
