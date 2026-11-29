using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How one finger closes past the grip base: a curl added at every joint, a curl per joint on top, and a spread
    /// sideways at the knuckle (positive away from the middle finger; the thumb away from the index). Degrees.
    /// </summary>
    [Serializable]
    public struct FingerShape
    {
        [Range(-45f, 110f)] public float Curl;
        [Range(-35f, 35f)] public float Spread;
        [Tooltip("Knuckle")]
        [Range(-60f, 100f)] public float Joint1;
        [Tooltip("Middle joint")]
        [Range(-60f, 100f)] public float Joint2;
        [Tooltip("Tip joint")]
        [Range(-60f, 100f)] public float Joint3;

        /// <summary>The curl at joint <paramref name="index"/> (0 knuckle, 2 tip).</summary>
        public readonly float JointCurl(int index) => Curl + (index switch { 0 => Joint1, 1 => Joint2, _ => Joint3 });
    }

    /// <summary>A hand's finger shape on an item: each finger relative to the grip base.</summary>
    [Serializable]
    public sealed class HandShape
    {
        public FingerShape Thumb;
        public FingerShape Index;
        public FingerShape Middle;
        public FingerShape Ring;

        /// <summary>Finger <paramref name="finger"/> in <see cref="HumanoidBoneNames.GripFingers"/> order (thumb, index, middle, ring).</summary>
        public FingerShape this[int finger] => finger switch
        {
            0 => Thumb,
            1 => Index,
            2 => Middle,
            _ => Ring,
        };
    }

    /// <summary>What a held item is placed from.</summary>
    public enum HeldItemAnchor
    {
        /// <summary>The item hangs from the primary hand at its grip (the hand is posed by the stance and aim).</summary>
        PrimaryHand = 0,
        /// <summary>The item sits at a pose on the chest (turning with the aim), and both hands reach their grips on it.</summary>
        Chest = 1,
        /// <summary>
        /// The item sits at a pose in the character root's frame, where the animation holds it whatever the torso does,
        /// and both hands reach their grips on it.
        /// </summary>
        Body = 2,
    }

    /// <summary>
    /// A position and rotation in a parent's frame: a hand bone in the item's space (a grip), or the item in the chest
    /// bone's space. Positions are metres, unscaled.
    /// </summary>
    [Serializable]
    public struct HandGrip
    {
        public Vector3 Position;
        [Tooltip("Euler angles, degrees.")]
        public Vector3 Rotation;

        public readonly Quaternion RotationQuaternion => Quaternion.Euler(Rotation);

        public static HandGrip FromHandInItem(Vector3 position, Quaternion rotation) => new()
        {
            Position = position,
            Rotation = rotation.eulerAngles,
        };

        /// <summary>The item's pose local to the hand bone that holds it here (the inverse of the grip).</summary>
        public readonly void ItemInHand(out Vector3 localPosition, out Quaternion localRotation)
        {
            localRotation = Quaternion.Inverse(RotationQuaternion);
            localPosition = -(localRotation * Position);
        }
    }

    /// <summary>One item's grip: where its primary (holding) hand and its secondary (support) hand go, and their fingers.</summary>
    [Serializable]
    public sealed class HeldItemPose
    {
        [Tooltip("The item prefab this grip is for.")]
        public GameObject Item;
        [Tooltip("Chest: the item sits on the chest (turning with the aim) and both hands reach it. Body: it sits in the "
            + "character root's frame, where the animation holds it. Primary hand: it hangs from the primary hand at its grip.")]
        public HeldItemAnchor Anchor;
        [Tooltip("The item's position and rotation in the chest bone's frame (Chest) or the character root's (Body).")]
        [FormerlySerializedAs("ItemInChest")]
        public HandGrip ItemPlacement;
        [Tooltip("The primary hand bone on the item (item space).")]
        public HandGrip Primary;
        public HandShape PrimaryFingers = new();
        [Tooltip("The other hand also holds the item (a rifle's handguard, a two-handed pistol grip).")]
        public bool HasSecondary;
        public HandGrip Secondary;
        public HandShape SecondaryFingers = new();
        [Tooltip("Set once the placement, grips and finger bases were captured from the Animator twin holding this item.")]
        public bool CapturedFromAnimation;
        [HideInInspector] public Quaternion[] PrimaryFingerBase = new Quaternion[0];
        [HideInInspector] public Quaternion[] SecondaryFingerBase = new Quaternion[0];

        /// <summary>This item's own finger base for a hand (captured with it), or null to use the library's.</summary>
        public Quaternion[] FingerBase(bool primary)
        {
            Quaternion[] joints = primary ? PrimaryFingerBase : SecondaryFingerBase;
            return joints != null && joints.Length == HeldItemPoseLibrary.GripBaseJoints ? joints : null;
        }
    }

    /// <summary>
    /// Procedural held-item grips (Assets/Content/WorldObjects/Entities/Humanoids/Human/HeldItemPoses.asset): per item,
    /// where each hand holds it and how its fingers close, over a grip base captured from the Animator's own grip. Edited
    /// live in the procedural animation viewer's Item positioning mode.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Procedural Animation/Held Item Poses", fileName = "HeldItemPoses")]
    public sealed class HeldItemPoseLibrary : ScriptableObject
    {
        /// <summary>Joints per hand in a grip base: thumb, index, middle, ring, three each, knuckle out.</summary>
        public const int GripBaseJoints = 12;

        [SerializeField] private List<HeldItemPose> _poses = new();
        [Tooltip("Finger local rotations of a gripping left hand (thumb, index, middle, ring; knuckle out), captured from the Animator.")]
        [SerializeField] private Quaternion[] _gripBaseLeft = new Quaternion[0];
        [SerializeField] private Quaternion[] _gripBaseRight = new Quaternion[0];

        public IReadOnlyList<HeldItemPose> Poses => _poses;

        public bool TryGet(GameObject item, out HeldItemPose pose)
        {
            foreach (HeldItemPose candidate in _poses)
            {
                if (candidate != null && candidate.Item == item)
                {
                    pose = candidate;
                    return true;
                }
            }

            pose = null;
            return false;
        }

        /// <summary>The grip for an item in the game, matched by its prefab's name (a spawned copy's name ends in "(Clone)").</summary>
        public bool TryGetByName(string itemName, out HeldItemPose pose)
        {
            const string clone = "(Clone)";
            string name = itemName.EndsWith(clone, System.StringComparison.Ordinal) ? itemName.Substring(0, itemName.Length - clone.Length).TrimEnd() : itemName;
            foreach (HeldItemPose candidate in _poses)
            {
                if (candidate != null && candidate.Item != null && candidate.Item.name == name)
                {
                    pose = candidate;
                    return true;
                }
            }

            pose = null;
            return false;
        }

        public int IndexOf(GameObject item)
        {
            for (int i = 0; i < _poses.Count; i++)
            {
                if (_poses[i] != null && _poses[i].Item == item)
                {
                    return i;
                }
            }

            return -1;
        }

        public HeldItemPose Add(HeldItemPose pose)
        {
            _poses.Add(pose);
            return pose;
        }

        /// <summary>The captured grip base for a hand, or null when none has been captured.</summary>
        public Quaternion[] GripBase(bool left)
        {
            Quaternion[] joints = left ? _gripBaseLeft : _gripBaseRight;
            return joints != null && joints.Length == GripBaseJoints ? joints : null;
        }

        public void SetGripBase(bool left, Quaternion[] joints)
        {
            if (joints == null || joints.Length != GripBaseJoints)
            {
                throw new ArgumentException($"A grip base has {GripBaseJoints} joints.", nameof(joints));
            }

            if (left)
            {
                _gripBaseLeft = (Quaternion[])joints.Clone();
            }
            else
            {
                _gripBaseRight = (Quaternion[])joints.Clone();
            }
        }
    }
}
