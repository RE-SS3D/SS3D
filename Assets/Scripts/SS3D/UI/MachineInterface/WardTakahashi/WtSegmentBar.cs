using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>A level as a row of lit blocks, pulsing while it fills.</summary>
    [UxmlElement]
    public partial class WtSegmentBar : VisualElement
    {
        private const float Pitch = 8f;
        private const float Gap = 2f;

        private float _fraction;
        private StatusTone _tone = StatusTone.Success;
        private bool _filling;

        public WtSegmentBar()
        {
            AddToClassList("wt-bar");
            generateVisualContent += Draw;
            schedule.Execute(() =>
            {
                if (_filling)
                {
                    MarkDirtyRepaint();
                }
            }).Every(80);
        }

        public void Set(float fraction, StatusTone tone, bool filling = false)
        {
            _fraction = Mathf.Clamp01(fraction);
            _tone = tone;
            _filling = filling;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect area = contentRect;
            int count = Mathf.CeilToInt(area.width / Pitch);
            int lit = Mathf.CeilToInt(_fraction * count);
            Color colour = WtPalette.For(this, _tone);
            Color unlit = WtPalette.Faint(this, colour, 0.1f);
            if (_filling)
            {
                colour = WtPalette.Faint(this, colour, 0.65f + (0.35f * Mathf.Sin(Time.realtimeSinceStartup * 6f)));
            }

            if (lit > 0)
            {
                WtPaint.Glow(context.painter2D, this, new Rect(0f, 0f, Mathf.Min((lit * Pitch) - Gap, area.width), area.height), colour);
            }

            for (int i = 0; i < count; i++)
            {
                WtPaint.Fill(context.painter2D, i * Pitch, 0f, Mathf.Min(Pitch - Gap, area.width - (i * Pitch)), area.height, i < lit ? colour : unlit);
            }
        }
    }
}
