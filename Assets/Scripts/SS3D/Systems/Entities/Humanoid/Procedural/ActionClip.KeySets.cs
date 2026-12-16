using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Edits on a set of keys at once (the timeline's selection), named by their ids across the clip's arms. A move or a scale
    /// is given each key's time before it began, so a drag sets the keys from where they were each frame rather than adding up.
    /// Keys left out stay where they are and bound the ones that move: a gap clear of them, or where a key is when nearer already.
    /// </summary>
    public sealed partial class ActionClip
    {
        /// <summary>
        /// Moves the keys <paramref name="from"/> names (id: its time before the move) by <paramref name="delta"/> together, as far
        /// as the keys left out and the clip's ends let every one of them. Returns the move made.
        /// </summary>
        public float MoveKeys(IReadOnlyDictionary<int, float> from, float delta, float gap)
        {
            float low = float.NegativeInfinity;
            float high = float.PositiveInfinity;
            foreach ((ActionClipTrack track, int index, float start) in Named(from))
            {
                Bounds(track, index, start, from, gap, out float min, out float max);
                low = Mathf.Max(low, min - start);
                high = Mathf.Min(high, max - start);
            }

            if (float.IsNegativeInfinity(low))
            {
                return 0f;
            }

            float moved = Mathf.Clamp(delta, low, Mathf.Max(low, high));
            SetTimes(from, start => start + moved);
            return moved;
        }

        /// <summary>
        /// Scales the keys <paramref name="from"/> names about <paramref name="pivot"/> by <paramref name="factor"/> (each to
        /// pivot + (its time - pivot) × factor), as far as the keys left out, the clip's ends, and a gap between the scaled keys of
        /// one track let them. Returns the factor used.
        /// </summary>
        public float ScaleKeys(IReadOnlyDictionary<int, float> from, float pivot, float factor, float gap)
        {
            float low = 0.01f;
            float high = float.PositiveInfinity;
            foreach ((ActionClipTrack track, int index, float start) in Named(from))
            {
                float offset = start - pivot;
                if (Mathf.Abs(offset) > 1e-6f)
                {
                    Bounds(track, index, start, from, gap, out float min, out float max);
                    float a = (min - pivot) / offset;
                    float b = (max - pivot) / offset;
                    low = Mathf.Max(low, Mathf.Min(a, b));
                    high = Mathf.Min(high, Mathf.Max(a, b));
                }

                // The next key on the track scaled too: the two stay a gap apart (or as near as they were).
                if (index + 1 < track.Keys.Count && from.TryGetValue(track.Keys[index + 1].Id, out float next) && next - start > 1e-6f)
                {
                    low = Mathf.Max(low, Mathf.Min(1f, gap / (next - start)));
                }
            }

            float used = Mathf.Clamp(factor, low, Mathf.Max(low, high));
            SetTimes(from, start => pivot + ((start - pivot) * used));
            return used;
        }

        /// <summary>
        /// Removes the keys <paramref name="ids"/> names; a track all of whose keys are named keeps its first. Returns how many went;
        /// <paramref name="kept"/> is how many stayed to keep a track keyed.
        /// </summary>
        public int RemoveKeys(ICollection<int> ids, out int kept)
        {
            int removed = 0;
            kept = 0;
            foreach (ActionClipArm arm in _arms)
            {
                foreach (ActionClipTrack track in arm.Tracks)
                {
                    int named = track.Keys.FindAll(key => ids.Contains(key.Id)).Count;
                    if (named == 0)
                    {
                        continue;
                    }

                    ActionClipKey keep = named == track.Keys.Count ? track.Keys[0] : null;
                    kept += keep != null ? 1 : 0;
                    removed += track.Keys.RemoveAll(key => key != keep && ids.Contains(key.Id));
                }
            }

            if (removed > 0)
            {
                Touch();
            }

            return removed;
        }

        /// <summary>
        /// Makes the keys <paramref name="ids"/> names one key a track, at <paramref name="time"/>: each track's first named key
        /// stays and goes there, the others go. Standing for several, it takes <paramref name="valueAt"/>'s value for its track (the
        /// clip's motion at that moment, so it still passes there); alone, it keeps its own. A track with a key left out within
        /// <paramref name="gap"/> of the time is left as it is. Returns how many keys went.
        /// </summary>
        public int MergeKeys(ICollection<int> ids, float time, float gap, Func<ActionClipTrack, ActionClipKey> valueAt)
        {
            int removed = 0;
            foreach (ActionClipArm arm in _arms)
            {
                foreach (ActionClipTrack track in arm.Tracks)
                {
                    List<ActionClipKey> named = track.Keys.FindAll(key => ids.Contains(key.Id));
                    if (named.Count == 0 || track.Keys.Exists(key => !ids.Contains(key.Id) && Mathf.Abs(key.Time - time) < gap))
                    {
                        continue;
                    }

                    ActionClipKey kept = named[0];
                    if (named.Count > 1)
                    {
                        ActionClipKey value = valueAt(track);
                        kept.Point = value.Point;
                        kept.Rotations = (Quaternion[])value.Rotations.Clone();
                    }

                    kept.Time = time;
                    removed += track.Keys.RemoveAll(key => key != kept && ids.Contains(key.Id));
                    track.Keys.Sort((a, b) => a.Time.CompareTo(b.Time));
                }
            }

            Touch();
            return removed;
        }

        /// <summary>The keys <paramref name="ids"/> names ease on to their next by <paramref name="ease"/> (CUSTOM: by <paramref name="handles"/>).</summary>
        public void SetEase(ICollection<int> ids, ActionClipEase ease, Vector4 handles)
        {
            foreach (ActionClipKey key in AllKeys())
            {
                if (ids.Contains(key.Id))
                {
                    key.Ease = ease;
                    key.Handles = ease == ActionClipEase.Custom ? ActionClipEasing.Clamped(handles) : Vector4.zero;
                }
            }

            Touch();
        }

        /// <summary>The key with id <paramref name="id"/> and its track, or null.</summary>
        public ActionClipKey FindKey(int id, out ActionClipTrack track)
        {
            foreach (ActionClipArm arm in _arms)
            {
                ActionClipKey key = arm.FindKey(id, out track);
                if (key != null)
                {
                    return key;
                }
            }

            track = null;
            return null;
        }

        /// <summary>Each key <paramref name="from"/> names, its track, its index there and its time before the edit.</summary>
        private IEnumerable<(ActionClipTrack Track, int Index, float Start)> Named(IReadOnlyDictionary<int, float> from)
        {
            foreach (ActionClipArm arm in _arms)
            {
                foreach (ActionClipTrack track in arm.Tracks)
                {
                    for (int i = 0; i < track.Keys.Count; i++)
                    {
                        if (from.TryGetValue(track.Keys[i].Id, out float start))
                        {
                            yield return (track, i, start);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Where key <paramref name="index"/>, at <paramref name="start"/> before the edit, may go: a gap clear of a neighbour
        /// left out of the edit (or where it is, when nearer already), and inside the clip.
        /// </summary>
        private void Bounds(ActionClipTrack track, int index, float start, IReadOnlyDictionary<int, float> from, float gap, out float min, out float max)
        {
            List<ActionClipKey> keys = track.Keys;
            min = 0f;
            max = HasTiming ? _length : float.MaxValue;
            if (index > 0 && !from.ContainsKey(keys[index - 1].Id))
            {
                min = keys[index - 1].Time + gap;
            }

            if (index + 1 < keys.Count && !from.ContainsKey(keys[index + 1].Id))
            {
                max = keys[index + 1].Time - gap;
            }

            min = Mathf.Min(min, start);
            max = Mathf.Max(max, start);
        }

        private void SetTimes(IReadOnlyDictionary<int, float> from, Func<float, float> time)
        {
            foreach (ActionClipKey key in AllKeys())
            {
                if (from.TryGetValue(key.Id, out float start))
                {
                    key.Time = time(start);
                }
            }

            Touch();
        }
    }
}
