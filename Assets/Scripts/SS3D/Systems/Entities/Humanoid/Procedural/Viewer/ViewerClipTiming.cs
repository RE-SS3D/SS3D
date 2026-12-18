using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The clip's own timing, edited: the picked keys' stretch, when they are whole moments (<see cref="ViewerKeySelection.WholeMoments"/>),
    /// played in a share of its time (0.5 twice as fast, 2 half as fast, everything after it moving with its end and the take's
    /// body with it), the marks dragged, and the blends and length typed. Each edit is one undo step and starts the action again
    /// on the body (<see cref="ViewerActionStage.Reload"/>), held where it was.
    /// </summary>
    internal sealed class ViewerClipTiming
    {
        /// <summary>The quick choices of the stretch's new time, as a share of its time now.</summary>
        internal static readonly float[] Factors = { 0.4f, 0.5f, 0.75f, 1.5f, 2f };

        private readonly ViewerClipEditor _editor;

        internal ViewerClipTiming(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        /// <summary>The picked keys are whole moments over a stretch of time: STRETCH TIME plays it faster or slower.</summary>
        internal bool HasRange => _editor.Selection.WholeMoments() && Range(out float from, out float to) && to > from;

        /// <summary>The share typed for the stretch's new time.</summary>
        internal float Factor { get; set; } = 0.5f;

        /// <summary>Picks every track's keys between <paramref name="a"/> and <paramref name="b"/> (either order): their stretch.</summary>
        internal void SelectRange(float a, float b) => _editor.Selection.PickTime(a, b);

        internal void ClearRange() => _editor.Selection.Clear();

        /// <summary>The picked keys' first and last times.</summary>
        internal bool Range(out float from, out float to) => _editor.Selection.Span(out from, out to);

        /// <summary>The stretch plays in <paramref name="factor"/> times its time; its keys stay picked.</summary>
        internal void RetimeRange(float factor)
        {
            ActionClip clip = TimedClip();
            if (clip == null || !HasRange || factor <= 0.01f || Mathf.Approximately(factor, 1f) || !Range(out float from, out float to))
            {
                return;
            }

            float held = _editor.Stage.Time;
            _editor.Edits.Change("a stretch", () => clip.Retime(from, to, factor));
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

            if (Mathf.Abs(clip.Marks[index].Time - time) < 1e-5f)
            {
                return;
            }

            _editor.Edits.Change("a mark", () => clip.SetMark(index, time));
            Restart(_editor.Stage.Time);
        }

        internal float Length => _editor.Clip?.Length ?? 0f;

        internal float BlendIn => _editor.Clip?.BlendInSeconds ?? 0f;

        internal float BlendOutStart => _editor.Clip?.BlendOutStart ?? 0f;

        internal float BlendOut => _editor.Clip?.BlendOutSeconds ?? 0f;

        /// <summary>
        /// Plays the whole clip in <paramref name="length"/> seconds (<see cref="ActionClip.Rescale"/>): shorter is faster. The playhead
        /// keeps its place in the motion.
        /// </summary>
        internal void SetLength(float length)
        {
            float before = Length;
            if (before <= 0f || Mathf.Approximately(length, before))
            {
                return;
            }

            float share = _editor.Stage.Time / before;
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

            _editor.Edits.Change("timing", () => change(clip));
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
