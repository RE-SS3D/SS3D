#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// What the health icon draws under its words, in the 64 px face (UI bible components.css "Vitals"): the band's trace in
    /// its tone (this element's USS <c>color</c>) with a lighter stretch sweeping it once a period, or, in crit and dead,
    /// a flat black bar with a pulse running along it. Under either, the faint black glow, as layered strokes.
    /// </summary>
    public sealed class VitalsHealthGraphic : VisualElement
    {
        private const float TraceLeft = 4f;
        private const float TraceTop = 18f;

        // Crit's and death's bar, 4 px in as the trace is and its middle on the trace's line (components.css).
        private const float BarLeft = 4f;
        private const float BarTop = 29f;
        private const float BarWidth = 56f;
        private const float BarHeight = 6f;
        private const float BarRadius = 2f;
        private const float BarEdge = 1f;
        private const float CritPulseWidth = 14f;
        private const float DeadPulseWidth = 22f;
        private const float TipWidth = 3f;

        // The glow: a few wider strokes or larger plates in faint black, together about the bible's drop-shadow.
        private const int HaloSteps = 4;
        private const float HaloStep = 0.75f;

        private static readonly CustomStyleProperty<Color> LightProperty = new("--vitals-light");
        private static readonly Color Halo = new(0f, 0f, 0f, 0.1f);
        private static readonly Color BarFill = new Color32(8, 8, 8, 255);
        private static readonly Color CritEdge = new Color32(255, 128, 32, 255);
        private static readonly Color DeadEdge = new Color32(110, 110, 110, 255);
        private static readonly Color CritPulse = new Color32(230, 32, 32, 255);
        private static readonly Color DeadPulse = new Color32(150, 150, 150, 255);

        private readonly List<Vector2> _stretch = new();
        private readonly List<float> _lengths = new();
        private readonly List<float> _keys = new();
        private readonly Gradient _gradient = new();
        private readonly GradientColorKey[][] _colorKeys = new GradientColorKey[9][];
        private readonly GradientAlphaKey[][] _alphaKeys = new GradientAlphaKey[9][];

        private VitalsHealthBand _band;
        private float _phase;
        private Color _light = Color.white;
        private Rect _tag;

        public VitalsHealthGraphic()
        {
            AddToClassList("vitals-health__graphic");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(_ =>
            {
                if (customStyle.TryGetValue(LightProperty, out Color light))
                {
                    _light = light;
                }

                MarkDirtyRepaint();
            });
        }

        public void SetBand(VitalsHealthBand band)
        {
            _band = band;
            MarkDirtyRepaint();
        }

        /// <summary>Where crit's or death's word plate is, in the face, so the glow takes it in too.</summary>
        public void SetTagRect(Rect tag)
        {
            _tag = tag;
            MarkDirtyRepaint();
        }

        public void SetTime(float now)
        {
            float period = VitalsTrace.Period(_band);
            _phase = now % period / period;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            if (_band is VitalsHealthBand.Crit or VitalsHealthBand.Dead)
            {
                DrawBar(painter);
            }
            else
            {
                DrawTrace(painter);
            }
        }

        private void DrawTrace(Painter2D painter)
        {
            Vector2[] points = VitalsTrace.For(_band);
            Color tone = resolvedStyle.color;

            painter.lineJoin = LineJoin.Round;
            painter.lineCap = LineCap.Round;
            painter.strokeColor = Halo;
            for (int i = 1; i <= HaloSteps; i++)
            {
                painter.lineWidth = VitalsTrace.Thickness + (2f * HaloStep * i);
                TracePath(painter, points);
                painter.Stroke();
            }

            painter.lineCap = LineCap.Butt;
            painter.lineWidth = VitalsTrace.Thickness;
            painter.strokeColor = tone;
            TracePath(painter, points);
            painter.Stroke();

            // The sweep: the stretch around its peak again, its colour rising from the tone to the light one and back.
            float peak = VitalsTrace.SweepPeak(_phase);
            VitalsTrace.Slice(points, peak - VitalsTrace.SweepHalfWidth, peak + VitalsTrace.SweepHalfWidth, _stretch);
            if (_stretch.Count < 2 || !MeasureStretch())
            {
                return;
            }

            float start = _stretch[0].x;
            float end = _stretch[_stretch.Count - 1].x;
            _keys.Clear();
            _keys.Add(start);
            float half = VitalsTrace.SweepHalfWidth * 0.5f;
            for (int i = -2; i <= 2; i++)
            {
                float x = peak + (half * i);
                if (x > start && x < end)
                {
                    _keys.Add(x);
                }
            }

            _keys.Add(end);
            GradientColorKey[] colours = ColourKeys(_keys.Count);
            GradientAlphaKey[] alphas = AlphaKeys(2);
            for (int i = 0; i < _keys.Count; i++)
            {
                float x = _keys[i];
                colours[i] = new GradientColorKey(Color.Lerp(tone, _light, VitalsTrace.SweepLight(x, peak)), ArcAt(x));
            }

            alphas[0] = new GradientAlphaKey(1f, 0f);
            alphas[1] = new GradientAlphaKey(1f, 1f);
            _gradient.SetKeys(colours, alphas);

            painter.strokeGradient = _gradient;
            painter.BeginPath();
            painter.MoveTo(InFace(_stretch[0]));
            for (int i = 1; i < _stretch.Count; i++)
            {
                painter.LineTo(InFace(_stretch[i]));
            }

            painter.Stroke();
            painter.strokeGradient = null;
        }

        private void DrawBar(Painter2D painter)
        {
            bool crit = _band == VitalsHealthBand.Crit;
            Rect bar = new(BarLeft, BarTop, BarWidth, BarHeight);

            for (int i = HaloSteps; i >= 1; i--)
            {
                float grow = HaloStep * i;
                painter.fillColor = Halo;
                RoundedRect(painter, Grow(bar, grow), BarRadius + grow);
                painter.Fill();
                if (_tag.width > 0f)
                {
                    RoundedRect(painter, Grow(_tag, grow), 4f + grow);
                    painter.Fill();
                }
            }

            painter.fillColor = BarFill;
            RoundedRect(painter, bar, BarRadius);
            painter.Fill();

            // The edge before the pulse: the pulse stays inside it, and a gradient stroke is best left last.
            painter.strokeColor = crit ? CritEdge : DeadEdge;
            painter.lineWidth = BarEdge;
            RoundedRect(painter, Grow(bar, -BarEdge * 0.5f), BarRadius - (BarEdge * 0.5f));
            painter.Stroke();

            // The pulse runs along the inside of the edge, entering at the left and leaving at the right.
            float inside = BarWidth - (2f * BarEdge);
            float width = crit ? CritPulseWidth : DeadPulseWidth;
            float pulse = VitalsTrace.PulseStart(_phase, inside, width);
            float from = Mathf.Max(pulse, 0f);
            float to = Mathf.Min(pulse + width, inside);
            float y = BarTop + (BarHeight * 0.5f);
            float left = BarLeft + BarEdge;
            if (to > from)
            {
                Color colour = crit ? CritPulse : DeadPulse;
                _keys.Clear();
                _keys.Add(from);
                float knot = pulse + (width * (crit ? 0.6f : 0.5f));
                if (knot > from && knot < to)
                {
                    _keys.Add(knot);
                }

                _keys.Add(to);
                GradientColorKey[] colours = ColourKeys(_keys.Count);
                GradientAlphaKey[] alphas = AlphaKeys(_keys.Count);
                for (int i = 0; i < _keys.Count; i++)
                {
                    float time = (_keys[i] - from) / (to - from);
                    colours[i] = new GradientColorKey(colour, time);
                    alphas[i] = new GradientAlphaKey(PulseAlpha((_keys[i] - pulse) / width, crit), time);
                }

                _gradient.SetKeys(colours, alphas);
                painter.lineCap = LineCap.Butt;
                painter.lineWidth = BarHeight - (2f * BarEdge);
                painter.strokeGradient = _gradient;
                painter.BeginPath();
                painter.MoveTo(new Vector2(left + from, y));
                painter.LineTo(new Vector2(left + to, y));
                painter.Stroke();
                painter.strokeGradient = null;

                // Crit's white tip, at the pulse's leading end.
                float tipFrom = Mathf.Max(pulse + width - TipWidth, 0f);
                if (crit && to > tipFrom)
                {
                    painter.fillColor = Color.white;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(left + tipFrom, BarTop + BarEdge));
                    painter.LineTo(new Vector2(left + to, BarTop + BarEdge));
                    painter.LineTo(new Vector2(left + to, BarTop + BarHeight - BarEdge));
                    painter.LineTo(new Vector2(left + tipFrom, BarTop + BarHeight - BarEdge));
                    painter.ClosePath();
                    painter.Fill();
                }
            }

        }

        /// <summary>Crit's pulse fades in over its first 60 % then holds; death's rises to its middle and falls.</summary>
        private static float PulseAlpha(float along, bool crit)
        {
            along = Mathf.Clamp01(along);
            return crit ? Mathf.Clamp01(along / 0.6f) : 1f - (Mathf.Abs(along - 0.5f) * 2f);
        }

        /// <summary>The stretch's length up to each of its points, for the sweep's colour keys.</summary>
        private bool MeasureStretch()
        {
            _lengths.Clear();
            _lengths.Add(0f);
            for (int i = 1; i < _stretch.Count; i++)
            {
                _lengths.Add(_lengths[i - 1] + Vector2.Distance(_stretch[i - 1], _stretch[i]));
            }

            return _lengths[_lengths.Count - 1] > 0f;
        }

        /// <summary>How far along the stretch, 0–1, the trace is at <paramref name="x"/>.</summary>
        private float ArcAt(float x)
        {
            float total = _lengths[_lengths.Count - 1];
            for (int i = 1; i < _stretch.Count; i++)
            {
                Vector2 a = _stretch[i - 1];
                Vector2 b = _stretch[i];
                if (x <= b.x)
                {
                    float t = b.x > a.x ? Mathf.Clamp01((x - a.x) / (b.x - a.x)) : 1f;
                    return Mathf.Clamp01((_lengths[i - 1] + ((_lengths[i] - _lengths[i - 1]) * t)) / total);
                }
            }

            return 1f;
        }

        private GradientColorKey[] ColourKeys(int count) => _colorKeys[count] ??= new GradientColorKey[count];

        private GradientAlphaKey[] AlphaKeys(int count) => _alphaKeys[count] ??= new GradientAlphaKey[count];

        private static void TracePath(Painter2D painter, Vector2[] points)
        {
            painter.BeginPath();
            painter.MoveTo(InFace(points[0]));
            for (int i = 1; i < points.Length; i++)
            {
                painter.LineTo(InFace(points[i]));
            }
        }

        private static Vector2 InFace(Vector2 point) => new(point.x + TraceLeft, point.y + TraceTop);

        private static Rect Grow(Rect rect, float by) => new(rect.x - by, rect.y - by, rect.width + (2f * by), rect.height + (2f * by));

        private static void RoundedRect(Painter2D painter, Rect rect, float radius)
        {
            radius = Mathf.Max(0.01f, Mathf.Min(radius, rect.width * 0.5f, rect.height * 0.5f));
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.xMin + radius, rect.yMin));
            painter.ArcTo(new Vector2(rect.xMax, rect.yMin), new Vector2(rect.xMax, rect.yMax), radius);
            painter.ArcTo(new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMin, rect.yMax), radius);
            painter.ArcTo(new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMin, rect.yMin), radius);
            painter.ArcTo(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin), radius);
            painter.ClosePath();
        }
    }
}
