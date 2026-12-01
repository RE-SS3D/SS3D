using SS3D.Systems.Gamemodes;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// The disk pinpointer readout above the hands (MVP1 M14, plan <c>disk-pinpointer.plan.md</c> Decisions 1–3):
    /// shown only while a hand holds a pinpointer, an arrow toward the disk that turns with the camera, a centred dot
    /// once it's Reached, a question mark while Unknown, a dimmed "Off" while switched off, and the band in words. Deviates from <c>main-hud.md</c> §4,
    /// whose bottom-center zone doesn't list it (recorded in the inventory system map).
    /// </summary>
    public sealed class PinpointerChip : VisualElement
    {
        private readonly VisualElement _arrow;
        private readonly VisualElement _dot;
        private readonly Label _unknown;
        private readonly Label _band;
        private PinpointerBand _shownBand = (PinpointerBand)255;
        private bool _shown;

        public PinpointerChip()
        {
            AddToClassList("pinpointer-chip");
            pickingMode = PickingMode.Ignore;
            style.display = DisplayStyle.None;

            VisualElement well = new();
            well.AddToClassList("pinpointer-chip__well");
            well.pickingMode = PickingMode.Ignore;

            _arrow = new VisualElement();
            _arrow.AddToClassList("pinpointer-chip__arrow");
            _arrow.pickingMode = PickingMode.Ignore;
            _arrow.generateVisualContent += DrawArrow;

            _dot = new VisualElement();
            _dot.AddToClassList("pinpointer-chip__dot");
            _dot.pickingMode = PickingMode.Ignore;

            _unknown = new Label("?");
            _unknown.AddToClassList("pinpointer-chip__unknown");
            _unknown.AddToClassList("font-arcade");
            _unknown.pickingMode = PickingMode.Ignore;

            well.Add(_arrow);
            well.Add(_dot);
            well.Add(_unknown);

            _band = new Label();
            _band.AddToClassList("pinpointer-chip__band");
            _band.AddToClassList("font-arcade");
            _band.pickingMode = PickingMode.Ignore;

            Add(well);
            Add(_band);
        }

        /// <summary>Hide the chip (no pinpointer in hand).</summary>
        public void Hide()
        {
            if (!_shown)
                return;

            _shown = false;
            style.display = DisplayStyle.None;
        }

        /// <summary>Show <paramref name="reading"/>, with the arrow turned for a camera facing <paramref name="cameraYaw"/>. Called every frame.</summary>
        public void Show(PinpointerReading reading, float cameraYaw)
        {
            if (!_shown)
            {
                _shown = true;
                style.display = DisplayStyle.Flex;
            }

            if (reading.Band != _shownBand)
            {
                _shownBand = reading.Band;
                bool pointing = reading.Band is PinpointerBand.Close or PinpointerBand.Medium or PinpointerBand.Far;
                _arrow.style.display = pointing ? DisplayStyle.Flex : DisplayStyle.None;
                _dot.style.display = reading.Band == PinpointerBand.Reached ? DisplayStyle.Flex : DisplayStyle.None;
                bool blank = reading.Band is PinpointerBand.Unknown or PinpointerBand.Off;
                _unknown.style.display = blank ? DisplayStyle.Flex : DisplayStyle.None;
                _unknown.text = reading.Band == PinpointerBand.Off ? "–" : "?";
                _band.text = BandText(reading.Band);
                EnableInClassList("pinpointer-chip--reached", reading.Band == PinpointerBand.Reached);
                EnableInClassList("pinpointer-chip--close", reading.Band == PinpointerBand.Close);
                EnableInClassList("pinpointer-chip--off", reading.Band == PinpointerBand.Off);
                _arrow.MarkDirtyRepaint(); // the fill reads the band's color
            }

            if (_arrow.style.display == DisplayStyle.Flex)
            {
                float angle = PinpointerRules.ScreenAngle(reading.WorldYaw, cameraYaw);
                _arrow.style.rotate = new Rotate(new Angle(angle, AngleUnit.Degree));
            }
        }

        /// <summary>Band words, SS14's pinpointer states.</summary>
        public static string BandText(PinpointerBand band) => band switch
        {
            PinpointerBand.Reached => "Here",
            PinpointerBand.Close => "Close",
            PinpointerBand.Medium => "Medium",
            PinpointerBand.Far => "Far",
            PinpointerBand.Off => "Off",
            _ => "No signal",
        };

        /// <summary>An upward arrowhead with a short stem, drawn in the element's resolved color.</summary>
        private static void DrawArrow(MeshGenerationContext context)
        {
            Rect rect = context.visualElement.contentRect;
            float w = rect.width;
            float h = rect.height;
            Painter2D painter = context.painter2D;
            painter.fillColor = context.visualElement.resolvedStyle.color;

            painter.BeginPath();
            painter.MoveTo(new Vector2(w * 0.5f, h * 0.05f));
            painter.LineTo(new Vector2(w * 0.9f, h * 0.5f));
            painter.LineTo(new Vector2(w * 0.62f, h * 0.5f));
            painter.LineTo(new Vector2(w * 0.62f, h * 0.95f));
            painter.LineTo(new Vector2(w * 0.38f, h * 0.95f));
            painter.LineTo(new Vector2(w * 0.38f, h * 0.5f));
            painter.LineTo(new Vector2(w * 0.1f, h * 0.5f));
            painter.ClosePath();
            painter.Fill();
        }
    }
}
