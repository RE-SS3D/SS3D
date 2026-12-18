using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// One arm's keys read off the body, for a clip made in code: its maker poses the arm on the rig and records it at each key's
    /// time. <see cref="ToArm"/> gives the clip's arm and puts the bones back as they were.
    /// </summary>
    internal sealed class ViewerArmRecorder
    {
        private readonly bool _left;
        private readonly float _scale;
        private readonly Transform _anchor;
        // The bones the arm's turn tracks key: all of them but the upper arm and forearm, which the wrist's and elbow's points turn.
        private readonly List<Transform> _bones = new();
        private readonly List<Transform> _posed = new();
        private readonly List<Quaternion> _before = new();
        private readonly List<ActionClipPose> _poses = new();
        private Vector3 _pivot;

        internal ViewerArmRecorder(ProceduralRig rig, bool left, IEnumerable<Transform> turned)
        {
            _left = left;
            _scale = rig.BodyScale;
            Chain = left ? rig.ArmLeft : rig.ArmRight;
            Transform shoulder = left ? rig.ShoulderLeft : rig.ShoulderRight;
            Transform armRoot = shoulder != null ? shoulder : Chain.Upper;
            _anchor = armRoot.parent;
            if (shoulder != null)
            {
                _bones.Add(shoulder);
            }

            _bones.Add(Chain.End);
            foreach (Transform bone in turned)
            {
                if (bone != null && bone != Chain.Upper && bone != Chain.Lower && bone.IsChildOf(armRoot) && !_bones.Contains(bone))
                {
                    _bones.Add(bone);
                }
            }

            _posed.AddRange(_bones);
            _posed.Add(Chain.Upper);
            _posed.Add(Chain.Lower);
            foreach (Transform bone in _posed)
            {
                _before.Add(bone.localRotation);
            }
        }

        internal TwoBoneChain Chain { get; }

        /// <summary>The arm as it was before the first key.</summary>
        internal void Reset()
        {
            for (int i = 0; i < _posed.Count; i++)
            {
                _posed[i].localRotation = _before[i];
            }
        }

        /// <summary>Keys the arm as it is now at <paramref name="time"/> (in order).</summary>
        internal void Key(float time)
        {
            Quaternion toAnchor = Quaternion.Inverse(_anchor.rotation);
            Quaternion[] rotations = new Quaternion[_bones.Count];
            for (int b = 0; b < rotations.Length; b++)
            {
                rotations[b] = _bones[b].localRotation;
            }

            _pivot += toAnchor * (Chain.Upper.position - _anchor.position) / _scale;
            _poses.Add(new ActionClipPose
            {
                Time = time,
                Hand = toAnchor * (Chain.End.position - _anchor.position) / _scale,
                Elbow = toAnchor * (Chain.Lower.position - _anchor.position) / _scale,
                Rotations = rotations,
                Ease = ActionClipEase.Ease,
            });
        }

        internal ActionClipArm ToArm()
        {
            Vector3 pivot = _pivot / _poses.Count;
            Vector3 reach = Vector3.zero;
            foreach (ActionClipPose pose in _poses)
            {
                reach += pose.Hand - pivot;
            }

            reach = reach.sqrMagnitude > 1e-8f ? reach.normalized : Vector3.forward;
            for (int i = 0; i < _poses.Count; i++)
            {
                ActionClipPose pose = _poses[i];
                ActionClipElbow.TrySide(pose.Elbow, pose.Hand, pivot, reach, out Vector3 side);
                pose.Elbow = ActionClipElbow.Aim(side, pose.Hand, pivot, reach);
                _poses[i] = pose;
            }

            string[] names = new string[_bones.Count];
            for (int b = 0; b < names.Length; b++)
            {
                names[b] = _bones[b].name;
            }

            Reset();
            return ActionClipArm.FromPoses(_left, names, _poses, pivot, reach);
        }
    }
}
