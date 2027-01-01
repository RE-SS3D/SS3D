using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.Systems.Bureaucracy
{
    /// <summary>
    /// The forms a photocopier can print (/tg/ <c>strings/blanks</c>), read from <c>Resources/BlankForms.json</c>, and how one
    /// is laid out on a sheet: printed lines, not characters, for what is filled in, so a side's character limit stays free for
    /// whoever fills it. A long form is set smaller and goes on to the back.
    /// </summary>
    public static class BlankForms
    {
        private const string ResourceName = "BlankForms";

        private const int Left = 70;
        private const int Width = 860;
        private const int Top = 50;
        private const int Bottom = 1265;

        /// <summary>The print font's letters are all this wide, for each unit of size.</summary>
        private const float LetterWidth = 0.6f;
        private const float LineHeight = 1.25f;

        /// <summary>Text sizes tried from the largest: one side down to the first number, then both sides down to the second.</summary>
        private const int LargestText = 30;
        private const int SmallestOneSided = 23;
        private const int SmallestText = 15;

        /// <summary>Lines and texts on a side, under <see cref="CanvasLimits.MaxOpsPerSide"/> with room to fill it in.</summary>
        private const int MaxOps = 72;
        private const int MaxChars = 1300;

        private static readonly Color32 Ink = new(34, 34, 40, 255);
        private static readonly Color32 Faint = new(120, 118, 112, 255);
        private static readonly Color32 Rule = new(160, 156, 148, 255);
        private static readonly Color32 OnBand = new(244, 241, 232, 255);

        [SessionScoped]
        private static BlankForm[] Loaded;

        public static IReadOnlyList<BlankForm> All => Loaded ??= Load();

        [SessionReset(StateScope.Session)]
        private static int Forget()
        {
            Loaded = null;
            return 0;
        }

        public static bool TryGet(int index, out BlankForm form)
        {
            form = index >= 0 && index < All.Count ? All[index] : null;
            return form != null;
        }

        /// <summary>The form as edits for the front, and for the back when it needs one.</summary>
        public static List<List<CanvasOp>> Print(BlankForm form, byte font)
        {
            List<List<CanvasOp>> pages = null;
            for (int size = LargestText; size >= SmallestText; size--)
            {
                pages = new Layout(font, size, form.Colour).Run(form.Blocks);
                if (Fits(pages, size >= SmallestOneSided ? 1 : 2))
                {
                    return pages;
                }
            }

            return pages;
        }

        /// <summary>
        /// A photocopy of <paramref name="ops"/>: colours come out as shades of toner, light on dark still readable, and pale
        /// when the cartridge is <paramref name="low"/> (/tg/ copies in grey then). Stamps keep their picture.
        /// </summary>
        public static List<CanvasOp> Photocopy(IReadOnlyList<CanvasOp> ops, bool low)
        {
            float darkest = low ? 0.56f : 0.1f;
            List<CanvasOp> copy = new(ops.Count);
            foreach (CanvasOp op in ops)
            {
                Color colour = op.Color;
                byte shade = (byte)Mathf.RoundToInt(Mathf.Lerp(darkest, 1f, colour.grayscale) * 255f);
                copy.Add(new CanvasOp
                {
                    Kind = op.Kind,
                    X = op.X,
                    Y = op.Y,
                    Width = op.Width,
                    Height = op.Height,
                    Text = op.Text,
                    Font = op.Font,
                    Color = new Color32(shade, shade, shade, op.Color.a),
                    Size = op.Size,
                    Points = (ushort[])op.Points.Clone(),
                    Stamp = op.Stamp,
                    Rotation = op.Rotation,
                });
            }

            return copy;
        }

        private static bool Fits(List<List<CanvasOp>> pages, int most)
        {
            if (pages.Count > most)
            {
                return false;
            }

            foreach (List<CanvasOp> page in pages)
            {
                int chars = 0;
                foreach (CanvasOp op in page)
                {
                    chars += op.Text.Length;
                }

                if (page.Count > MaxOps || chars > MaxChars)
                {
                    return false;
                }
            }

            return true;
        }

        private static BlankForm[] Load()
        {
            TextAsset json = Resources.Load<TextAsset>(ResourceName);
            FormList list = json != null ? JsonUtility.FromJson<FormList>(json.text) : null;
            return list?.Forms ?? Array.Empty<BlankForm>();
        }

        [Serializable]
        private sealed class FormList
        {
            [SerializeField]
            private BlankForm[] forms = Array.Empty<BlankForm>();

            public BlankForm[] Forms => forms;
        }

        /// <summary>Sets a form's blocks down the page at one text size, turning over when a side is full.</summary>
        private sealed class Layout
        {
            private readonly byte _font;
            private readonly int _size;
            private readonly Color32 _colour;
            private readonly List<List<CanvasOp>> _pages = new() { new List<CanvasOp>() };
            private float _y = Top;

            public Layout(byte font, int size, Color32 colour)
            {
                _font = font;
                _size = size;
                _colour = colour;
            }

            private List<CanvasOp> Page => _pages[^1];

            private float Row => _size * LineHeight;

            private byte Fine => (byte)Mathf.Max(CanvasLimits.MinTextSize + 1, Mathf.RoundToInt(_size * 0.72f));

            public List<List<CanvasOp>> Run(BlankFormBlock[] blocks)
            {
                for (int i = 0; i < blocks.Length; i++)
                {
                    BlankFormBlock block = blocks[i];
                    float height = HeightOf(block);

                    // What is written under a heading stays with it.
                    for (int next = i + 1; next < blocks.Length && blocks[next - 1].Kind is "band" or "head" or "label"; next++)
                    {
                        height += HeightOf(blocks[next]);
                    }

                    if (_y + height > Bottom && Page.Count > 0)
                    {
                        _pages.Add(new List<CanvasOp>());
                        _y = Top;
                    }

                    Put(block);
                    _y += HeightOf(block);
                }

                return _pages;
            }

            private float HeightOf(BlankFormBlock block) => block.Kind switch
            {
                "band" => (Wrap(block.Text, _size, Width).Count * Row) + (_size * 1.1f),
                "head" => (Wrap(block.Text, _size, Width).Count * Row) + (_size * 0.35f),
                "label" or "text" => (Wrap(block.Text, _size, Width).Count * Row) + (_size * 0.2f),
                "fine" => (Wrap(block.Text, Fine, Width).Count * Fine * LineHeight) + (_size * 0.3f),
                "field" => _size * 1.55f,
                "row" => RowHeight(block.Cells),
                _ => _size * 0.8f, // a rule
            };

            private float RowHeight(string[] cells)
            {
                int most = 1;
                foreach (string cell in cells)
                {
                    most = Mathf.Max(most, Wrap(cell, _size, Width / Mathf.Max(1, cells.Length)).Count);
                }

                return (most * Row) + (_size * 0.35f);
            }

            private void Put(BlankFormBlock block)
            {
                switch (block.Kind)
                {
                    case "band":
                        Band(block.Text);
                        break;
                    case "head":
                        Centred(block.Text, _y, _size, Ink);
                        break;
                    case "label":
                    case "text":
                        Lines(block.Text, Left, _y, _size, Width, Ink);
                        break;
                    case "fine":
                        Lines(block.Text, Left, _y, Fine, Width, Faint);
                        break;
                    case "field":
                        Field(block);
                        break;
                    case "row":
                        for (int i = 0; i < block.Cells.Length; i++)
                        {
                            int width = Width / block.Cells.Length;
                            Lines(block.Cells[i], Left + (i * width), _y, _size, width, Ink);
                        }

                        break;
                    default:
                        Line(Left, Left + Width, _y + (_size * 0.3f), Rule, 3);
                        break;
                }
            }

            private void Band(string text)
            {
                float height = (Wrap(text, _size, Width).Count * Row) + (_size * 0.4f);
                Line(Left, Left + Width, _y + (_size * 0.2f) + (height * 0.5f), _colour, (byte)Mathf.Clamp(height, 1f, 255f));
                Centred(text, _y + (_size * 0.4f), _size, OnBand);
            }

            // "1." and its line, a line as long as the form asks, or a line and what stands after it.
            private void Field(BlankFormBlock block)
            {
                float letter = _size * LetterWidth;
                float from = Left;
                float baseline = _y + (_size * 1.25f);
                if (!string.IsNullOrEmpty(block.Text))
                {
                    Text(block.Text, from, _y + (_size * 0.25f), _size, Width, Ink);
                    from += (block.Text.Length + 1) * letter;
                }

                float room = Left + Width - from - (string.IsNullOrEmpty(block.After) ? 0f : (block.After.Length + 1) * letter);
                float to = from + Mathf.Min(room, Mathf.Max(3, block.Blanks) * letter * LongLines(block));
                Line(from, to, baseline, Rule, 2);
                if (!string.IsNullOrEmpty(block.After))
                {
                    Text(block.After, to + letter, _y + (_size * 0.25f), _size, Width, Ink);
                }
            }

            // /tg/'s lines fill its narrow page: 35 characters or more run the width of this one.
            private static float LongLines(BlankFormBlock block) => block.Blanks >= 30 ? 10f : 1f;

            private void Lines(string text, float x, float y, int size, float width, Color32 colour)
            {
                foreach (string line in Wrap(text, size, width))
                {
                    Text(line, x, y, size, width, colour);
                    y += size * LineHeight;
                }
            }

            private void Centred(string text, float y, int size, Color32 colour)
            {
                foreach (string line in Wrap(text, size, Width))
                {
                    Text(line, Left + ((Width - (line.Length * size * LetterWidth)) * 0.5f), y, size, Width, colour);
                    y += size * LineHeight;
                }
            }

            private void Text(string text, float x, float y, int size, float width, Color32 colour)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    return;
                }

                float boxWidth = Mathf.Min(width, (text.Length + 2) * size * LetterWidth);
                boxWidth = Mathf.Min(boxWidth, 1000f - x);
                Page.Add(CanvasOp.TextBox((ushort)x, (ushort)y, (ushort)boxWidth, (ushort)(size * 1.5f), text, _font, colour, (byte)size));
            }

            private void Line(float from, float to, float y, Color32 colour, byte thickness) =>
                Page.Add(CanvasOp.StraightLine((ushort)from, (ushort)y, (ushort)to, (ushort)y, colour, thickness));

            private static List<string> Wrap(string text, int size, float width)
            {
                int most = Mathf.Max(4, Mathf.FloorToInt(width / (size * LetterWidth)) - 1);
                List<string> lines = new();
                foreach (string paragraph in (text ?? string.Empty).Split('\n'))
                {
                    string line = string.Empty;
                    foreach (string word in paragraph.Split(' '))
                    {
                        if (line.Length > 0 && line.Length + 1 + word.Length > most)
                        {
                            lines.Add(line);
                            line = word;
                        }
                        else
                        {
                            line = line.Length > 0 ? line + " " + word : word;
                        }
                    }

                    lines.Add(line);
                }

                return lines;
            }
        }
    }
}
