using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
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
    /// Where a hand holds an item while it is thrown, when that is not where it carries it: the hold socket's pose in the
    /// item's frame, as the item's <c>AttachmentPoint</c> measures a carry grip (right-handed; the left hand takes it mirrored).
    /// </summary>
    [Serializable]
    public sealed class HeldItemThrowGrip
    {
        [Tooltip("The item prefab this throw grip is for.")]
        public GameObject Item;
        [Tooltip("The hold socket on the item, in the item's own units and axes (the same measure as its AttachmentPoint).")]
        public HandGrip Grip;
    }

    /// <summary>
    /// Where a hand holds an item while its arm points, when that is not where it carries it: the hold socket's pose in the
    /// item's frame, as the item's <c>AttachmentPoint</c> measures a carry grip (right-handed; the left hand takes it mirrored).
    /// </summary>
    [Serializable]
    public sealed class HeldItemPointGrip
    {
        [Tooltip("The item prefab this point grip is for.")]
        public GameObject Item;
        [Tooltip("The hold socket on the item, in the item's own units and axes (the same measure as its AttachmentPoint).")]
        public HandGrip Grip;
    }

    /// <summary>
    /// The things an item is held for besides being carried: each has its own grip on the item and its own hand pose, which
    /// start as the carry hold's and change only when set. The carry hold itself is the item's attachment grips (the prefab)
    /// and its hold style's hand pose (the hold guide, the preset); <see cref="Carry"/> is the item's own bones laid over that
    /// preset.
    /// </summary>
    public enum HeldItemSituation
    {
        /// <summary>A combat stance: a gun raised and aimed, a melee weapon guarded.</summary>
        Aim = 0,
        /// <summary>Thrown from above the head (the overhand throw, and the wind-up toward it).</summary>
        ThrowOver = 1,
        /// <summary>Thrown from below the waist (the underhand toss at a close target).</summary>
        ThrowUnder = 2,
        /// <summary>The arm out toward a point (middle click).</summary>
        Point = 3,
        /// <summary>
        /// Just carrying it: this item's own arm, wrist and fingers over its hold style's pose (the preset), as absolute
        /// rotations like the preset's. The hold's own code lays them (<see cref="HumanoidHoldPoses"/>), not the body's.
        /// </summary>
        Carry = 4,
        /// <summary>
        /// A gun aimed with one hand (from the hip, or a pistol held out with the other hand busy): this item's own fingers and arm
        /// turns for the hand that holds it, over what the stance does with the arm, apart from the two-handed aim's (the grip is
        /// the item's entry in <see cref="HeldItemPoseLibrary.OneHandedPoses"/>).
        /// </summary>
        AimOneHanded = 5,
        /// <summary>
        /// Two guns aimed at once, when the item is set to hold each hand's pose of its own (<see cref="HeldItemDualWield.Custom"/>):
        /// the fingers and arm turns of the hand that holds the item (the first slot) and of the hand that holds the second gun (the
        /// other slot), over what the stance does with the spread arms. A hand that sets none keeps the one-handed aim's.
        /// </summary>
        AimDualWield = 6,
    }

    /// <summary>
    /// How one hand's fingers sit on an item in one <see cref="HeldItemSituation"/>, where that is not how the carry hold
    /// leaves them: only the bones set here are turned, the rest stay as the body has them. The rotations are the right
    /// hand's local rotations by bone name (<c>c_index1_r</c>…); the left hand takes them mirrored. A two-handed hold has a
    /// second one for the hand that supports the item. In the carry hold the bones are the arm, the wrist and the fingers,
    /// absolute, over the hold style's pose; elsewhere the wrist is a turn on top of what the body does.
    /// </summary>
    [Serializable]
    public sealed class HeldItemHandPose
    {
        [Tooltip("The item prefab this hand pose is for.")]
        public GameObject Item;
        public HeldItemSituation Situation;
        [Tooltip("The other hand of a two-handed hold, not the hand that holds the item.")]
        public bool Secondary;
        [Tooltip("Right-side bone names (c_index1_r…): only these are turned.")]
        public string[] Bones = new string[0];
        [Tooltip("Each bone's local rotation, right side.")]
        public Quaternion[] Rotations = new Quaternion[0];

        [NonSerialized] private HoldGuide.Pose _pose;

        /// <summary>The bones as a pose the hold guide's code applies (arms and grip point left alone); the same object until the bones change.</summary>
        public HoldGuide.Pose AsPose()
        {
            if (_pose == null || _pose.Bones != Bones || _pose.Rotations != Rotations)
            {
                _pose = new HoldGuide.Pose { Bones = Bones, Rotations = Rotations };
            }

            return _pose;
        }

        /// <summary>Takes a pose's bones (copied); the grip point and the arm's own are not kept.</summary>
        public void SetFrom(HoldGuide.Pose pose)
        {
            Bones = (string[])pose.Bones.Clone();
            Rotations = (Quaternion[])pose.Rotations.Clone();
            _pose = null;
        }
    }

    /// <summary>
    /// How an item is held when a second gun is held in the other hand (<see cref="SS3D.Systems.Combat.DualWieldRules"/>): the second gun is held as
    /// this one, mirrored (the one-handed aim's grip and hand pose), unless <see cref="Custom"/> gives each hand a hand pose of
    /// its own (<see cref="HeldItemSituation.AimDualWield"/>); and the hands sit a little nearer, further or lower than the body's
    /// own dual wield settings put them.
    /// </summary>
    [Serializable]
    public sealed class HeldItemDualWield
    {
        [Tooltip("The item prefab this setting is for.")]
        public GameObject Item;
        [Tooltip("Each hand has a hand pose of its own (the Item holds mode's dual wield hand poses) instead of the second gun being "
            + "held as the first, mirrored.")]
        public bool Custom;
        [Tooltip("Each hand moves by this from where it reaches the body's dual wield grip, metres: x out from the centre line, y "
            + "further below the aim line, z further out along it.")]
        public Vector3 Offset;

        /// <summary>The setting changes nothing: mirrored, with the body's own hand spread.</summary>
        public bool IsDefault => !Custom && Offset == Vector3.zero;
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
        [Tooltip("Items that sit in the hand differently while they are thrown (the throw ready and the wind-up); the rest keep their carry grip.")]
        [SerializeField] private List<HeldItemThrowGrip> _throwGrips = new();
        [Tooltip("Items that sit in the hand differently while the arm points (the middle-click point); the rest keep their carry grip.")]
        [SerializeField] private List<HeldItemPointGrip> _pointGrips = new();
        [Tooltip("Items that sit in the hand differently while they are thrown from below the waist; the rest keep their throw grip, else their carry grip.")]
        [SerializeField] private List<HeldItemThrowGrip> _throwUnderGrips = new();
        [Tooltip("Items whose fingers sit differently while aimed, thrown or pointed than the carry hold leaves them.")]
        [SerializeField] private List<HeldItemHandPose> _handPoses = new();
        [Tooltip("Guns aimed with one hand, from the hip or a pistol held out: how the hand holds the gun then (only the primary grip counts; "
            + "the gun always hangs from the hand). The Item holds mode gives a gun an entry the first time it shows it so; a gun with none is "
            + "held there by its two-handed aim grip.")]
        [SerializeField] private List<HeldItemPose> _oneHandedPoses = new();
        [Tooltip("Guns that are held another way when a second gun is held in the other hand: each hand's own hand pose, and where the hands sit. "
            + "The rest hold the second gun as the first, mirrored, with the body's own hand spread.")]
        [SerializeField] private List<HeldItemDualWield> _dualWield = new();

        public IReadOnlyList<HeldItemPose> Poses => _poses;

        public IReadOnlyList<HeldItemDualWield> DualWield => _dualWield;

        /// <summary>How an item prefab is held with a second gun in the other hand, or false when it is held as the body's defaults say.</summary>
        public bool TryGetDualWield(GameObject item, out HeldItemDualWield dual)
        {
            foreach (HeldItemDualWield candidate in _dualWield)
            {
                if (candidate != null && candidate.Item == item)
                {
                    dual = candidate;
                    return true;
                }
            }

            dual = null;
            return false;
        }

        /// <summary>How an item in the game is held with a second gun in the other hand, matched by its prefab's name (a spawned copy's name ends in "(Clone)").</summary>
        public bool TryGetDualWieldByName(string itemName, out HeldItemDualWield dual)
        {
            string name = StripClone(itemName);
            foreach (HeldItemDualWield candidate in _dualWield)
            {
                if (candidate != null && candidate.Item != null && candidate.Item.name == name)
                {
                    dual = candidate;
                    return true;
                }
            }

            dual = null;
            return false;
        }

        /// <summary>Sets how the item is held with a second gun in the other hand, adding it when it has none.</summary>
        public void SetDualWield(GameObject item, bool custom, Vector3 offset)
        {
            if (!TryGetDualWield(item, out HeldItemDualWield dual))
            {
                dual = new HeldItemDualWield { Item = item };
                _dualWield.Add(dual);
            }

            dual.Custom = custom;
            dual.Offset = offset;
        }

        /// <summary>The item is held with a second gun as the body's defaults say again; false when it had none of its own.</summary>
        public bool RemoveDualWield(GameObject item)
        {
            for (int i = 0; i < _dualWield.Count; i++)
            {
                if (_dualWield[i] != null && _dualWield[i].Item == item)
                {
                    _dualWield.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>The items' own holds for the one-handed aim (a pistol held out, any other gun from the hip).</summary>
        public IReadOnlyList<HeldItemPose> OneHandedPoses => _oneHandedPoses;

        /// <summary>The hold of an item prefab for the one-handed aim, or false when it is held there by its aim grip.</summary>
        public bool TryGetOneHanded(GameObject item, out HeldItemPose pose)
        {
            foreach (HeldItemPose candidate in _oneHandedPoses)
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

        /// <summary>The one-handed hold of an item in the game, matched by its prefab's name (a spawned copy's name ends in "(Clone)").</summary>
        public bool TryGetOneHandedByName(string itemName, out HeldItemPose pose)
        {
            string name = StripClone(itemName);
            foreach (HeldItemPose candidate in _oneHandedPoses)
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

        /// <summary>Adds an item's own hold for the one-handed aim (it hangs from the primary hand, whatever its anchor says).</summary>
        public HeldItemPose AddOneHanded(HeldItemPose pose)
        {
            _oneHandedPoses.Add(pose);
            return pose;
        }

        /// <summary>The item is held by its aim grip for the one-handed aim again; false when it had none of its own.</summary>
        public bool RemoveOneHanded(GameObject item)
        {
            for (int i = 0; i < _oneHandedPoses.Count; i++)
            {
                if (_oneHandedPoses[i] != null && _oneHandedPoses[i].Item == item)
                {
                    _oneHandedPoses.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public IReadOnlyList<HeldItemThrowGrip> ThrowUnderGrips => _throwUnderGrips;

        public IReadOnlyList<HeldItemHandPose> HandPoses => _handPoses;

        public IReadOnlyList<HeldItemThrowGrip> ThrowGrips => _throwGrips;

        public IReadOnlyList<HeldItemPointGrip> PointGrips => _pointGrips;

        /// <summary>The throw grip set for an item prefab, or false when it is thrown from its carry grip.</summary>
        public bool TryGetThrowGrip(GameObject item, out HandGrip grip)
        {
            foreach (HeldItemThrowGrip candidate in _throwGrips)
            {
                if (candidate != null && candidate.Item == item)
                {
                    grip = candidate.Grip;
                    return true;
                }
            }

            grip = default;
            return false;
        }

        /// <summary>The throw grip for an item in the game, matched by its prefab's name (a spawned copy's name ends in "(Clone)").</summary>
        public bool TryGetThrowGripByName(string itemName, out HandGrip grip)
        {
            string name = StripClone(itemName);
            foreach (HeldItemThrowGrip candidate in _throwGrips)
            {
                if (candidate != null && candidate.Item != null && candidate.Item.name == name)
                {
                    grip = candidate.Grip;
                    return true;
                }
            }

            grip = default;
            return false;
        }

        /// <summary>Sets the item's throw grip, adding it when it has none.</summary>
        public void SetThrowGrip(GameObject item, HandGrip grip)
        {
            foreach (HeldItemThrowGrip candidate in _throwGrips)
            {
                if (candidate != null && candidate.Item == item)
                {
                    candidate.Grip = grip;
                    return;
                }
            }

            _throwGrips.Add(new HeldItemThrowGrip { Item = item, Grip = grip });
        }

        /// <summary>The item is thrown from its carry grip again; false when it had no throw grip.</summary>
        public bool RemoveThrowGrip(GameObject item)
        {
            for (int i = 0; i < _throwGrips.Count; i++)
            {
                if (_throwGrips[i] != null && _throwGrips[i].Item == item)
                {
                    _throwGrips.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>The below-the-waist throw grip set for an item prefab, or false when it has none (it is thrown by its throw grip, else its carry grip).</summary>
        public bool TryGetThrowUnderGrip(GameObject item, out HandGrip grip)
        {
            foreach (HeldItemThrowGrip candidate in _throwUnderGrips)
            {
                if (candidate != null && candidate.Item == item)
                {
                    grip = candidate.Grip;
                    return true;
                }
            }

            grip = default;
            return false;
        }

        /// <summary>
        /// The grip for a throw of an item in the game, matched by its prefab's name: from below the waist the underhand grip
        /// when the item has one, else the throw grip (from above the head and the fallback); false when it has neither.
        /// </summary>
        public bool TryGetThrowGripByName(string itemName, bool under, out HandGrip grip)
        {
            if (under)
            {
                string name = StripClone(itemName);
                foreach (HeldItemThrowGrip candidate in _throwUnderGrips)
                {
                    if (candidate != null && candidate.Item != null && candidate.Item.name == name)
                    {
                        grip = candidate.Grip;
                        return true;
                    }
                }
            }

            return TryGetThrowGripByName(itemName, out grip);
        }

        /// <summary>Sets the item's below-the-waist throw grip, adding it when it has none.</summary>
        public void SetThrowUnderGrip(GameObject item, HandGrip grip)
        {
            foreach (HeldItemThrowGrip candidate in _throwUnderGrips)
            {
                if (candidate != null && candidate.Item == item)
                {
                    candidate.Grip = grip;
                    return;
                }
            }

            _throwUnderGrips.Add(new HeldItemThrowGrip { Item = item, Grip = grip });
        }

        /// <summary>The item is thrown from below by its throw grip again; false when it had no grip of its own for it.</summary>
        public bool RemoveThrowUnderGrip(GameObject item)
        {
            for (int i = 0; i < _throwUnderGrips.Count; i++)
            {
                if (_throwUnderGrips[i] != null && _throwUnderGrips[i].Item == item)
                {
                    _throwUnderGrips.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>The hand pose set for an item prefab in a situation, or null when the carry hold's fingers are left as they are.</summary>
        public HeldItemHandPose GetHandPose(GameObject item, HeldItemSituation situation, bool secondary)
        {
            foreach (HeldItemHandPose candidate in _handPoses)
            {
                if (candidate != null && candidate.Item == item && candidate.Situation == situation && candidate.Secondary == secondary)
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>The hand pose for an item in the game, matched by its prefab's name (a spawned copy's name ends in "(Clone)"), or null.</summary>
        public HeldItemHandPose GetHandPoseByName(string itemName, HeldItemSituation situation, bool secondary)
        {
            string name = StripClone(itemName);
            foreach (HeldItemHandPose candidate in _handPoses)
            {
                if (candidate != null && candidate.Item != null && candidate.Item.name == name && candidate.Situation == situation && candidate.Secondary == secondary)
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>Sets the item's hand pose in a situation to <paramref name="pose"/>'s bones (copied), adding it when it has none.</summary>
        public void SetHandPose(GameObject item, HeldItemSituation situation, bool secondary, HoldGuide.Pose pose)
        {
            HeldItemHandPose existing = GetHandPose(item, situation, secondary);
            if (existing == null)
            {
                existing = new HeldItemHandPose { Item = item, Situation = situation, Secondary = secondary };
                _handPoses.Add(existing);
            }

            existing.SetFrom(pose);
        }

        /// <summary>The item's fingers are left as the carry hold has them in a situation again; false when it had no hand pose for it.</summary>
        public bool RemoveHandPose(GameObject item, HeldItemSituation situation, bool secondary)
        {
            HeldItemHandPose existing = GetHandPose(item, situation, secondary);
            return existing != null && _handPoses.Remove(existing);
        }

        /// <summary>The point grip set for an item prefab, or false when it is held by its carry grip while the arm points.</summary>
        public bool TryGetPointGrip(GameObject item, out HandGrip grip)
        {
            foreach (HeldItemPointGrip candidate in _pointGrips)
            {
                if (candidate != null && candidate.Item == item)
                {
                    grip = candidate.Grip;
                    return true;
                }
            }

            grip = default;
            return false;
        }

        /// <summary>The point grip for an item in the game, matched by its prefab's name (a spawned copy's name ends in "(Clone)").</summary>
        public bool TryGetPointGripByName(string itemName, out HandGrip grip)
        {
            string name = StripClone(itemName);
            foreach (HeldItemPointGrip candidate in _pointGrips)
            {
                if (candidate != null && candidate.Item != null && candidate.Item.name == name)
                {
                    grip = candidate.Grip;
                    return true;
                }
            }

            grip = default;
            return false;
        }

        /// <summary>Sets the item's point grip, adding it when it has none.</summary>
        public void SetPointGrip(GameObject item, HandGrip grip)
        {
            foreach (HeldItemPointGrip candidate in _pointGrips)
            {
                if (candidate != null && candidate.Item == item)
                {
                    candidate.Grip = grip;
                    return;
                }
            }

            _pointGrips.Add(new HeldItemPointGrip { Item = item, Grip = grip });
        }

        /// <summary>The item is held by its carry grip while the arm points again; false when it had no point grip.</summary>
        public bool RemovePointGrip(GameObject item)
        {
            for (int i = 0; i < _pointGrips.Count; i++)
            {
                if (_pointGrips[i] != null && _pointGrips[i].Item == item)
                {
                    _pointGrips.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        private static string StripClone(string itemName)
        {
            const string clone = "(Clone)";
            return itemName.EndsWith(clone, StringComparison.Ordinal) ? itemName.Substring(0, itemName.Length - clone.Length).TrimEnd() : itemName;
        }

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
