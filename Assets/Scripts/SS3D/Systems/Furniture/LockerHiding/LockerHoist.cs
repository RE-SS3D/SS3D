using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Furniture.LockerHiding
{
    /// <summary>
    /// Server: someone who can't stand is tipped upright on the way into a locker, chest out, as lying they don't fit between its
    /// sides. Moves the hips and lets the limbs hang; the other bones are held still by the stow.
    /// </summary>
    internal sealed class LockerHoist
    {
        private const float HipsHeight = 0.85f;

        /// <summary>Which way each part of a limb hangs, in the locker's space, to the right; the forearms before the belly, as at the sides they are wider than it is.</summary>
        private static readonly Vector3 UpperArm = new(0.1f, -1f, 0.1f);
        private static readonly Vector3 Forearm = new(-0.55f, -0.7f, 0.45f);
        private static readonly Vector3 Leg = Vector3.down;

        private readonly Transform _hips;
        private readonly float _height;
        private readonly Quaternion _from;

        /// <summary>The hips' rotation once upright, in the locker's space.</summary>
        private readonly Quaternion _upright;

        /// <summary>Each before the ones that hang off it.</summary>
        private readonly Part[] _limbs;

        private LockerHoist(Animator body, Transform hips, Transform head, Vector3 shoulders, Transform locker)
        {
            _hips = hips;
            _height = hips.position.y - locker.position.y;
            _from = hips.rotation;
            Quaternion up = Quaternion.FromToRotation(head.position - hips.position, Vector3.up);
            Vector3 chest = Vector3.Cross(Vector3.ProjectOnPlane(up * shoulders, Vector3.up), Vector3.up);
            Quaternion round = Quaternion.AngleAxis(Vector3.SignedAngle(chest, locker.forward, Vector3.up), Vector3.up);
            Quaternion tip = Quaternion.Inverse(locker.rotation) * round * up;
            _upright = tip * _from;
            _limbs = new[]
            {
                new Part(body, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, tip, Mirrored(UpperArm)),
                new Part(body, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, tip, Mirrored(Forearm)),
                new Part(body, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, tip, UpperArm),
                new Part(body, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, tip, Forearm),
                new Part(body, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, tip, Leg),
                new Part(body, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, tip, Leg),
                new Part(body, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, tip, Leg),
                new Part(body, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, tip, Leg),
            };
        }

        /// <summary>For a body lying knocked down; null for one on its feet or not built like a human.</summary>
        public static LockerHoist Of(GameObject body, Transform locker)
        {
            if (!body.TryGetComponent(out Ragdoll ragdoll) || !ragdoll.IsKnockedDown || !body.TryGetComponent(out Animator animator) || !animator.isHuman)
            {
                return null;
            }

            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform left = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform right = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            return hips != null && head != null && left != null && right != null
                ? new LockerHoist(animator, hips, head, right.position - left.position, locker)
                : null;
        }

        /// <summary>Puts the hips over <paramref name="deck"/>, <paramref name="share"/> (0 to 1) of the way up.</summary>
        public void Carry(Vector3 deck, float share, Transform locker)
        {
            if (_hips == null)
            {
                return;
            }

            float up = Mathf.SmoothStep(0f, 1f, share);
            deck.y = locker.position.y + Mathf.Lerp(_height, HipsHeight, up);
            _hips.SetPositionAndRotation(deck, Quaternion.Slerp(_from, locker.rotation * _upright, up));
            Quaternion body = _hips.rotation * Quaternion.Inverse(_upright);
            foreach (Part limb in _limbs)
            {
                limb.Hang(body, up);
            }

            MoveBodies();
        }

        /// <summary>Lying again, as it was before.</summary>
        public void LayDown()
        {
            if (_hips == null)
            {
                return;
            }

            _hips.rotation = _from;
            foreach (Part limb in _limbs)
            {
                limb.PutBack();
            }

            MoveBodies();
        }

        private static Vector3 Mirrored(Vector3 way) => new(-way.x, way.y, way.z);

        /// <summary>The bodies too: an interpolated one moved only through its Transform can snap back.</summary>
        private void MoveBodies()
        {
            foreach (Rigidbody bone in _hips.GetComponentsInChildren<Rigidbody>())
            {
                bone.position = bone.transform.position;
                bone.rotation = bone.transform.rotation;
            }
        }

        /// <summary>One bone of a limb, swung by the front of the body to hang, as arms lie over the head of whoever is dragged by the feet.</summary>
        private readonly struct Part
        {
            private readonly Transform _bone;
            private readonly Quaternion _local;
            private readonly Quaternion _tipped;
            private readonly Quaternion _toFront;
            private readonly Quaternion _toHang;

            /// <param name="tip">Turns the body as it lies upright, into the locker's space.</param>
            public Part(Animator body, HumanBodyBones bone, HumanBodyBones next, Quaternion tip, Vector3 hangs)
            {
                _bone = body.GetBoneTransform(bone);
                Transform end = body.GetBoneTransform(next);
                _local = _bone != null ? _bone.localRotation : Quaternion.identity;
                _tipped = _bone != null ? tip * _bone.rotation : Quaternion.identity;
                Vector3 along = _bone != null && end != null ? tip * (end.position - _bone.position) : hangs;
                // Halfway between the two, a little to the front: straight down from overhead has no shortest way round.
                Vector3 front = along.normalized + hangs.normalized + Vector3.forward;
                _toFront = Quaternion.FromToRotation(along, front);
                _toHang = Quaternion.FromToRotation(front, hangs);
            }

            public void Hang(Quaternion body, float share)
            {
                if (_bone != null)
                {
                    Quaternion swing = share < 0.5f
                        ? Quaternion.Slerp(Quaternion.identity, _toFront, share * 2f)
                        : Quaternion.Slerp(Quaternion.identity, _toHang, (share * 2f) - 1f) * _toFront;
                    _bone.rotation = body * swing * _tipped;
                }
            }

            public void PutBack()
            {
                if (_bone != null)
                {
                    _bone.localRotation = _local;
                }
            }
        }
    }
}
