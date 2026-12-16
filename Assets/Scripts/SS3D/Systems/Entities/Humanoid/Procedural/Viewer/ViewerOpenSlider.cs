using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The KEY tab's open-ness slider: drags the selected key's hand from a fist to open
    /// (<see cref="ViewerClipKeyTools.SetOpenness"/>), the whole slide one edit (<see cref="ViewerClipEdits.Begin"/>), one
    /// undo step; Esc puts the hand back. Between slides it shows how open the key's hand is; without a key it is off.
    /// </summary>
    internal sealed class ViewerOpenSlider
    {
        private readonly ViewerClipEditor _editor;
        private readonly ViewerClipKeyTools _tools;
        private VisualElement _row;
        private VisualElement _track;
        private VisualElement _fill;
        private VisualElement _knob;
        private Label _value;
        private bool _sliding;
        private int _edit;

        internal ViewerOpenSlider(ViewerClipEditor editor)
        {
            _editor = editor;
            _tools = editor.Tools;
        }

        internal void Build(VisualElement parent)
        {
            _row = El(parent, "ih-open", "ih-hue-shove");
            Txt(_row, "FIST", "ih-open__end");
            _track = El(_row, "ih-open__track");
            _fill = El(_track, "ih-open__fill");
            _knob = El(_track, "ih-open__knob");
            Txt(_row, "OPEN", "ih-open__end");
            _value = Txt(_row, string.Empty, "ih-open__value");
            _track.RegisterCallback<PointerDownEvent>(OnDown);
            _track.RegisterCallback<PointerMoveEvent>(OnMove);
            _track.RegisterCallback<PointerUpEvent>(OnUp);
            _track.RegisterCallback<PointerCaptureOutEvent>(_ => EndSlide());
        }

        internal void Refresh()
        {
            float open = _tools.Openness;
            _row.EnableInClassList("is-off", open < 0f);
            if (!_sliding)
            {
                Show(Mathf.Max(0f, open));
                _value.text = open < 0f ? "-" : _value.text;
            }
        }

        private void OnDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || _tools.Openness < 0f)
            {
                return;
            }

            _edit = _editor.Edits.Begin("the hand's open-ness");
            _sliding = true;
            _track.CapturePointer(evt.pointerId);
            Slide(evt.localPosition.x);
            evt.StopPropagation();
        }

        private void OnMove(PointerMoveEvent evt)
        {
            if (!_sliding || !_track.HasPointerCapture(evt.pointerId))
            {
                return;
            }

            if (!_editor.Edits.Owns(_edit))
            {
                // Cancelled (Esc): the hand is back; the rest of the slide does nothing.
                _sliding = false;
                return;
            }

            Slide(evt.localPosition.x);
        }

        private void OnUp(PointerUpEvent evt)
        {
            if (_track.HasPointerCapture(evt.pointerId))
            {
                _track.ReleasePointer(evt.pointerId);
            }

            EndSlide();
        }

        private void EndSlide()
        {
            if (_editor.Edits.Owns(_edit))
            {
                _editor.Edits.End();
            }

            _edit = 0;
            _sliding = false;
        }

        private void Slide(float x)
        {
            float width = _track.resolvedStyle.width;
            float open = width > 0f ? Mathf.Clamp01(x / width) : 0f;
            _tools.SetOpenness(open);
            Show(open);
        }

        private void Show(float open)
        {
            _fill.style.width = Length.Percent(open * 100f);
            _knob.style.left = Length.Percent(open * 100f);
            _value.text = $"{Mathf.RoundToInt(open * 100f)}%";
        }
    }
}
