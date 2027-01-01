using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>One arm of <see cref="HumanoidEmoteGesture"/>: its bones, and putting the wrist, elbow and hand where a gesture wants them.</summary>
    internal sealed class EmoteArm
    {
        /// <summary>How far an empty hand's fingers go to the avatar's open hand.</summary>
        private const float FingersOpen = 0.95f;

        private static readonly string[] FingerNames = { "thumb", "index", "middle", "ring" };

        private readonly List<Transform> _fingers = new();
        private readonly List<Quaternion> _openFingers = new();
        private TwoBoneChain _chain;
        private Transform _middleKnuckle;
        private Transform _indexKnuckle;
        private Transform _outerKnuckle;

        public EmoteArm(HandSide side)
        {
            Side = side;
            Sign = PointRules.SideSign(side);
        }

        public HandSide Side { get; }

        /// <summary>1 on the right, -1 on the left.</summary>
        public float Sign { get; }

        public BoneSet Bones { get; private set; }
        public Transform Shoulder { get; private set; }
        public Transform Upper => _chain.Upper;
        public Transform Hand => _chain.End;
        public float Length => _chain.Length;
        public float PalmLength => Vector3.Distance(_chain.End.position, _middleKnuckle.position);
        public bool IsBound => _chain != null;

        /// <summary>How the shoulder, elbow and wrist are turned now, to <see cref="Ease"/> from.</summary>
        public (Quaternion Upper, Quaternion Lower, Quaternion Hand) Joints =>
            (_chain.Upper.localRotation, _chain.Lower.localRotation, _chain.End.localRotation);

        /// <summary>Keeps <paramref name="share"/> (0 to 1) of what the joints turned since <paramref name="from"/>.</summary>
        public void Ease((Quaternion Upper, Quaternion Lower, Quaternion Hand) from, float share)
        {
            _chain.Upper.localRotation = Quaternion.Slerp(from.Upper, _chain.Upper.localRotation, share);
            _chain.Lower.localRotation = Quaternion.Slerp(from.Lower, _chain.Lower.localRotation, share);
            _chain.End.localRotation = Quaternion.Slerp(from.Hand, _chain.End.localRotation, share);
        }

        /// <summary>Moves the hand to where it was, from the pose the arm is in.</summary>
        public void PutBack(Vector3 wrist, Quaternion hand)
        {
            _chain.Shift(wrist);
            _chain.End.rotation = hand;
        }

        /// <summary>Finds the arm's bones and how its elbow bends, from the avatar's rest pose and not from whatever the body does now.</summary>
        public void Bind(Animator animator, Transform body, Dictionary<string, Quaternion> rest)
        {
            bool left = Side == HandSide.Left;
            Shoulder = animator.GetBoneTransform(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
            Transform upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            Transform lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            _middleKnuckle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            _indexKnuckle = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            _outerKnuckle = animator.GetBoneTransform(left ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal);
            if (Shoulder == null || upper == null || lower == null || hand == null || _middleKnuckle == null || _indexKnuckle == null
                || _outerKnuckle == null)
            {
                return;
            }

            _chain = AtRest(hand, body, rest, () => new TwoBoneChain(upper, lower, hand, -body.forward));
            List<Transform> bones = new() { upper, lower, hand };
            foreach (Transform bone in hand.GetComponentsInChildren<Transform>())
            {
                if (IsFinger(bone.name) && rest.TryGetValue(bone.name, out Quaternion open))
                {
                    _fingers.Add(bone);
                    _openFingers.Add(open);
                    bones.Add(bone);
                }
            }

            Bones = new BoneSet(bones);
        }

        private bool IsFinger(string boneName)
        {
            foreach (string finger in FingerNames)
            {
                for (int joint = 1; joint <= HumanoidBoneNames.FingerJoints; joint++)
                {
                    if (boneName == HumanoidBoneNames.FingerJoint(finger, joint, Side == HandSide.Left))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>The bone's rotation from the body's, in the avatar's rest pose.</summary>
        public static Quaternion RestRotation(Transform bone, Transform body, Dictionary<string, Quaternion> rest)
        {
            Quaternion rotation = Quaternion.identity;
            for (Transform at = bone; at != null && at != body; at = at.parent)
            {
                rotation = (rest.TryGetValue(at.name, out Quaternion local) ? local : at.localRotation) * rotation;
            }

            return rotation;
        }

        /// <summary>Reads something off the bones from <paramref name="tip"/> up to the body as the rest pose has them, then puts them back.</summary>
        private static T AtRest<T>(Transform tip, Transform body, Dictionary<string, Quaternion> rest, System.Func<T> read)
        {
            List<(Transform Bone, Quaternion Now)> moved = new();
            for (Transform at = tip; at != null && at != body; at = at.parent)
            {
                if (rest.TryGetValue(at.name, out Quaternion local))
                {
                    moved.Add((at, at.localRotation));
                    at.localRotation = local;
                }
            }

            T result = read();
            foreach ((Transform bone, Quaternion now) in moved)
            {
                bone.localRotation = now;
            }

            return result;
        }

        /// <summary>
        /// Puts the wrist at <paramref name="wrist"/> with the elbow toward <paramref name="elbow"/>, and turns the hand so its
        /// fingers go along <paramref name="fingers"/> with the palm toward <paramref name="palm"/>. All in the world.
        /// </summary>
        public void Reach(Vector3 wrist, Vector3 elbow, Vector3 fingers, Vector3 palm, float forearmRollShare, float maxForearmRoll)
        {
            _chain.Solve(wrist, elbow);

            Transform lower = _chain.Lower;
            Transform hand = _chain.End;
            Vector3 along = (hand.position - lower.position).normalized;
            float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(Palm(), along), Vector3.ProjectOnPlane(palm, along), along);
            lower.rotation = Quaternion.AngleAxis(Mathf.Clamp(roll * forearmRollShare, -maxForearmRoll, maxForearmRoll), along) * lower.rotation;

            Quaternion now = Quaternion.LookRotation(_middleKnuckle.position - hand.position, Palm());
            Quaternion want = Quaternion.LookRotation(fingers, palm);
            hand.rotation = want * Quaternion.Inverse(now) * hand.rotation;
        }

        /// <summary>The way the palm faces, from the line of the knuckles.</summary>
        private Vector3 Palm() => Vector3.Cross(_middleKnuckle.position - _chain.End.position,
            _indexKnuckle.position - _outerKnuckle.position).normalized * Sign;

        /// <summary>Straightens the fingers to the avatar's open hand.</summary>
        public void OpenFingers()
        {
            for (int i = 0; i < _fingers.Count; i++)
            {
                _fingers[i].localRotation = Quaternion.Slerp(_fingers[i].localRotation, _openFingers[i], FingersOpen);
            }
        }
    }
}
