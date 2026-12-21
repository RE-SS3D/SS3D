#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Random = UnityEngine.Random;
using static SS3D.UI.MachineInterface.Components.WireBayGeometry;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// The wire bay of the wire panel (UI bible gameplay/wires.js, ported to Painter2D). Wires run from a shuffled top row
    /// of nodes to a shuffled bottom row, so they cross. Wirecutters snip a wire where it's clicked and the halves whip
    /// back into their nodes; a cut wire's loose node drags (in a straight line) onto its other node to mend it, which
    /// twangs it into place; a multitool pulses it from the click, a spark running each way to the nodes. The server
    /// decides what actually happened: the bay shows its own action at once and then follows the snapshots.
    /// </summary>
    [UxmlElement]
    public partial class WireBay : VisualElement
    {
        // The bible's view box, in its units; the bay scales it to fit.
        private const float Pitch = 40f;
        private const float Top = 22f;
        private const float Bottom = 290f;
        private const float ViewHeight = 334f;
        private const float NodeRadius = 8f;
        private const float StubLength = 13f;
        private const float Reach = 110f;
        private const float HitDistance = 11f;
        private const int Samples = 48;

        private const float RecedeSeconds = 0.11f;
        private const float PulseSeconds = 0.34f;
        private const float TwangSeconds = 0.62f;
        private const float PluckSeconds = 0.42f;
        private const float RetractSeconds = 0.16f;
        private const float ArcSeconds = 0.42f;

        /// <summary>How long the bay trusts its own cut or mend over the snapshots, while the server catches up.</summary>
        private const float PendingSeconds = 1.2f;

        private static readonly float[] Sway = { 5f, -4f, 3f, -6f, 4f, -3f, 6f, -5f, 3f, -4f };

        private static readonly Color[] Palette =
        {
            Hex(0xe0453a), Hex(0xea78b8), Hex(0xecc94b), Hex(0x3f8fe6), Hex(0x9d58e8),
            Hex(0x4fbf5a), Hex(0xee8a36), Hex(0x46c8d4), Hex(0xe6e6e0), Hex(0xa2703f),
        };

        private static readonly Color Copper = Hex(0xd89a5c);
        private static readonly Color Under = new(0f, 0f, 0f, 0.6f);
        private static readonly Color Shine = new(1f, 1f, 1f, 0.28f);
        private static readonly Color NodeEdge = new(0f, 0f, 0f, 0.65f);
        private static readonly Color SparkCore = Color.white;
        private static readonly Color SparkGlow = new(0.55f, 0.8f, 1f, 0.55f);
        private static readonly Color Fleck = Hex(0xfff6c8);

        private static readonly CustomStyleProperty<Color> FrameFillProperty = new("--wire-bay-frame");
        private static readonly CustomStyleProperty<Color> FrameEdgeProperty = new("--wire-bay-frame-edge");
        private static readonly CustomStyleProperty<Color> HighlightProperty = new("--wire-bay-highlight");

        private sealed class Wire
        {
            public int Index;
            public byte Colour;
            public float Xt;
            public float Xb;
            public bool Cut;
            public float PendingUntil;
            public float Bend;
            public float BendAt = 0.5f;
            public float TwangStart = -1f;
            public float TwangAmp;
            public float TwangSeconds;
            public Label NameLabel;
        }

        private enum EffectKind
        {
            Half,
            Spark,
            Arc,
            Fleck,
            Retract,
        }

        private sealed class Effect
        {
            public EffectKind Kind;
            public Wire Wire;
            public float Start;
            public float Seconds;

            // Half: which end it whips back to (+1 top, -1 bottom) and where the cut was.
            public int End;
            public float At;

            // Spark: where it runs from and to (curve parameter).
            public float From;
            public float To;

            // Arc / fleck / retract: points in view units.
            public Vector2 A;
            public Vector2 B;
        }

        private sealed class Drag
        {
            public Wire Wire;
            public bool FromTop;
            public Vector2 End;
            public bool OnTarget;
            public int PointerId;
        }

        private readonly List<Wire> _wires = new();
        private readonly List<Effect> _effects = new();
        private readonly List<Vector2> _scratch = new();
        private string _layoutSignature = string.Empty;
        private Drag _drag;
        private WirePanelTool _tool;
        private IVisualElementScheduledItem _ticker;
        private Color _frameFill = new(0.1f, 0.11f, 0.12f, 1f);
        private Color _frameEdge = new(1f, 1f, 1f, 0.12f);
        private Color _highlight = Color.white;
        private float _scale = 1f;
        private Vector2 _offset;

        public WireBay()
        {
            AddToClassList("wire-bay");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => CancelDrag());
            RegisterCallback<GeometryChangedEvent>(_ => PlaceNames());
            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyle);
            RegisterCallback<DetachFromPanelEvent>(_ => _ticker?.Pause());
        }

        /// <summary>The bay asks for a cut, mend, pulse or pluck: control id and packed value (wire | where &lt;&lt; 8).</summary>
        public event Action<byte, int> ActionRequested;

        /// <summary>Something to say on the panel's message line that only the bay knows (a node dropped on the wrong wire).</summary>
        public event Action<string> Note;

        private float ViewWidth => (Pitch * Math.Max(1, _wires.Count)) + 20f;

        private static float Now => Time.realtimeSinceStartup;

        /// <summary>Takes the server's view of the wires. Wires the bay just cut or mended itself keep their local state briefly.</summary>
        public void SetWires(IReadOnlyList<WirePanelWireViewData> wires, WirePanelTool tool)
        {
            _tool = tool;
            string signature = Signature(wires);
            if (signature != _layoutSignature)
            {
                Rebuild(wires);
                _layoutSignature = signature;
            }

            float now = Now;
            for (int i = 0; i < _wires.Count && i < wires.Count; i++)
            {
                Wire wire = _wires[i];
                if (now >= wire.PendingUntil)
                {
                    wire.Cut = wires[i].Cut;
                }

                string name = wires[i].Name ?? string.Empty;
                wire.NameLabel.text = name;
                wire.NameLabel.style.display = name.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_drag != null && !_drag.Wire.Cut)
            {
                CancelDrag();
            }

            if (_wires.Exists(wire => wire.Cut))
            {
                // Loose ends breathe while they wait to be mended.
                Animate();
            }

            MarkDirtyRepaint();
        }

        /// <summary>
        /// Working a wire sparked. On a cut wire the arc jumps between its two loose ends, wherever they are (still
        /// whipping back, or resting at their nodes); on a whole wire it crackles along the wire at the spot. Sparks
        /// spit off where it's brightest.
        /// </summary>
        public void PlayZap(int wireIndex, float at)
        {
            if (wireIndex < 0 || wireIndex >= _wires.Count)
            {
                return;
            }

            Wire wire = _wires[wireIndex];
            float now = Now;
            Effect arc = new() { Kind = EffectKind.Arc, Wire = wire, Start = now, Seconds = ArcSeconds, At = Mathf.Clamp(at, 0.06f, 0.94f) };
            _effects.Add(arc);
            ArcEnds(arc, now, out Vector2 a, out Vector2 b);
            for (int i = 0; i < 6; i++)
            {
                // Half the flecks spit from each end of the arc, outwards.
                Vector2 from = i % 2 == 0 ? a : b;
                Vector2 outwards = (i % 2 == 0 ? a - b : b - a).normalized;
                float angle = Mathf.Atan2(outwards.y, outwards.x) + Random.Range(-1.2f, 1.2f);
                float reach = 12f + Random.Range(0f, 14f) + i;
                _effects.Add(new Effect
                {
                    Kind = EffectKind.Fleck, Wire = wire, Start = now, Seconds = 0.22f, A = from,
                    B = from + (new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * reach),
                });
            }

            Animate();
        }

        /// <summary>
        /// Where an arc runs this frame. A cut wire: from the tip of its top end to the tip of its bottom end, following
        /// the halves while they whip back. A whole wire: a short stretch along the wire around the spot it was touched.
        /// </summary>
        private void ArcEnds(Effect arc, float now, out Vector2 a, out Vector2 b)
        {
            Wire wire = arc.Wire;
            if (!wire.Cut)
            {
                const float Span = 0.07f;
                a = PointAt(wire, Mathf.Clamp01(arc.At - Span));
                b = PointAt(wire, Mathf.Clamp01(arc.At + Span));
                return;
            }

            a = StubTip(wire, true);
            b = StubTip(wire, false);
            foreach (Effect effect in _effects)
            {
                if (effect.Kind != EffectKind.Half || effect.Wire != wire)
                {
                    continue;
                }

                float t = Mathf.Clamp01((now - effect.Start) / effect.Seconds);
                HalfCurve(effect, t, out Vector2 q0, out _, out _, out Vector2 q3);
                if (effect.End > 0)
                {
                    a = q3;
                }
                else
                {
                    b = q0;
                }
            }
        }

        /// <summary>The bare copper tip of a cut wire's stub at its top or bottom node.</summary>
        private static Vector2 StubTip(Wire wire, bool top) =>
            top ? new Vector2(wire.Xt, Top + StubLength + 4f) : new Vector2(wire.Xb, Bottom - StubLength - 4f);

        private static string Signature(IReadOnlyList<WirePanelWireViewData> wires)
        {
            System.Text.StringBuilder builder = new();
            foreach (WirePanelWireViewData wire in wires)
            {
                builder.Append(wire.Colour).Append(':').Append(wire.Top).Append(':').Append(wire.Bottom).Append(';');
            }

            return builder.ToString();
        }

        private void Rebuild(IReadOnlyList<WirePanelWireViewData> wires)
        {
            foreach (Wire wire in _wires)
            {
                wire.NameLabel.RemoveFromHierarchy();
            }

            _wires.Clear();
            _effects.Clear();
            _drag = null;
            for (int i = 0; i < wires.Count; i++)
            {
                Label name = new() { pickingMode = PickingMode.Ignore };
                name.AddToClassList("wire-bay__name");
                name.AddToClassList("font-body");
                Add(name);
                _wires.Add(new Wire
                {
                    Index = i,
                    Colour = wires[i].Colour,
                    Xt = SlotX(wires[i].Top),
                    Xb = SlotX(wires[i].Bottom),
                    Cut = wires[i].Cut,
                    NameLabel = name,
                });
            }

            PlaceNames();
        }

        private static float SlotX(int slot) => 20f + (Pitch * slot) + (Pitch / 2f) - 10f;

        // ── geometry ────────────────────────────────────────────────────────

        private void Fit()
        {
            Rect rect = contentRect;
            float width = ViewWidth;
            _scale = Mathf.Max(0.01f, Mathf.Min(rect.width / width, rect.height / ViewHeight));
            _offset = new Vector2(rect.x + ((rect.width - (width * _scale)) / 2f), rect.y + ((rect.height - (ViewHeight * _scale)) / 2f));
        }

        private Vector2 ToLocal(Vector2 view) => _offset + (view * _scale);

        private Vector2 ToView(Vector2 local) => (local - _offset) / _scale;

        private static void Controls(Wire wire, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3)
        {
            float sway = Sway[wire.Index % Sway.Length];
            p0 = new Vector2(wire.Xt, Top);
            p1 = new Vector2(wire.Xt + sway + (wire.Bend * 2.6f * (1f - wire.BendAt)), Top + Reach);
            p2 = new Vector2(wire.Xb - sway + (wire.Bend * 2.6f * wire.BendAt), Bottom - Reach);
            p3 = new Vector2(wire.Xb, Bottom);
        }

        private static Vector2 PointAt(Wire wire, float t)
        {
            Controls(wire, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);
            return Cubic(p0, p1, p2, p3, t);
        }

        /// <summary>The wire under a point, and how far along it (0 top, 1 bottom); uncut wires only.</summary>
        private Wire HitWire(Vector2 view, out float at)
        {
            Wire best = null;
            float bestDistance = HitDistance * HitDistance;
            at = 0.5f;
            foreach (Wire wire in _wires)
            {
                if (wire.Cut)
                {
                    continue;
                }

                Controls(wire, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);
                for (int k = 0; k <= Samples; k++)
                {
                    float t = k / (float)Samples;
                    float distance = (Cubic(p0, p1, p2, p3, t) - view).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = wire;
                        at = t;
                    }
                }
            }

            at = Mathf.Clamp(at, 0.06f, 0.94f);
            return best;
        }

        private Wire HitLooseNode(Vector2 view, out bool top)
        {
            top = false;
            foreach (Wire wire in _wires)
            {
                if (!wire.Cut)
                {
                    continue;
                }

                if ((new Vector2(wire.Xt, Top) - view).sqrMagnitude < NodeRadius * NodeRadius * 2.6f)
                {
                    top = true;
                    return wire;
                }

                if ((new Vector2(wire.Xb, Bottom) - view).sqrMagnitude < NodeRadius * NodeRadius * 2.6f)
                {
                    return wire;
                }
            }

            return null;
        }

        private Wire NodeOwner(Vector2 view)
        {
            foreach (Wire wire in _wires)
            {
                if ((new Vector2(wire.Xt, Top) - view).magnitude < NodeRadius * 2.4f || (new Vector2(wire.Xb, Bottom) - view).magnitude < NodeRadius * 2.4f)
                {
                    return wire;
                }
            }

            return null;
        }

        private void PlaceNames()
        {
            Fit();
            foreach (Wire wire in _wires)
            {
                Vector2 at = ToLocal(new Vector2(wire.Xb, Bottom + NodeRadius + 6f));
                wire.NameLabel.style.position = Position.Absolute;
                wire.NameLabel.style.left = at.x - 30f;
                wire.NameLabel.style.top = at.y;
                wire.NameLabel.style.width = 60f;
            }
        }

        // ── input ───────────────────────────────────────────────────────────

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || _wires.Count == 0)
            {
                return;
            }

            Fit();
            Vector2 view = ToView(evt.localPosition);
            Wire loose = HitLooseNode(view, out bool top);
            if (loose != null)
            {
                _drag = new Drag { Wire = loose, FromTop = top, End = view, PointerId = evt.pointerId };
                this.CapturePointer(evt.pointerId);
                UpdateDrag(view);
                evt.StopPropagation();
                return;
            }

            Wire wire = HitWire(view, out float at);
            if (wire == null)
            {
                return;
            }

            evt.StopPropagation();
            int value = wire.Index | (Mathf.RoundToInt(at * 255f) << 8);
            switch (_tool)
            {
                case WirePanelTool.Wirecutters:
                    Snip(wire, at);
                    ActionRequested?.Invoke(MachineInterfaceControlIds.WirePanel.Cut, value);
                    break;
                case WirePanelTool.Multitool:
                    PulseFrom(wire, at);
                    ActionRequested?.Invoke(MachineInterfaceControlIds.WirePanel.Pulse, value);
                    break;
                default:
                    Twang(wire, 7f, at, PluckSeconds);
                    ActionRequested?.Invoke(MachineInterfaceControlIds.WirePanel.Pluck, value);
                    break;
            }
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (_drag == null || evt.pointerId != _drag.PointerId)
            {
                return;
            }

            Fit();
            UpdateDrag(ToView(evt.localPosition));
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (_drag == null || evt.pointerId != _drag.PointerId)
            {
                return;
            }

            Drag drag = _drag;
            _drag = null;
            if (this.HasPointerCapture(evt.pointerId))
            {
                this.ReleasePointer(evt.pointerId);
            }

            Wire wire = drag.Wire;
            if (drag.OnTarget)
            {
                wire.Cut = false;
                wire.PendingUntil = Now + PendingSeconds;
                Twang(wire, 14f, 0.5f, TwangSeconds);
                ActionRequested?.Invoke(MachineInterfaceControlIds.WirePanel.Mend, wire.Index | (128 << 8));
                return;
            }

            // Anything but its own other end: the loose end springs back into its node.
            Wire other = NodeOwner(drag.End);
            if (other != null && other != wire)
            {
                Note?.Invoke($"That's the {ColourName(other.Colour)} wire's node.");
            }

            Vector2 origin = drag.FromTop ? new Vector2(wire.Xt, Top) : new Vector2(wire.Xb, Bottom);
            _effects.Add(new Effect { Kind = EffectKind.Retract, Wire = wire, Start = Now, Seconds = RetractSeconds, A = origin, B = drag.End });
            Animate();
        }

        private void CancelDrag()
        {
            _drag = null;
            MarkDirtyRepaint();
        }

        private void UpdateDrag(Vector2 view)
        {
            Wire wire = _drag.Wire;
            Vector2 target = _drag.FromTop ? new Vector2(wire.Xb, Bottom) : new Vector2(wire.Xt, Top);
            _drag.OnTarget = (view - target).magnitude < NodeRadius * 2.4f;
            _drag.End = _drag.OnTarget ? target : view;
            MarkDirtyRepaint();
        }

        // ── animations ──────────────────────────────────────────────────────

        private void Snip(Wire wire, float at)
        {
            wire.Cut = true;
            wire.PendingUntil = Now + PendingSeconds;
            float now = Now;
            _effects.Add(new Effect { Kind = EffectKind.Half, Wire = wire, Start = now, Seconds = RecedeSeconds, End = 1, At = at });
            _effects.Add(new Effect { Kind = EffectKind.Half, Wire = wire, Start = now, Seconds = RecedeSeconds, End = -1, At = at });
            Animate();
        }

        private void PulseFrom(Wire wire, float at)
        {
            float now = Now;
            float longest = Mathf.Max(at, 1f - at);
            float seconds = Mathf.Max(0.09f, PulseSeconds * longest);
            _effects.Add(new Effect { Kind = EffectKind.Spark, Wire = wire, Start = now, Seconds = seconds, From = at, To = 0f });
            _effects.Add(new Effect { Kind = EffectKind.Spark, Wire = wire, Start = now, Seconds = seconds, From = at, To = 1f });
            Animate();
        }

        private void Twang(Wire wire, float amplitude, float at, float seconds)
        {
            wire.TwangStart = Now;
            wire.TwangAmp = amplitude;
            wire.TwangSeconds = seconds;
            wire.BendAt = at;
            Animate();
        }

        private void Animate()
        {
            _ticker ??= schedule.Execute(Tick).Every(16);
            _ticker.Resume();
            MarkDirtyRepaint();
        }

        private void Tick()
        {
            float now = Now;
            bool busy = _drag != null;
            foreach (Wire wire in _wires)
            {
                if (wire.TwangStart < 0f)
                {
                    continue;
                }

                float t = (now - wire.TwangStart) / wire.TwangSeconds;
                if (t >= 1f)
                {
                    wire.TwangStart = -1f;
                    wire.Bend = 0f;
                    continue;
                }

                wire.Bend = wire.TwangAmp * Mathf.Exp(-t * 5f) * Mathf.Sin(t * Mathf.PI * 9f);
                busy = true;
            }

            _effects.RemoveAll(effect => now - effect.Start >= effect.Seconds);
            busy |= _effects.Count > 0;
            busy |= _wires.Exists(wire => wire.Cut);

            if (!busy)
            {
                _ticker?.Pause();
            }

            MarkDirtyRepaint();
        }

        // ── drawing ─────────────────────────────────────────────────────────

        private void OnCustomStyle(CustomStyleResolvedEvent evt)
        {
            if (evt.customStyle.TryGetValue(FrameFillProperty, out Color fill))
            {
                _frameFill = fill;
            }

            if (evt.customStyle.TryGetValue(FrameEdgeProperty, out Color edge))
            {
                _frameEdge = edge;
            }

            if (evt.customStyle.TryGetValue(HighlightProperty, out Color highlight))
            {
                _highlight = highlight;
            }

            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            if (_wires.Count == 0 || contentRect.width <= 0f || contentRect.height <= 0f)
            {
                return;
            }

            Fit();
            Painter2D painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            float now = Now;

            // The frame the wires run across.
            painter.fillColor = _frameFill;
            painter.strokeColor = _frameEdge;
            painter.lineWidth = 2f * _scale;
            RoundedRect(painter, ToLocal(new Vector2(6f, Top + 12f)), new Vector2(ViewWidth - 12f, Bottom - Top - 24f) * _scale, 6f * _scale);
            painter.Fill();
            painter.Stroke();

            foreach (Wire wire in _wires)
            {
                if (wire.Cut)
                {
                    DrawStubs(painter, wire);
                }
                else
                {
                    Controls(wire, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);
                    DrawWire(painter, wire.Colour, p0, p1, p2, p3);
                }
            }

            foreach (Effect effect in _effects)
            {
                float t = Mathf.Clamp01((now - effect.Start) / effect.Seconds);
                switch (effect.Kind)
                {
                    case EffectKind.Half:
                        DrawHalf(painter, effect, t);
                        break;
                    case EffectKind.Retract:
                        DrawStraight(painter, effect.Wire.Colour, effect.A, Vector2.Lerp(effect.B, effect.A, t));
                        break;
                }
            }

            if (_drag != null)
            {
                Vector2 origin = _drag.FromTop ? new Vector2(_drag.Wire.Xt, Top) : new Vector2(_drag.Wire.Xb, Bottom);
                DrawStraight(painter, _drag.Wire.Colour, origin, _drag.End);
            }

            foreach (Wire wire in _wires)
            {
                bool target = _drag != null && _drag.Wire == wire && _drag.OnTarget;
                DrawNode(painter, wire, new Vector2(wire.Xt, Top), now, target && !_drag.FromTop);
                DrawNode(painter, wire, new Vector2(wire.Xb, Bottom), now, target && _drag.FromTop);
            }

            foreach (Effect effect in _effects)
            {
                float t = Mathf.Clamp01((now - effect.Start) / effect.Seconds);
                switch (effect.Kind)
                {
                    case EffectKind.Spark:
                        DrawSpark(painter, effect, t);
                        break;
                    case EffectKind.Arc:
                        ArcEnds(effect, now, out Vector2 arcA, out Vector2 arcB);

                        // Full strength while it holds, then it dies off.
                        DrawArc(painter, arcA, arcB, t < 0.55f ? 1f : 1f - ((t - 0.55f) / 0.45f));
                        break;
                    case EffectKind.Fleck:
                        DrawFleck(painter, effect, t);
                        break;
                }
            }
        }

        private void DrawWire(Painter2D painter, byte colour, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            StrokeCubic(painter, p0, p1, p2, p3, Under, 10f);
            StrokeCubic(painter, p0, p1, p2, p3, Palette[colour % Palette.Length], 6f);
            Vector2 nudge = new(-1.4f, 0f);
            StrokeCubic(painter, p0 + nudge, p1 + nudge, p2 + nudge, p3 + nudge, Shine, 1.6f);
        }

        private void StrokeCubic(Painter2D painter, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color colour, float width)
        {
            painter.strokeColor = colour;
            painter.lineWidth = width * _scale;
            painter.BeginPath();
            painter.MoveTo(ToLocal(p0));
            painter.BezierCurveTo(ToLocal(p1), ToLocal(p2), ToLocal(p3));
            painter.Stroke();
        }

        private void DrawStraight(Painter2D painter, byte colour, Vector2 a, Vector2 b)
        {
            foreach ((Color c, float w) in new[] { (Under, 10f), (Palette[colour % Palette.Length], 6f) })
            {
                painter.strokeColor = c;
                painter.lineWidth = w * _scale;
                painter.BeginPath();
                painter.MoveTo(ToLocal(a));
                painter.LineTo(ToLocal(b));
                painter.Stroke();
            }
        }

        private void DrawStubs(Painter2D painter, Wire wire)
        {
            foreach ((float x, float y, float dir) in new[] { (wire.Xt, Top, 1f), (wire.Xb, Bottom, -1f) })
            {
                Vector2 node = new(x, y);
                Vector2 end = new(x, y + (dir * StubLength));
                DrawStraight(painter, wire.Colour, node, end);
                painter.strokeColor = Copper;
                painter.lineWidth = 3.4f * _scale;
                painter.lineCap = LineCap.Butt;
                painter.BeginPath();
                painter.MoveTo(ToLocal(end));
                painter.LineTo(ToLocal(end + new Vector2(0f, dir * 4f)));
                painter.Stroke();
                painter.lineCap = LineCap.Round;
            }
        }

        /// <summary>One half of a snipped wire whipping back into its node: it shortens fast and swings off to its side.</summary>
        private void DrawHalf(Painter2D painter, Effect effect, float t)
        {
            HalfCurve(effect, t, out Vector2 q0, out Vector2 q1, out Vector2 q2, out Vector2 q3);
            DrawWire(painter, effect.Wire.Colour, q0, q1, q2, q3);

            Vector2 tip = effect.End > 0 ? q3 : q0;
            painter.fillColor = Copper;
            painter.BeginPath();
            painter.Arc(ToLocal(tip), 2.6f * _scale, Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Fill();
        }

        /// <summary>Where a whipping-back half is at time t (0–1 of its recede), as a cubic in view units.</summary>
        private static void HalfCurve(Effect effect, float t, out Vector2 q0, out Vector2 q1, out Vector2 q2, out Vector2 q3)
        {
            Controls(effect.Wire, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            float stub = 0.05f;
            float a;
            float b;
            Vector2 pivot;
            if (effect.End > 0)
            {
                a = 0f;
                b = Mathf.Max(stub, (effect.At - 0.012f) * (1f - eased));
                pivot = p0;
            }
            else
            {
                b = 1f;
                a = Mathf.Min(1f - stub, 1f - ((1f - effect.At - 0.012f) * (1f - eased)));
                pivot = p3;
            }

            SubCubic(p0, p1, p2, p3, a, b, out q0, out q1, out q2, out q3);
            float degrees = effect.End * 9f * Mathf.Sin(Mathf.PI * t);
            q0 = Rotate(q0, pivot, degrees);
            q1 = Rotate(q1, pivot, degrees);
            q2 = Rotate(q2, pivot, degrees);
            q3 = Rotate(q3, pivot, degrees);
        }

        private void DrawNode(Painter2D painter, Wire wire, Vector2 centre, float now, bool target)
        {
            float radius = (target ? 11f : NodeRadius) * _scale;
            painter.fillColor = Palette[wire.Colour % Palette.Length];
            painter.strokeColor = NodeEdge;
            painter.lineWidth = 2.5f * _scale;
            painter.BeginPath();
            painter.Arc(ToLocal(centre), radius, Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Fill();
            painter.Stroke();

            if (!wire.Cut)
            {
                return;
            }

            // A loose end waits to be picked up: a ring that breathes.
            Color ring = _highlight;
            ring.a = target ? 1f : 0.45f + (0.4f * Mathf.Sin(now * 5f));
            painter.strokeColor = ring;
            painter.lineWidth = (target ? 3.5f : 1.8f) * _scale;
            painter.BeginPath();
            painter.Arc(ToLocal(centre), radius + (1.5f * _scale), Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Stroke();
        }

        private void DrawSpark(Painter2D painter, Effect effect, float t)
        {
            float leg = Mathf.Abs(effect.To - effect.From);
            float longest = Mathf.Max(effect.From, 1f - effect.From);
            float go = leg <= 0f ? 1f : Mathf.Min(1f, t * longest / leg);
            if (go >= 1f)
            {
                return;
            }

            Vector2 point = ToLocal(PointAt(effect.Wire, Mathf.Lerp(effect.From, effect.To, go)));
            painter.fillColor = SparkGlow;
            painter.BeginPath();
            painter.Arc(point, 9f * _scale, Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Fill();
            painter.fillColor = SparkCore;
            painter.BeginPath();
            painter.Arc(point, 5f * _scale, Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Fill();
        }

        /// <summary>A jagged line from a to b, new every frame so it crackles.</summary>
        private void DrawArc(Painter2D painter, Vector2 a, Vector2 b, float strength)
        {
            // A kink every ~16 units, so the arc between two far-apart loose ends crackles as much as a short one.
            Vector2 span = b - a;
            int steps = Mathf.Clamp(Mathf.CeilToInt(span.magnitude / 16f), 6, 18);
            float wander = Mathf.Min(16f, 8f + (span.magnitude * 0.08f));
            Vector2 normal = new Vector2(-span.y, span.x).normalized;
            _scratch.Clear();
            for (int k = 0; k <= steps; k++)
            {
                float jitter = k == 0 || k == steps ? 0f : Random.Range(-0.5f, 0.5f) * wander;
                _scratch.Add(ToLocal(a + (span * (k / (float)steps)) + (normal * jitter)));
            }

            foreach ((Color colour, float width) in new[] { (SparkGlow, 4f), (SparkCore, 1.6f) })
            {
                Color c = colour;
                c.a *= strength;
                painter.strokeColor = c;
                painter.lineWidth = width * _scale;
                painter.BeginPath();
                painter.MoveTo(_scratch[0]);
                for (int k = 1; k < _scratch.Count; k++)
                {
                    painter.LineTo(_scratch[k]);
                }

                painter.Stroke();
            }
        }

        private void DrawFleck(Painter2D painter, Effect effect, float t)
        {
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            Vector2 direction = effect.B - effect.A;
            float reach = direction.magnitude;
            direction /= Mathf.Max(0.001f, reach);
            float head = reach * eased;
            float tail = Mathf.Max(0f, head - 6f);
            Color c = Fleck;
            c.a = 1f - t;
            painter.strokeColor = c;
            painter.lineWidth = 1.6f * _scale;
            painter.BeginPath();
            painter.MoveTo(ToLocal(effect.A + (direction * tail)));
            painter.LineTo(ToLocal(effect.A + (direction * head)));
            painter.Stroke();
        }
    }
}
