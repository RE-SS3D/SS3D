using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The maths of a held item that is placed from the body instead of hanging from the primary hand
    /// (<see cref="HeldItemAnchor.Chest"/> and <see cref="HeldItemAnchor.Body"/>): the item sits at
    /// <see cref="HeldItemPose.ItemPlacement"/> in the chest bone's or the character root's frame, and both hands reach their
    /// grips on it. Shared by the game (<c>ProceduralGameBody</c>) and the viewer, so what the Item holds mode shows is what a
    /// round shows. Offsets are metres in the frame's (or the item's) own rotated axes, scale ignored; a left-handed hold is the
    /// right-handed one mirrored.
    /// </summary>
    public static class HeldItemPlacement
    {
        /// <summary>The bone or root a placed item is positioned in, or null when the item hangs from the primary hand.</summary>
        public static Transform FrameOf(HeldItemAnchor anchor, ProceduralRig rig)
        {
            if (rig == null)
            {
                return null;
            }

            return anchor switch
            {
                HeldItemAnchor.Chest => rig.Chest,
                HeldItemAnchor.Body => rig.Root,
                _ => null,
            };
        }

        /// <summary>The item's pose in <paramref name="frame"/>, mirrored for the left hand.</summary>
        public static void ItemInFrame(HeldItemPose pose, ProceduralRig rig, Transform frame, bool left, out Vector3 position, out Quaternion rotation)
        {
            position = pose.ItemPlacement.Position;
            rotation = pose.ItemPlacement.RotationQuaternion;
            if (!left || rig == null)
            {
                return;
            }

            if (pose.Anchor == HeldItemAnchor.Chest)
            {
                rig.MirrorInBone(frame, ref position, ref rotation);
            }
            else
            {
                position = ProceduralRig.Reflect(position);
                rotation = ProceduralRig.Reflect(rotation);
            }
        }

        /// <summary>A hand's grip as a pose in the item's frame; mirrored onto <paramref name="mirroredHand"/> when the item is held left-handed (else null).</summary>
        public static void GripInItem(HandGrip grip, ProceduralRig rig, Transform mirroredHand, out Vector3 position, out Quaternion rotation)
        {
            position = grip.Position;
            rotation = grip.RotationQuaternion;
            if (mirroredHand != null && rig != null)
            {
                rig.MirrorHandOnItem(mirroredHand, ref position, ref rotation);
            }
        }

        /// <summary>
        /// A pose on the item (a grip, the muzzle) as a pose in the placement's frame: the item's pose in the frame
        /// (<paramref name="itemPosition"/>, <paramref name="itemRotation"/>) carrying it.
        /// </summary>
        public static void OnItemInFrame(Vector3 itemPosition, Quaternion itemRotation, Vector3 onItemPosition, Quaternion onItemRotation,
            out Vector3 position, out Quaternion rotation)
        {
            position = itemPosition + (itemRotation * onItemPosition);
            rotation = itemRotation * onItemRotation;
        }

        /// <summary>A child's pose from an offset in metres and a rotation, both in the parent's frame (its scale divided out).</summary>
        public static void SetLocalPose(Transform child, Transform parent, Vector3 offset, Quaternion rotation)
        {
            Vector3 scale = parent.lossyScale;
            child.localPosition = new Vector3(offset.x / scale.x, offset.y / scale.y, offset.z / scale.z);
            child.localRotation = rotation;
        }

        /// <summary>A world pose expressed in <paramref name="frame"/>'s space, in metres (its scale ignored).</summary>
        public static HandGrip PoseIn(Transform frame, Vector3 position, Quaternion rotation)
        {
            Quaternion inverse = Quaternion.Inverse(frame.rotation);
            return HandGrip.FromHandInItem(inverse * (position - frame.position), inverse * rotation);
        }
    }
}
