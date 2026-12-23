using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// The charge as a bank of tanks, a tenth each, filled one after another. The part-full one has a pulsing surface
    /// while charge is moving.
    /// </summary>
    [UxmlElement]
    public partial class WtCellBank : VisualElement
    {
        private const float Gap = 6f;
        private const float Top = 3f;
        private const int Tanks = 10;
        private const int Rows = 10;

        private float _charge;
        private StatusTone _tone = StatusTone.Success;
        private bool _moving;

        public WtCellBank()
        {
            AddToClassList("wt-cells");
            generateVisualContent += Draw;
            schedule.Execute(() =>
            {
                if (_moving)
                {
                    MarkDirtyRepaint();
                }
            }).Every(80);
        }

        public void Set(float charge, StatusTone tone, bool moving)
        {
            _charge = Mathf.Clamp01(charge);
            _tone = tone;
            _moving = moving;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            Rect area = contentRect;
            float pitch = (area.width + Gap) / Tanks;
            float rowPitch = (area.height - Top - 6f) / Rows;
            Color colour = WtPalette.For(this, _tone);
            int lit = Mathf.CeilToInt(_charge * Tanks * Rows);
            float pulse = 0.65f + (0.35f * Mathf.Sin(Time.realtimeSinceStartup * 6f));

            for (int tank = 0; tank < Tanks; tank++)
            {
                float x = Mathf.Round(tank * pitch);
                float width = Mathf.Round((tank + 1) * pitch) - Gap - x;
                if (tank * Rows < lit)
                {
                    WtPaint.Glow(painter, this, new Rect(x, Top, width, area.height - Top), colour);
                    WtPaint.Fill(painter, x, Top, width, area.height - Top, WtPalette.Faint(this, colour, 0f));
                }

                // The terminal on top of the tank.
                WtPaint.Fill(painter, x + (width * 0.3f), 0f, width * 0.4f, Top, WtPalette.Faint(this, colour, 0.55f));
                WtPaint.Frame(painter, x + 0.5f, Top + 0.5f, width - 1f, area.height - Top - 1f, WtPalette.Faint(this, colour, 0.4f));

                for (int row = 0; row < Rows; row++)
                {
                    int index = (tank * Rows) + row;
                    float y = area.height - 3f - ((row + 1) * rowPitch);
                    float strength = index >= lit ? 0.07f : _moving && index == lit - 1 ? pulse : 1f;
                    WtPaint.Fill(painter, x + 4f, y + 1f, width - 8f, rowPitch - 2f, WtPalette.Faint(this, colour, strength));
                }
            }
        }
    }
}
