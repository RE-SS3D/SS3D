using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The keys picked on the timeline, by id, on the edited arm: a click picks one (a KEYS row moment picks every track's key
    /// there), Shift adds, a box picks what it covers. The picked keys are moved, merged, deleted, and given a
    /// timing curve together. Kept with each undo step (<see cref="ViewerClipView.Selected"/>); ids gone from the clip drop out.
    /// The playhead does not follow a pick.
    /// </summary>
    internal sealed class ViewerKeySelection
    {
        private const float DoubleClickSeconds = 0.35f;

        private readonly ViewerClipEditor _editor;
        private readonly HashSet<int> _ids = new();
        private float _lastPress = float.NaN;
        private float _lastPressAt;

        internal ViewerKeySelection(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        internal int Count => _ids.Count;

        internal bool Any => _ids.Count > 0;

        /// <summary>The picked ids (the set itself: read it, change it through this class).</summary>
        internal IReadOnlyCollection<int> Ids => _ids;

        internal bool Contains(int id) => _ids.Contains(id);

        /// <summary>The picked ids as an undo step keeps them.</summary>
        internal int[] Snapshot()
        {
            int[] ids = new int[_ids.Count];
            _ids.CopyTo(ids);
            return ids;
        }

        internal void Clear() => _ids.Clear();

        /// <summary>A press on a key at <paramref name="time"/> (a cross, or on the timeline): true when it is the second on it within a moment.</summary>
        internal bool SecondPress(float time)
        {
            float now = Time.unscaledTime;
            bool second = Mathf.Abs(time - _lastPress) < 1e-4f && now - _lastPressAt <= DoubleClickSeconds;
            _lastPress = second ? float.NaN : time;
            _lastPressAt = now;
            return second;
        }

        /// <summary>The picked keys become <paramref name="ids"/> (an undo step's).</summary>
        internal void Set(IEnumerable<int> ids)
        {
            _ids.Clear();
            if (ids != null)
            {
                _ids.UnionWith(ids);
            }
        }

        /// <summary>Picks key <paramref name="id"/>, alone or (<paramref name="add"/>) toggled in the picked set.</summary>
        internal void Pick(int id, bool add)
        {
            if (!add)
            {
                _ids.Clear();
                _ids.Add(id);
            }
            else if (!_ids.Remove(id))
            {
                _ids.Add(id);
            }
        }

        /// <summary>Picks every track's key at <paramref name="time"/>: alone, or (<paramref name="add"/>) toggled as a whole.</summary>
        internal void PickMoment(float time, bool add)
        {
            List<int> moment = Moment(time);
            bool all = moment.TrueForAll(_ids.Contains);
            if (!add)
            {
                _ids.Clear();
                _ids.UnionWith(moment);
            }
            else if (all)
            {
                _ids.ExceptWith(moment);
            }
            else
            {
                _ids.UnionWith(moment);
            }
        }

        /// <summary>Every key of the tracks <paramref name="channels"/> between <paramref name="from"/> and <paramref name="to"/>.</summary>
        internal void PickBox(float from, float to, ICollection<ActionClipChannel> channels, bool add)
        {
            if (!add)
            {
                _ids.Clear();
            }

            ActionClipArm arm = _editor.EditArm;
            if (arm == null)
            {
                return;
            }

            float low = Mathf.Min(from, to) - 1e-4f;
            float high = Mathf.Max(from, to) + 1e-4f;
            foreach (ActionClipTrack track in arm.Tracks)
            {
                if (!channels.Contains(track.Channel))
                {
                    continue;
                }

                foreach (ActionClipKey key in track.Keys)
                {
                    if (key.Time >= low && key.Time <= high)
                    {
                        _ids.Add(key.Id);
                    }
                }
            }
        }

        /// <summary>Every key of the edited arm between <paramref name="from"/> and <paramref name="to"/>, every track's.</summary>
        internal void PickTime(float from, float to)
        {
            List<ActionClipChannel> all = new();
            ActionClipArm arm = _editor.EditArm;
            foreach (ActionClipTrack track in arm != null ? arm.Tracks : new List<ActionClipTrack>())
            {
                all.Add(track.Channel);
            }

            PickBox(from, to, all, false);
        }

        /// <summary>Every track's key at <paramref name="time"/> is picked (and there is one).</summary>
        internal bool MomentPicked(float time)
        {
            List<int> moment = Moment(time);
            return moment.Count > 0 && moment.TrueForAll(_ids.Contains);
        }

        /// <summary>The picked keys, each with its track, on the edited arm.</summary>
        internal IEnumerable<(ActionClipTrack Track, int Index)> Keys()
        {
            ActionClipArm arm = _editor.EditArm;
            if (arm == null || _ids.Count == 0)
            {
                yield break;
            }

            foreach (ActionClipTrack track in arm.Tracks)
            {
                for (int i = 0; i < track.Keys.Count; i++)
                {
                    if (_ids.Contains(track.Keys[i].Id))
                    {
                        yield return (track, i);
                    }
                }
            }
        }

        /// <summary>The picked keys' first and last times; false with none.</summary>
        internal bool Span(out float from, out float to)
        {
            from = float.PositiveInfinity;
            to = float.NegativeInfinity;
            foreach ((ActionClipTrack track, int index) in Keys())
            {
                from = Mathf.Min(from, track.Keys[index].Time);
                to = Mathf.Max(to, track.Keys[index].Time);
            }

            return from <= to;
        }

        /// <summary>
        /// The picked keys are whole moments: every track's key at each picked time is picked, so the stretch between the first
        /// and last can be played faster or slower as a whole (<see cref="ViewerClipTiming.RetimeRange"/>).
        /// </summary>
        internal bool WholeMoments()
        {
            ActionClipArm arm = _editor.EditArm;
            if (arm == null || _ids.Count == 0)
            {
                return false;
            }

            foreach ((ActionClipTrack track, int index) in Keys())
            {
                if (!MomentPicked(track.Keys[index].Time))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Drops ids no longer on the edited arm (deleted, undone, another arm picked).</summary>
        internal void Prune()
        {
            if (_ids.Count == 0)
            {
                return;
            }

            HashSet<int> present = new();
            foreach ((ActionClipTrack track, int index) in Keys())
            {
                present.Add(track.Keys[index].Id);
            }

            _ids.IntersectWith(present);
        }

        /// <summary>The picked keys ease on to their next by <paramref name="ease"/> (CUSTOM: <paramref name="handles"/>): one undo step.</summary>
        internal void SetEase(ActionClipEase ease, Vector4 handles = default)
        {
            ActionClip clip = _editor.Clip;
            if (clip == null || _ids.Count == 0)
            {
                return;
            }

            HashSet<int> ids = new(_ids);
            _editor.Edits.Change("a curve", () => clip.SetEase(ids, ease, handles));
        }

        /// <summary>As <see cref="SetEase"/>, inside an edit already open (a curve handle's drag).</summary>
        internal void SetEaseNow(ActionClipEase ease, Vector4 handles)
        {
            ActionClip clip = _editor.Clip;
            if (clip != null && _ids.Count > 0)
            {
                clip.SetEase(_ids, ease, handles);
            }
        }

        /// <summary>The ease every picked key shares, or null when they differ (or none is picked).</summary>
        internal ActionClipEase? SharedEase()
        {
            ActionClipEase? shared = null;
            foreach ((ActionClipTrack track, int index) in Keys())
            {
                ActionClipEase ease = track.Keys[index].Ease;
                if (shared.HasValue && shared.Value != ease)
                {
                    return null;
                }

                shared = ease;
            }

            return shared;
        }

        /// <summary>
        /// The picked keys become one moment (<see cref="ActionClip.MergeKeys"/>): that of the picked key at <paramref name="at"/>
        /// (the one right-clicked), else of the one nearest the playhead. The merged keys stay picked, the playhead on them. One
        /// undo step.
        /// </summary>
        internal void Merge(float at = float.NaN)
        {
            ActionClip clip = _editor.Clip;
            ActionClipArm arm = _editor.EditArm;
            if (clip == null || arm == null || _ids.Count < 2 || !_editor.TryPath(out PreparedClip path))
            {
                _editor.Bench.Say("Pick two keys or more to merge.", ViewerStatusKind.Info);
                return;
            }

            float near = float.IsNaN(at) ? _editor.Stage.Time : at;
            float time = near;
            float nearest = float.PositiveInfinity;
            foreach ((ActionClipTrack track, int index) in Keys())
            {
                float away = Mathf.Abs(track.Keys[index].Time - near);
                if (away < nearest)
                {
                    nearest = away;
                    time = track.Keys[index].Time;
                }
            }

            // Each track's value there, read before any key goes.
            float frame = ViewerActionStage.FrameSeconds;
            ActionClipPose there = new ViewerClipPose(clip, _editor.ArmIndex, path, time, ViewerClipEditor.KeyTolerance).ToPose();
            Dictionary<ActionClipTrack, ActionClipKey> values = new();
            foreach (ActionClipTrack track in arm.Tracks)
            {
                values[track] = there.KeyFor(track, arm.Pivot, arm.Reach);
            }

            HashSet<int> ids = new(_ids);
            List<int> stayed = new();
            int changed = 0;
            _editor.Edits.Change("merge keys", () => changed = clip.MergeKeys(ids, time, frame, track => values[track], stayed));
            Set(stayed);
            _editor.Stage.Hold(time);
            _editor.Bench.Say(changed > 0 ? $"Merged at F {time / frame:0.#}." : "Already one key a track there.",
                changed > 0 ? ViewerStatusKind.Ok : ViewerStatusKind.Info);
        }

        /// <summary>Deletes the picked keys (each track keeps one): one undo step.</summary>
        internal void Delete()
        {
            ActionClip clip = _editor.Clip;
            if (clip == null || _ids.Count == 0)
            {
                return;
            }

            HashSet<int> ids = new(_ids);
            int removed = 0;
            int kept = 0;
            _editor.Edits.Change("delete keys", () => removed = clip.RemoveKeys(ids, out kept));
            Prune();
            _editor.Bench.Say(kept > 0 ? $"Deleted {removed} keys; {kept} kept, a track keeps one at least." : $"Deleted {removed} keys.",
                kept > 0 ? ViewerStatusKind.Info : ViewerStatusKind.Ok);
        }

        /// <summary>The ids of every track's key at <paramref name="time"/> on the edited arm.</summary>
        private List<int> Moment(float time)
        {
            List<int> ids = new();
            ActionClipArm arm = _editor.EditArm;
            if (arm == null)
            {
                return ids;
            }

            foreach (ActionClipTrack track in arm.Tracks)
            {
                int index = track.KeyAt(time, ViewerClipEditor.KeyTolerance);
                if (index >= 0)
                {
                    ids.Add(track.Keys[index].Id);
                }
            }

            return ids;
        }
    }
}
