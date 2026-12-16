using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Shell.Hud
{
    /// <summary>
    /// A screen-sized, pick-through wrapper around one HUD element. It draws the element at its <see cref="HudSettings"/>
    /// scale and carries the move <see cref="HudLayout"/> gives it to clear the others (its <see cref="HudMover"/>), as a
    /// translate on itself, so the element's own styles (a centring translate, say) stay untouched. Two ways to scale:
    /// <list type="bullet">
    /// <item><see cref="Zone"/>: the element grows from its anchored corner and keeps its insets (the Main HUD zones, the
    /// ability bar).</item>
    /// <item><see cref="Screen"/>: the frame is a smaller screen scaled up to fill the real one, so a surface that lays
    /// itself out over the whole screen in code (the OOC column, storage panels, radio cards and banner) scales with its
    /// insets and keeps every sum in its own coordinates. Pointer maths there must go through <c>WorldToLocal</c>.</item>
    /// </list>
    /// </summary>
    public sealed class HudFrame : VisualElement
    {
        /// <summary>A subtree with this class is left out of its element's footprint (a name that shows on hover).</summary>
        public const string FootprintIgnoreClass = "hud-footprint-ignore";

        private readonly bool _screenMode;
        private readonly VisualElement _zone;
        private readonly HudMover _mover;
        private float _scale = float.NaN;

        private HudFrame(HudElement element, HudPush push, VisualElement zone, TransformOrigin origin)
        {
            _zone = zone;
            _screenMode = zone == null;
            name = "hud-frame-" + element;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.top = 0f;
            if (_screenMode)
            {
                style.transformOrigin = new TransformOrigin(0f, 0f, 0f);
            }
            else
            {
                style.right = 0f;
                style.bottom = 0f;
                _zone.style.transformOrigin = origin;
                Add(_zone);
            }

            ApplyScale(HudSettings.Current.ScaleOf(element));
            _mover = new HudMover(this, element, push)
            {
                Footprint = zone,
                BeforeTick = () => ApplyScale(HudSettings.Current.ScaleOf(Element)),
            };
        }

        public HudElement Element => _mover.Element;

        /// <summary>
        /// Raised after the move <see cref="HudLayout"/> gave the frame changes: its translate, in its parent's pixels
        /// (divide by the frame's scale for its own). A surface that sizes itself to the screen can fit what's left.
        /// </summary>
        public event Action<Vector2> Moved
        {
            add => _mover.Moved += value;
            remove => _mover.Moved -= value;
        }

        public HudPush Push => _mover.Push;

        /// <summary>
        /// What the element covers on screen when <see cref="HudLayout"/> checks overlaps: every part of it that draws
        /// something. Null means the whole element (the zone, or everything in a screen frame).
        /// </summary>
        public VisualElement Footprint
        {
            get => _mover.Footprint;
            set => _mover.Footprint = value ?? _zone;
        }

        /// <summary>
        /// Wraps <paramref name="zone"/> (positioned in its own USS) in a new frame added to <paramref name="parent"/>; the zone
        /// scales about <paramref name="origin"/>, the corner its USS anchors.
        /// </summary>
        public static HudFrame Zone(VisualElement parent, VisualElement zone, HudElement element, HudPush push, TransformOrigin origin)
        {
            HudFrame frame = new(element, push, zone, origin);
            parent.Add(frame);
            return frame;
        }

        /// <summary>
        /// The screen frame for <paramref name="element"/> in <paramref name="parent"/>, made the first time; add the
        /// surface's full-screen root to it instead of to the layer.
        /// </summary>
        public static HudFrame Screen(VisualElement parent, HudElement element, HudPush push)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                if (parent[i] is HudFrame existing && existing.Element == element && existing._screenMode)
                {
                    return existing;
                }
            }

            HudFrame frame = new(element, push, null, default);
            parent.Add(frame);
            return frame;
        }

        /// <summary>A zone's anchored corner as percentages of its box: (0, 0) top left, (100, 100) bottom right.</summary>
        public static TransformOrigin Origin(float xPercent, float yPercent) => new(Length.Percent(xPercent), Length.Percent(yPercent), 0f);

        private void ApplyScale(float scale)
        {
            if (Mathf.Approximately(scale, _scale))
            {
                return;
            }

            _scale = scale;
            if (_screenMode)
            {
                // A screen 1/scale the size, drawn scaled back up to fill the real one.
                style.width = Length.Percent(100f / scale);
                style.height = Length.Percent(100f / scale);
                style.scale = new Scale(new Vector2(scale, scale));
            }
            else
            {
                _zone.style.scale = new Scale(new Vector2(scale, scale));
            }
        }
    }
}
