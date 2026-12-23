using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>Where power comes from and goes: chevrons between two names, lit in a travelling wave while it moves.</summary>
    public sealed class WtFlow : VisualElement
    {
        private const int Chevrons = 6;
        private const float WaveSeconds = 1.08f;
        private const float StepSeconds = 0.18f;
        private const float FadeShare = 0.45f;
        private const float Unlit = 0.2f;

        private readonly VisualElement _run;
        private bool _live;
        private StatusTone _tone = StatusTone.Success;

        public WtFlow(string fromIcon, string from, string toIcon, string to)
        {
            AddToClassList("wt-flow");
            AddToClassList(WtParts.LineClass);
            _run = WtParts.Box("wt-flow__run");
            _run.generateVisualContent += Draw;
            Add(End(fromIcon, from));
            Add(_run);
            Add(End(toIcon, to));
            schedule.Execute(() =>
            {
                if (_live)
                {
                    _run.MarkDirtyRepaint();
                }
            }).Every(40);
        }

        public void Set(bool live, StatusTone tone)
        {
            _live = live;
            _tone = tone;
            _run.MarkDirtyRepaint();
        }

        private static VisualElement End(string icon, string name)
        {
            VisualElement end = WtParts.Box("wt-flow__end");
            end.Add(WtParts.Icon(icon));
            end.Add(WtParts.Text(name));
            return end;
        }

        private void Draw(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            Rect area = _run.contentRect;
            Color colour = WtPalette.For(_run, _tone);
            painter.lineWidth = 2f;
            painter.lineJoin = LineJoin.Miter;
            for (int i = 0; i < Chevrons; i++)
            {
                float phase = Mathf.Repeat(Time.realtimeSinceStartup - (i * StepSeconds), WaveSeconds) / WaveSeconds;
                float strength = _live ? Mathf.Lerp(1f, Unlit, phase / FadeShare) : Unlit;
                float x = area.width * (i + 0.5f) / Chevrons;
                float y = area.height * 0.5f;
                painter.strokeColor = WtPalette.Faint(_run, colour, strength);
                painter.BeginPath();
                painter.MoveTo(new Vector2(x - 2f, y - 4f));
                painter.LineTo(new Vector2(x + 2f, y));
                painter.LineTo(new Vector2(x - 2f, y + 4f));
                painter.Stroke();
            }
        }
    }
}
