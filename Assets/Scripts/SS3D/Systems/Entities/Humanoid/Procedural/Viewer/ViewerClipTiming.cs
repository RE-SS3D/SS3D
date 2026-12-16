using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The clip's own timing, edited: a stretch of keys picked on the timeline's SPEED row and played in a share of its time (0.5 twice
    /// as fast, 2 half as fast, everything after it moving with its end), the marks dragged, and the blends and length typed. Each
    /// edit is one undo step and starts the action again on the body (<see cref="ViewerActionStage.Reload"/>), held where it was.
    /// </summary>
    internal sealed class ViewerClipTiming
    {
        /// <summary>The picked stretch's colour, on the timeline and on the keys' crosses in the view.</summary>
        internal static readonly Color RangeColor = new(0.45f, 0.9f, 1f);

        /// <summary>The quick choices of the stretch's new time, as a share of its time now.</summary>
        internal static readonly float[] Factors = { 0.4f, 0.5f, 0.75f, 1.5f, 2f };

        private readonly ViewerClipEditor _editor;

        internal ViewerClipTiming(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        /// <summary>The picked stretch: from its first key to its last (NaN with none).</summary>
        internal float RangeFrom { get; private set; } = float.NaN;

        internal float RangeTo { get; private set; } = float.NaN;

        internal bool HasRange => !float.IsNaN(RangeFrom) && RangeTo > RangeFrom;

        /// <summary>The share typed for the stretch's new time.</summary>
        internal float Factor { get; set; } = 0.5f;

        internal bool InRange(float time) => HasRange && time >= RangeFrom - 1e-4f && time <= RangeTo + 1e-4f;

        /// <summary>The edited arm's keys between <paramref name="a"/> and <paramref name="b"/> (either order) become the stretch: two at least.</summary>
        internal void SelectRange(float a, float b)
        {
            ActionClipArm arm = _editor.EditArm;
            ClearRange();
            if (arm == null)
            {
                return;
            }

            float low = Mathf.Min(a, b) - 1e-4f;
            float high = Mathf.Max(a, b) + 1e-4f;
            float first = float.NaN;
            float last = float.NaN;
            int count = 0;
            foreach (ActionClipKey key in arm.Keys)
            {
                if (key.Time >= low && key.Time <= high)
                {
                    first = float.IsNaN(first) ? key.Time : first;
                    last = key.Time;
                    count++;
                }
            }

            if (count >= 2 && last > first)
            {
                RangeFrom = first;
                RangeTo = last;
            }
        }

        internal void ClearRange()
        {
            RangeFrom = float.NaN;
            RangeTo = float.NaN;
        }

        /// <summary>The stretch plays in <paramref name="factor"/> times its time; it stays picked at its new length.</summary>
        internal void RetimeRange(float factor)
        {
            ActionClip clip = TimedClip();
            if (clip == null || !HasRange || factor <= 0.01f || Mathf.Approximately(factor, 1f))
            {
                return;
            }

            _editor.PushUndo();
            float held = _editor.Stage.Time;
            float from = RangeFrom;
            float to = RangeTo;
            clip.Retime(from, to, factor);
            RangeTo = from + ((to - from) * factor);
            _editor.Edited();
            Restart(ActionClip.Stretch(held, from, to, factor));
            _editor.Setup.Say($"Keys {from:0.000}-{to:0.000} s now take {(to - from) * factor:0.000} s (x{factor:0.##}).", ViewerStatusKind.Ok);
        }

        /// <summary>Mark <paramref name="index"/> moved to <paramref name="time"/> (a dragged flag let go).</summary>
        internal void MoveMark(int index, float time)
        {
            ActionClip clip = TimedClip();
            if (clip == null || index < 0 || index >= clip.Marks.Count)
            {
                return;
            }

            _editor.PushUndo();
            clip.SetMark(index, time);
            _editor.Edited();
            Restart(_editor.Stage.Time);
        }

        internal float Length => _editor.Clip?.Length ?? 0f;

        internal float BlendIn => _editor.Clip?.BlendInSeconds ?? 0f;

        internal float BlendOutStart => _editor.Clip?.BlendOutStart ?? 0f;

        internal float BlendOut => _editor.Clip?.BlendOutSeconds ?? 0f;

        /// <summary>
        /// Plays the whole clip in <paramref name="length"/> seconds (<see cref="ActionClip.Rescale"/>): shorter is faster. The playhead
        /// keeps its place in the motion; a picked stretch is dropped (its times no longer hold).
        /// </summary>
        internal void SetLength(float length)
        {
            float before = Length;
            if (before <= 0f || Mathf.Approximately(length, before))
            {
                return;
            }

            float share = _editor.Stage.Time / before;
            ClearRange();
            Edit(clip => clip.Rescale(length), true, clip => share * clip.Length);
        }

        internal void SetBlendIn(float seconds) =>
            Edit(clip => clip.SetBlends(seconds, clip.BlendOutStart, clip.BlendOutSeconds), !Mathf.Approximately(seconds, BlendIn));

        internal void SetBlendOutStart(float time) =>
            Edit(clip => clip.SetBlends(clip.BlendInSeconds, time, clip.BlendOutSeconds), !Mathf.Approximately(time, BlendOutStart));

        internal void SetBlendOut(float seconds) =>
            Edit(clip => clip.SetBlends(clip.BlendInSeconds, clip.BlendOutStart, seconds), !Mathf.Approximately(seconds, BlendOut));

        private void Edit(System.Action<ActionClip> change, bool changes, System.Func<ActionClip, float> holdAt = null)
        {
            ActionClip clip = TimedClip();
            if (clip == null || !changes)
            {
                return;
            }

            _editor.PushUndo();
            change(clip);
            _editor.Edited();
            Restart(holdAt != null ? holdAt(clip) : Mathf.Min(_editor.Stage.Time, clip.Length));
        }

        /// <summary>The clip, given its take's timing first if it had none of its own.</summary>
        private ActionClip TimedClip()
        {
            ActionClip clip = _editor.Clip;
            HumanoidAction take = _editor.Stage.Take;
            if (clip != null && !clip.HasTiming && take != null)
            {
                clip.TakeTiming(take);
            }

            return clip != null && clip.HasTiming ? clip : null;
        }

        /// <summary>The body plays the action again on the new timing, held at <paramref name="time"/> (or playing on, if it was).</summary>
        private void Restart(float time) => _editor.Stage.ReloadAt(time);
    }
}
