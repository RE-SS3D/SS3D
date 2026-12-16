using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>How a key's track moves on to its next key: a preset timing curve, the key's own (<see cref="Custom"/>), or a hold.</summary>
    public enum ActionClipEase
    {
        /// <summary>Along the smooth curve through the keys at an even pace.</summary>
        Smooth,
        /// <summary>Slow out of the key and slow into the next.</summary>
        Ease,
        /// <summary>Slow out of the key, fast into the next (a strike).</summary>
        SpeedUp,
        /// <summary>Fast out of the key, slow into the next (a pull back).</summary>
        SlowDown,
        /// <summary>Stays on the key until the next one.</summary>
        Hold,
        /// <summary>The key's own timing curve (<see cref="ActionClipKey.Handles"/>).</summary>
        Custom,
    }

    /// <summary>
    /// The share of the way to the next key at a share of the time there, by a key's <see cref="ActionClipEase"/>. Each is a cubic
    /// Bezier of progress over time from (0, 0) to (1, 1), as CSS's cubic-bezier: its handles (x1, y1, x2, y2) are fixed for the
    /// presets (<see cref="HandlesOf(ActionClipEase)"/>, each its closed form exactly) and the key's own for CUSTOM. HOLD is a step.
    /// </summary>
    public static class ActionClipEasing
    {
        /// <summary>How far a handle may go above 1 or below 0 in progress: the motion runs a little past its key and back.</summary>
        public const float Overshoot = 0.25f;

        private const float Third = 1f / 3f;

        public static float Apply(ActionClipEase ease, float u) => Apply(ease, HandlesOf(ease), u);

        /// <summary>The share of the way at time share <paramref name="u"/>; <paramref name="handles"/> are used only by CUSTOM.</summary>
        public static float Apply(ActionClipEase ease, Vector4 handles, float u)
        {
            u = Mathf.Clamp01(u);
            return ease switch
            {
                ActionClipEase.Ease => u * u * (3f - (2f * u)),
                ActionClipEase.SpeedUp => u * u,
                ActionClipEase.SlowDown => 1f - ((1f - u) * (1f - u)),
                ActionClipEase.Hold => u < 1f ? 0f : 1f,
                ActionClipEase.Custom => Bezier(handles, u),
                _ => u,
            };
        }

        /// <summary>A preset's handles (x1, y1, x2, y2), which draw its curve exactly; HOLD and CUSTOM get SMOOTH's.</summary>
        public static Vector4 HandlesOf(ActionClipEase ease) => ease switch
        {
            ActionClipEase.Ease => new Vector4(Third, 0f, 2f * Third, 1f),
            ActionClipEase.SpeedUp => new Vector4(Third, 0f, 2f * Third, Third),
            ActionClipEase.SlowDown => new Vector4(Third, 2f * Third, 2f * Third, 1f),
            _ => new Vector4(Third, Third, 2f * Third, 2f * Third),
        };

        /// <summary>The handles a curve is drawn and edited with: <paramref name="handles"/> when CUSTOM, else the preset's.</summary>
        public static Vector4 HandlesOf(ActionClipEase ease, Vector4 handles) => ease == ActionClipEase.Custom ? Clamped(handles) : HandlesOf(ease);

        public static Vector4 HandlesOf(ActionClipKey key) => HandlesOf(key.Ease, key.Handles);

        /// <summary>The preset whose handles <paramref name="handles"/> is within <paramref name="tolerance"/> of, else CUSTOM.</summary>
        public static ActionClipEase PresetOf(Vector4 handles, float tolerance)
        {
            foreach (ActionClipEase preset in new[] { ActionClipEase.Smooth, ActionClipEase.Ease, ActionClipEase.SpeedUp, ActionClipEase.SlowDown })
            {
                Vector4 h = HandlesOf(preset);
                if (Mathf.Abs(h.x - handles.x) < tolerance && Mathf.Abs(h.y - handles.y) < tolerance
                    && Mathf.Abs(h.z - handles.z) < tolerance && Mathf.Abs(h.w - handles.w) < tolerance)
                {
                    return preset;
                }
            }

            return ActionClipEase.Custom;
        }

        /// <summary>Handles inside the square in time (so the curve has one height at each time) and a little past it in progress.</summary>
        public static Vector4 Clamped(Vector4 handles) => new(
            Mathf.Clamp01(handles.x),
            Mathf.Clamp(handles.y, -Overshoot, 1f + Overshoot),
            Mathf.Clamp01(handles.z),
            Mathf.Clamp(handles.w, -Overshoot, 1f + Overshoot));

        /// <summary>The curve's height at time share <paramref name="u"/>: its parameter there found by halving (its time only rises), then its height.</summary>
        public static float Bezier(Vector4 handles, float u)
        {
            Vector4 h = Clamped(handles);
            float low = 0f;
            float high = 1f;
            for (int i = 0; i < 24; i++)
            {
                float mid = (low + high) * 0.5f;
                if (Cubic(h.x, h.z, mid) < u)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            return Cubic(h.y, h.w, (low + high) * 0.5f);
        }

        /// <summary>One coordinate of the curve at parameter <paramref name="s"/>: its ends at 0 and 1, its handles' at <paramref name="a"/> and <paramref name="b"/>.</summary>
        public static float Cubic(float a, float b, float s)
        {
            float t = 1f - s;
            return (3f * t * t * s * a) + (3f * t * s * s * b) + (s * s * s);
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
    /// An action's arms as editable keys, on a track each for where the hand goes, the elbow's bend, the hand's, fingers',
    /// shoulder's and torso's turns (<see cref="ActionClipArm"/>), over the take of the same name in the <see cref="HumanoidActionLibrary"/>, which gives the rest of the body. The clip has its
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
        // The next key id to give (ids are never given twice in a clip).
        [SerializeField] private int _nextKeyId = 1;

        [NonSerialized] private int _version;

        public ActionClip(string name, IEnumerable<ActionClipArm> arms)
        {
            _name = name;
            _arms = new List<ActionClipArm>(arms ?? Array.Empty<ActionClipArm>());
            EnsureKeyIds();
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
            EnsureKeyIds();
            Touch();
        }

        /// <summary>
        /// Gives every key an id of its own, unique across the clip's arms: keys made before keys had ids, or copied in with an id
        /// another key has, get new ones.
        /// </summary>
        public void EnsureKeyIds()
        {
            int highest = 0;
            foreach (ActionClipKey key in AllKeys())
            {
                highest = Mathf.Max(highest, key.Id);
            }

            _nextKeyId = Mathf.Max(_nextKeyId, highest + 1);
            HashSet<int> taken = new();
            foreach (ActionClipKey key in AllKeys())
            {
                if (key.Id <= 0 || !taken.Add(key.Id))
                {
                    key.Id = _nextKeyId++;
                    taken.Add(key.Id);
                }
            }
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

        /// <summary>Every key of every arm's tracks.</summary>
        public IEnumerable<ActionClipKey> AllKeys()
        {
            foreach (ActionClipArm arm in _arms)
            {
                foreach (ActionClipTrack track in arm.Tracks)
                {
                    foreach (ActionClipKey key in track.Keys)
                    {
                        yield return key;
                    }
                }
            }
        }

        /// <summary>A key on <paramref name="track"/> at <paramref name="key"/>'s time, kept in order, given a new id; returns its index.</summary>
        public int InsertKey(ActionClipTrack track, ActionClipKey key)
        {
            key.Id = _nextKeyId++;
            int index = 0;
            while (index < track.Keys.Count && track.Keys[index].Time < key.Time)
            {
                index++;
            }

            track.Keys.Insert(index, key);
            Touch();
            return index;
        }

        /// <summary>Removes <paramref name="track"/>'s key at <paramref name="index"/> while one stays.</summary>
        public bool RemoveKey(ActionClipTrack track, int index)
        {
            if (track.Keys.Count <= 1 || index < 0 || index >= track.Keys.Count)
            {
                return false;
            }

            track.Keys.RemoveAt(index);
            Touch();
            return true;
        }

        /// <summary>Moves <paramref name="track"/>'s key at <paramref name="index"/> to <paramref name="time"/>, kept at least <paramref name="gap"/> from its neighbours.</summary>
        public float MoveKey(ActionClipTrack track, int index, float time, float gap)
        {
            float moved = Clamped(track, index, time, gap);
            track.Keys[index].Time = moved;
            Touch();
            return moved;
        }

        /// <summary>
        /// Moves every key of <paramref name="arm"/>'s tracks at <paramref name="time"/> (within <paramref name="tolerance"/>) to
        /// <paramref name="to"/>, together: kept at least <paramref name="gap"/> from each one's neighbours (or where they are, when
        /// nearer already). Returns where they went.
        /// </summary>
        public float MoveKeysAt(ActionClipArm arm, float time, float to, float gap, float tolerance)
        {
            float low = 0f;
            float high = float.MaxValue;
            foreach (ActionClipTrack track in arm.Tracks)
            {
                int index = track.KeyAt(time, tolerance);
                if (index >= 0)
                {
                    Range(track, index, gap, out float trackLow, out float trackHigh);
                    low = Mathf.Max(low, trackLow);
                    high = Mathf.Min(high, trackHigh);
                }
            }

            float moved = Mathf.Clamp(to, low, Mathf.Max(low, high));
            foreach (ActionClipTrack track in arm.Tracks)
            {
                int index = track.KeyAt(time, tolerance);
                if (index >= 0)
                {
                    track.Keys[index].Time = moved;
                }
            }

            Touch();
            return moved;
        }

        /// <summary>Removes every track's key at <paramref name="time"/> (within <paramref name="tolerance"/>) where the track keeps one; returns how many went.</summary>
        public int RemoveKeysAt(ActionClipArm arm, float time, float tolerance)
        {
            int removed = 0;
            foreach (ActionClipTrack track in arm.Tracks)
            {
                if (RemoveKey(track, track.KeyAt(time, tolerance)))
                {
                    removed++;
                }
            }

            return removed;
        }

        private float Clamped(ActionClipTrack track, int index, float time, float gap)
        {
            Range(track, index, gap, out float low, out float high);
            return Mathf.Clamp(time, low, high);
        }

        /// <summary>
        /// Where key <paramref name="index"/> may go: <paramref name="gap"/> clear of its neighbours, inside the clip. A key nearer
        /// a neighbour than that already may stay or move away, never jump past where it is.
        /// </summary>
        private void Range(ActionClipTrack track, int index, float gap, out float low, out float high)
        {
            List<ActionClipKey> keys = track.Keys;
            float now = keys[index].Time;
            low = Mathf.Min(now, index > 0 ? keys[index - 1].Time + gap : 0f);
            high = Mathf.Max(now, index < keys.Count - 1 ? keys[index + 1].Time - gap : HasTiming ? _length : float.MaxValue);
        }

        public ActionClip Clone()
        {
            List<ActionClipArm> arms = new(_arms.Count);
            foreach (ActionClipArm arm in _arms)
            {
                arms.Add(arm.Clone());
            }

            ActionClip clone = new(_name, arms);
            clone._nextKeyId = Mathf.Max(clone._nextKeyId, _nextKeyId);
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

            _nextKeyId = Mathf.Max(_nextKeyId, other._nextKeyId);
            CopyTimingFrom(other);
            TouchTiming();
        }
    }
}
