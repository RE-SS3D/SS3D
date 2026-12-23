using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// Writes a screen in, line by line from the top: text letter by letter, anything else at its turn. It only hides
    /// glyphs as they are drawn, so nothing moves and a reading may change while it is being written.
    /// </summary>
    internal sealed class WtTyping
    {
        private const float LineSeconds = 0.26f;
        private const float StaggerSeconds = 0.016f;

        private readonly VisualElement _owner;
        private readonly List<Line> _lines = new();
        private readonly IVisualElementScheduledItem _tick;
        private float _startedAt;

        public WtTyping(VisualElement owner)
        {
            _owner = owner;
            _tick = owner.schedule.Execute(Step).Every(25);
            _tick.Pause();
        }

        public void Play(VisualElement root)
        {
            Finish();
            float delay = 0f;
            root.Query(className: WtParts.LineClass).ForEach(element =>
            {
                if (!IsShown(element))
                {
                    return;
                }

                _lines.Add(new Line(element, delay));

                // A glow comes just before its text and is written with it.
                if (!element.ClassListContains(WtGlowText.GlowClass))
                {
                    delay += StaggerSeconds;
                }
            });
            _startedAt = Time.realtimeSinceStartup;
            _tick.Resume();
            Step();
        }

        private void Step()
        {
            float now = Time.realtimeSinceStartup - _startedAt;
            bool done = true;
            foreach (Line line in _lines)
            {
                done &= line.Show((now - line.Delay) / LineSeconds);
            }

            if (done)
            {
                Finish();
            }
        }

        private void Finish()
        {
            _tick.Pause();
            foreach (Line line in _lines)
            {
                line.Release();
            }

            _lines.Clear();
        }

        // The lock prompt and the controls share a space, and one of them is always put away.
        private bool IsShown(VisualElement element)
        {
            for (VisualElement at = element; at != null && at != _owner; at = at.parent)
            {
                if (at.style.display == DisplayStyle.None)
                {
                    return false;
                }
            }

            return true;
        }

        private sealed class Line
        {
            private readonly VisualElement _element;
            private readonly Label _label;
            private readonly Action<TextElement.GlyphsEnumerable> _hide;
            private float _share;

            public Line(VisualElement element, float delay)
            {
                _element = element;
                Delay = delay;
                _label = element as Label;
                if (_label != null)
                {
                    _hide = HideUnwritten;
                    _label.PostProcessTextVertices += _hide;
                }
            }

            public float Delay { get; }

            public bool Show(float share)
            {
                _share = share;
                if (_label != null)
                {
                    _label.MarkDirtyRepaint();
                }
                else
                {
                    _element.style.visibility = share > 0f ? StyleKeyword.Null : Visibility.Hidden;
                }

                return share >= 1f;
            }

            public void Release()
            {
                if (_label != null)
                {
                    _label.PostProcessTextVertices -= _hide;
                    _label.MarkDirtyRepaint();
                }

                _element.style.visibility = StyleKeyword.Null;
            }

            private void HideUnwritten(TextElement.GlyphsEnumerable glyphs)
            {
                int written = Mathf.FloorToInt(Mathf.Clamp01(_share) * glyphs.Count);
                int index = 0;
                foreach (TextElement.Glyph glyph in glyphs)
                {
                    if (index++ < written)
                    {
                        continue;
                    }

                    NativeSlice<Vertex> vertices = glyph.vertices;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vertex vertex = vertices[i];
                        vertex.position = vertices[0].position;
                        vertices[i] = vertex;
                    }
                }
            }
        }
    }
}
