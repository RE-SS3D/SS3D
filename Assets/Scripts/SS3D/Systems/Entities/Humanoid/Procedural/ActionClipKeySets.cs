using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Edits on a set of keys at once (the timeline's selection), named by their ids across the clip's arms. Keys sit on whole take
    /// frames (<see cref="ActionClip.OnFrame"/>, the clip's end counting as one): a drag and a merge put them there, and
    /// <see cref="SnapKeys"/> puts back any that a change of the clip's timing left between two.
    /// </summary>
    public static class ActionClipKeySets
    {
        /// <summary>
        /// Every key onto its nearest frame; where two keys of a track come to share one, the one that was nearer it stays (a later
        /// one on a tie). Returns how many keys moved or went.
        /// </summary>
        public static int SnapKeys(this ActionClip clip, float frame)
        {
            float end = clip.HasTiming ? clip.Length : float.MaxValue;
            int changed = 0;
            foreach (ActionClipArm arm in clip.Arms)
            {
                foreach (ActionClipTrack track in arm.Tracks)
                {
                    List<ActionClipKey> keys = track.Keys;
                    List<float> off = new(keys.Count);
                    foreach (ActionClipKey key in keys)
                    {
                        float on = ActionClip.OnFrame(key.Time, end, frame);
                        off.Add(Mathf.Abs(on - key.Time));
                        changed += off[off.Count - 1] > 1e-5f ? 1 : 0;
                        key.Time = on;
                    }

                    for (int i = keys.Count - 1; i > 0; i--)
                    {
                        if (keys[i].Time - keys[i - 1].Time < frame * 0.5f)
                        {
                            int gone = off[i] < off[i - 1] ? i - 1 : off[i - 1] < off[i] ? i : i - 1;
                            keys.RemoveAt(gone);
                            off.RemoveAt(gone);
                            changed++;
                        }
                    }
                }
            }

            if (changed > 0)
            {
                clip.Touch();
            }

            return changed;
        }

        /// <summary>
        /// A dopesheet's drag on arm <paramref name="armIndex"/>: its keys as <paramref name="before"/> has them, those
        /// <paramref name="ids"/> names moved by <paramref name="delta"/> together (as far as the clip's ends let every one), and a
        /// key one of them lands on gone. Each call starts from <paramref name="before"/>, so passing over a key does not lose it.
        /// Returns the move made.
        /// </summary>
        public static float DragKeys(this ActionClip clip, int armIndex, ActionClipArm before, ICollection<int> ids, float delta, float frame)
        {
            float end = clip.HasTiming ? clip.Length : float.MaxValue;
            float low = float.NegativeInfinity;
            float high = float.PositiveInfinity;
            foreach (ActionClipTrack track in before.Tracks)
            {
                foreach (ActionClipKey key in track.Keys)
                {
                    if (ids.Contains(key.Id))
                    {
                        low = Mathf.Max(low, -key.Time);
                        high = Mathf.Min(high, end - key.Time);
                    }
                }
            }

            if (float.IsNegativeInfinity(low))
            {
                return 0f;
            }

            float move = Mathf.Clamp(delta, low, Mathf.Max(low, high));
            foreach (ActionClipTrack track in clip.Arms[armIndex].Tracks)
            {
                ActionClipTrack original = before.Track(track.Channel);
                if (original == null)
                {
                    continue;
                }

                List<ActionClipKey> moved = new();
                List<ActionClipKey> left = new();
                foreach (ActionClipKey key in original.Keys)
                {
                    ActionClipKey copy = key.Clone();
                    if (ids.Contains(copy.Id))
                    {
                        copy.Time = ActionClip.OnFrame(copy.Time + move, end, frame);
                        moved.Add(copy);
                    }
                    else
                    {
                        left.Add(copy);
                    }
                }

                left.RemoveAll(key => moved.Exists(other => Mathf.Abs(other.Time - key.Time) < frame * 0.5f));
                track.Keys.Clear();
                track.Keys.AddRange(left);
                track.Keys.AddRange(moved);
                track.Keys.Sort((x, y) => x.Time.CompareTo(y.Time));
            }

            clip.Touch();
            return move;
        }

        /// <summary>
        /// Removes the keys <paramref name="ids"/> names; a track all of whose keys are named keeps its first. Returns how many went;
        /// <paramref name="kept"/> is how many stayed to keep a track keyed.
        /// </summary>
        public static int RemoveKeys(this ActionClip clip, ICollection<int> ids, out int kept)
        {
            int removed = 0;
            kept = 0;
            foreach (ActionClipArm arm in clip.Arms)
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
                clip.Touch();
            }

            return removed;
        }

        /// <summary>
        /// Makes the keys <paramref name="ids"/> names one moment, at <paramref name="time"/>: on each track with named keys one
        /// stays and its other named ones go. A key already at that moment is the one that stays, as it is; else the named one
        /// nearest goes there, standing for several with <paramref name="valueAt"/>'s value (the clip's motion then). The keys that
        /// stayed go into <paramref name="into"/>. Returns how many keys moved or went.
        /// </summary>
        public static int MergeKeys(this ActionClip clip, ICollection<int> ids, float time, float frame, Func<ActionClipTrack, ActionClipKey> valueAt, ICollection<int> into)
        {
            int changed = 0;
            foreach (ActionClipArm arm in clip.Arms)
            {
                foreach (ActionClipTrack track in arm.Tracks)
                {
                    List<ActionClipKey> named = track.Keys.FindAll(key => ids.Contains(key.Id));
                    if (named.Count == 0)
                    {
                        continue;
                    }

                    int there = track.KeyAt(time, frame * 0.5f);
                    ActionClipKey kept = there >= 0 ? track.Keys[there] : null;
                    if (kept == null)
                    {
                        named.Sort((x, y) => Mathf.Abs(x.Time - time).CompareTo(Mathf.Abs(y.Time - time)));
                        kept = named[0];
                        if (named.Count > 1)
                        {
                            ActionClipKey value = valueAt(track);
                            kept.Point = value.Point;
                            kept.Rotations = (Quaternion[])value.Rotations.Clone();
                        }

                        kept.Time = time;
                        changed++;
                    }

                    changed += track.Keys.RemoveAll(key => key != kept && ids.Contains(key.Id));
                    track.Keys.Sort((x, y) => x.Time.CompareTo(y.Time));
                    into.Add(kept.Id);
                }
            }

            clip.Touch();
            return changed;
        }

        /// <summary>The keys <paramref name="ids"/> names ease on to their next by <paramref name="ease"/> (CUSTOM: by <paramref name="handles"/>).</summary>
        public static void SetEase(this ActionClip clip, ICollection<int> ids, ActionClipEase ease, Vector4 handles)
        {
            foreach (ActionClipKey key in clip.AllKeys())
            {
                if (ids.Contains(key.Id))
                {
                    key.Ease = ease;
                    key.Handles = ease == ActionClipEase.Custom ? ActionClipEasing.Clamped(handles) : Vector4.zero;
                }
            }

            clip.Touch();
        }

        /// <summary>The key with id <paramref name="id"/> and its track, or null.</summary>
        public static ActionClipKey FindKey(this ActionClip clip, int id, out ActionClipTrack track)
        {
            foreach (ActionClipArm arm in clip.Arms)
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
    }
}
