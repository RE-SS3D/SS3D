using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>How a key's arm moves on to the next key.</summary>
    public enum ActionClipEase
    {
        /// <summary>Along the smooth curve through the keys.</summary>
        Smooth,
        /// <summary>Slow out of the key and slow into the next.</summary>
        Ease,
        /// <summary>Slow out of the key, fast into the next (a strike).</summary>
        SpeedUp,
        /// <summary>Fast out of the key, slow into the next (a pull back).</summary>
        SlowDown,
        /// <summary>Stays on the key until the next one.</summary>
        Hold,
    }

    /// <summary>The share of the way to the next key at a share of the time there, by a key's <see cref="ActionClipEase"/>.</summary>
    public static class ActionClipEasing
    {
        public static float Apply(ActionClipEase ease, float u)
        {
            u = Mathf.Clamp01(u);
            return ease switch
            {
                ActionClipEase.Ease => u * u * (3f - (2f * u)),
                ActionClipEase.SpeedUp => u * u,
                ActionClipEase.SlowDown => 1f - ((1f - u) * (1f - u)),
                ActionClipEase.Hold => u < 1f ? 0f : 1f,
                _ => u,
            };
        }
    }

    /// <summary>
    /// One key of an arm in an <see cref="ActionClip"/>: where the wrist is and which way the elbow points, both in the frame of
    /// the bone the arm hangs from (the chest), and the local turn of every other bone it holds (the shoulder, the hand, the
    /// fingers and the arm's helper bones, and on the acting arm the spine and chest). The upper arm and forearm are solved onto
    /// the wrist (<see cref="TwoBoneChain"/>).
    /// </summary>
    [Serializable]
    public sealed class ActionClipKey
    {
        public float Time;

        /// <summary>The wrist, in the anchor's frame at the body's rest size (metres).</summary>
        public Vector3 Hand;

        /// <summary>A point the elbow bends toward, in the anchor's frame at the body's rest size: the elbow where the key was made.</summary>
        public Vector3 Elbow;

        /// <summary>One local rotation per bone of <see cref="ActionClipArm.BoneNames"/>.</summary>
        public Quaternion[] Rotations = Array.Empty<Quaternion>();

        /// <summary>How the arm moves on from this key to the next.</summary>
        public ActionClipEase Ease;

        public ActionClipKey Clone()
        {
            return new ActionClipKey { Time = Time, Hand = Hand, Elbow = Elbow, Rotations = (Quaternion[])Rotations.Clone(), Ease = Ease };
        }

        /// <summary>Takes <paramref name="other"/>'s pose and ease, keeping this key's time.</summary>
        public void PoseFrom(ActionClipKey other)
        {
            Hand = other.Hand;
            Elbow = other.Elbow;
            Rotations = (Quaternion[])other.Rotations.Clone();
            Ease = other.Ease;
        }
    }

    /// <summary>
    /// One arm's keys in an <see cref="ActionClip"/>, right-handed unless <see cref="Left"/>; played mirrored for the other hand.
    /// Between keys the wrist and the elbow swing about <see cref="Pivot"/> (the shoulder joint) rather than cutting straight
    /// across, so an arm's arc needs few keys (<see cref="ActionClipArc"/>).
    /// </summary>
    [Serializable]
    public sealed class ActionClipArm
    {
        [SerializeField] private bool _left;
        [SerializeField] private string[] _boneNames = Array.Empty<string>();
        [SerializeField] private List<ActionClipKey> _keys = new();
        [SerializeField] private Vector3 _pivot;
        [SerializeField] private Vector3 _reach = Vector3.forward;

        public ActionClipArm(bool left, string[] boneNames, IEnumerable<ActionClipKey> keys, Vector3 pivot, Vector3 reach)
        {
            _left = left;
            _boneNames = boneNames ?? Array.Empty<string>();
            _keys = new List<ActionClipKey>(keys ?? Array.Empty<ActionClipKey>());
            _pivot = pivot;
            _reach = reach.sqrMagnitude > 1e-8f ? reach.normalized : Vector3.forward;
        }

        public bool Left => _left;

        /// <summary>The shoulder joint, in the anchor's frame at rest size: the wrist and elbow swing about it between keys.</summary>
        public Vector3 Pivot => _pivot;

        /// <summary>The arm's usual way out from <see cref="Pivot"/> (a unit vector, the anchor's frame): the swing's reference.</summary>
        public Vector3 Reach => _reach;

        /// <summary>The bones each key turns: the arm's from the shoulder down but the upper arm and forearm, and the acting arm's spine and chest.</summary>
        public IReadOnlyList<string> BoneNames => _boneNames;

        /// <summary>The keys, in time order. Edit them through <see cref="ActionClip"/>, which keeps the order and the version.</summary>
        public List<ActionClipKey> Keys => _keys;

        /// <summary>The index of <paramref name="boneName"/> in <see cref="BoneNames"/>, or -1.</summary>
        public int IndexOf(string boneName) => Array.IndexOf(_boneNames, boneName);

        /// <summary>The key at <paramref name="time"/> (within <paramref name="tolerance"/>), or -1.</summary>
        public int KeyAt(float time, float tolerance)
        {
            for (int i = 0; i < _keys.Count; i++)
            {
                if (Mathf.Abs(_keys[i].Time - time) < tolerance)
                {
                    return i;
                }
            }

            return -1;
        }

        public ActionClipArm Clone()
        {
            List<ActionClipKey> keys = new(_keys.Count);
            foreach (ActionClipKey key in _keys)
            {
                keys.Add(key.Clone());
            }

            return new ActionClipArm(_left, (string[])_boneNames.Clone(), keys, _pivot, _reach);
        }
    }

    /// <summary>
    /// A point as a swing about a pivot: its way out as the turn from a reference way (smooth to interpolate as a rotation, so the
    /// point moves on an arc) and its distance. Singular only straight against the reference, which an arm does not reach.
    /// </summary>
    public static class ActionClipArc
    {
        public static void Encode(Vector3 point, Vector3 pivot, Vector3 reach, out Quaternion turn, out float distance)
        {
            Vector3 offset = point - pivot;
            distance = offset.magnitude;
            turn = distance > 1e-6f ? Quaternion.FromToRotation(reach, offset / distance) : Quaternion.identity;
        }

        public static Vector3 Decode(Quaternion turn, float distance, Vector3 pivot, Vector3 reach)
        {
            return pivot + (turn * reach * distance);
        }
    }

    /// <summary>
    /// An action's arms as editable keys: where each hand goes, the elbow's bend, the hand's and fingers' turns and the torso's,
    /// over the take of the same name in the <see cref="HumanoidActionLibrary"/>, which gives the rest of the body. The clip has its
    /// own timing (length, marks, blends) once converted: the take is played through a time map (<see cref="TakeTime"/>), so
    /// speeding a stretch of the clip up speeds the take's body there too. Made from the take in the procedural viewer's ACTIONS
    /// mode and edited there; the body plays the clip's arms in place of the take's (<see cref="PreparedClip"/>).
    /// Documents/plans/action-clip-editor.plan.md.
    /// </summary>
    [Serializable]
    public sealed partial class ActionClip
    {
        [SerializeField] private string _name;
        [SerializeField] private List<ActionClipArm> _arms = new();

        [NonSerialized] private int _version;

        public ActionClip(string name, IEnumerable<ActionClipArm> arms)
        {
            _name = name;
            _arms = new List<ActionClipArm>(arms ?? Array.Empty<ActionClipArm>());
        }

        /// <summary>The clip's name in the action library: its take's, or the interaction's own (the shove's).</summary>
        public string Name => _name;

        public IReadOnlyList<ActionClipArm> Arms => _arms;

        /// <summary>Goes up with every edit, so a body playing the clip makes it ready again.</summary>
        public int Version => _version;

        /// <summary>The clip was edited.</summary>
        public void Touch() => _version++;

        /// <summary>The first arm (the acting one), or null.</summary>
        public ActionClipArm Arm => _arms.Count > 0 ? _arms[0] : null;

        /// <summary>Adds an arm (the other hand's, for a two-handed action).</summary>
        public void AddArm(ActionClipArm arm)
        {
            _arms.Add(arm);
            Touch();
        }

        /// <summary>Drops arm <paramref name="index"/> while one stays.</summary>
        public bool RemoveArm(int index)
        {
            if (_arms.Count <= 1 || index < 0 || index >= _arms.Count)
            {
                return false;
            }

            _arms.RemoveAt(index);
            Touch();
            return true;
        }

        /// <summary>A key at <paramref name="key"/>'s time, kept in order; returns its index.</summary>
        public int InsertKey(ActionClipArm arm, ActionClipKey key)
        {
            int index = 0;
            while (index < arm.Keys.Count && arm.Keys[index].Time < key.Time)
            {
                index++;
            }

            arm.Keys.Insert(index, key);
            Touch();
            return index;
        }

        /// <summary>Removes the key at <paramref name="index"/> while two stay.</summary>
        public bool RemoveKey(ActionClipArm arm, int index)
        {
            if (arm.Keys.Count <= 2 || index < 0 || index >= arm.Keys.Count)
            {
                return false;
            }

            arm.Keys.RemoveAt(index);
            Touch();
            return true;
        }

        /// <summary>Moves the key at <paramref name="index"/> to <paramref name="time"/>, kept at least <paramref name="gap"/> from its neighbours.</summary>
        public float MoveKey(ActionClipArm arm, int index, float time, float gap)
        {
            List<ActionClipKey> keys = arm.Keys;
            float low = index > 0 ? keys[index - 1].Time + gap : 0f;
            float high = index < keys.Count - 1 ? keys[index + 1].Time - gap : HasTiming ? _length : float.MaxValue;
            keys[index].Time = Mathf.Clamp(time, low, Mathf.Max(low, high));
            Touch();
            return keys[index].Time;
        }

        public ActionClip Clone()
        {
            List<ActionClipArm> arms = new(_arms.Count);
            foreach (ActionClipArm arm in _arms)
            {
                arms.Add(arm.Clone());
            }

            ActionClip clone = new(_name, arms);
            clone.CopyTimingFrom(this);
            return clone;
        }

        /// <summary>Takes <paramref name="other"/>'s arms and timing (an undo).</summary>
        public void CopyFrom(ActionClip other)
        {
            _arms.Clear();
            foreach (ActionClipArm arm in other._arms)
            {
                _arms.Add(arm.Clone());
            }

            CopyTimingFrom(other);
            TouchTiming();
        }
    }
}
