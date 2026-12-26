using System;
using System.Collections.Generic;
using System.Text;
using SS3D.Systems.IngameConsoleSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.DevConsole
{
    /// <summary>
    /// Draws a console line with each word in the colour of what it is. The colours are DevConsole.uss's: one unseen label per
    /// kind wears its class, and its colour is read back for the rich text, which has to name one.
    /// </summary>
    internal sealed class DevConsoleWords : VisualElement
    {
        private readonly Dictionary<CommandWordKind, Label> _samples = new();
        private readonly Label _ghost;
        private readonly Label _lit;

        public DevConsoleWords()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("con-words");
            foreach (CommandWordKind kind in Enum.GetValues(typeof(CommandWordKind)))
            {
                _samples[kind] = Sample("con-word--" + kind.ToString().ToLowerInvariant());
            }

            _ghost = Sample("con-word--ghost");
            _lit = Sample("con-word--lit");
        }

        /// <param name="line">The line as typed.</param>
        /// <param name="marks">What its words are.</param>
        /// <param name="unfinished">Where a word starts that isn't wrong yet, only not finished; -1 for none.</param>
        /// <param name="ghost">What Tab would add at the end.</param>
        public string Paint(string line, IReadOnlyList<CommandMark> marks, int unfinished = -1, string ghost = null)
        {
            StringBuilder text = new();
            int at = 0;
            foreach (CommandMark mark in marks)
            {
                bool bad = mark.Kind == CommandWordKind.Bad && mark.Word.From != unfinished;
                Label sample = _samples[mark.Kind == CommandWordKind.Bad && !bad ? CommandWordKind.Text : mark.Kind];
                Escape(text, line, at, mark.Word.From);
                text.Append(bad ? "<u>" : string.Empty);
                Tint(text, sample, line, mark.Word.From, mark.Word.To);
                text.Append(bad ? "</u>" : string.Empty);
                at = mark.Word.To;
            }

            Escape(text, line, at, line.Length);
            if (!string.IsNullOrEmpty(ghost))
            {
                Tint(text, _ghost, ghost, 0, ghost.Length);
            }

            return text.ToString();
        }

        /// <summary>A name with the letters that matched lit and underlined.</summary>
        public string Light(string name, IReadOnlyList<int> letters)
        {
            StringBuilder text = new();
            int at = 0;
            for (int i = 0; i < letters.Count;)
            {
                int end = i + 1;
                while (end < letters.Count && letters[end] == letters[end - 1] + 1)
                {
                    end++;
                }

                int from = letters[i];
                int to = letters[end - 1] + 1;
                Escape(text, name, at, from);
                text.Append("<u>");
                Tint(text, _lit, name, from, to);
                text.Append("</u>");
                at = to;
                i = end;
            }

            Escape(text, name, at, name.Length);
            return text.ToString();
        }

        private Label Sample(string cls)
        {
            Label sample = new() { pickingMode = PickingMode.Ignore };
            sample.AddToClassList(cls);
            Add(sample);
            return sample;
        }

        private static void Tint(StringBuilder text, Label sample, string line, int from, int to)
        {
            text.Append("<color=#").Append(ColorUtility.ToHtmlStringRGBA(sample.resolvedStyle.color)).Append('>');
            Escape(text, line, from, to);
            text.Append("</color>");
        }

        /// <summary>Typed text could spell a tag; a lone <c>&lt;</c> can't.</summary>
        private static void Escape(StringBuilder text, string line, int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                if (line[i] == '<')
                {
                    text.Append("<noparse><</noparse>");
                }
                else
                {
                    text.Append(line[i]);
                }
            }
        }
    }
}
