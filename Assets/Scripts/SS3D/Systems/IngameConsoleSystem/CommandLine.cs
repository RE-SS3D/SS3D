using System.Collections.Generic;
using System.Text;

namespace SS3D.Systems.IngameConsoleSystem
{
    /// <summary>One word of a console line: its text without quotes, and the letters of the line it takes up.</summary>
    public readonly struct CommandWord
    {
        public CommandWord(int from, int to, string text)
        {
            From = from;
            To = to;
            Text = text;
        }

        public int From { get; }

        /// <summary>The first letter after it.</summary>
        public int To { get; }

        public string Text { get; }
    }

    /// <summary>Splits a console line into words, for running it (<see cref="CommandRegistry.Tokenize"/>) and for drawing it.</summary>
    public static class CommandLine
    {
        /// <summary>
        /// Split on whitespace (runs collapse); <c>"double quotes"</c> group words into one. An unterminated quote runs to the
        /// end of the line.
        /// </summary>
        public static List<CommandWord> Words(string line)
        {
            List<CommandWord> words = new();
            if (string.IsNullOrEmpty(line))
            {
                return words;
            }

            StringBuilder text = new();
            bool quoted = false;
            int from = -1;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (!quoted && char.IsWhiteSpace(c))
                {
                    if (from >= 0)
                    {
                        words.Add(new CommandWord(from, i, text.ToString()));
                        text.Clear();
                        from = -1;
                    }

                    continue;
                }

                if (from < 0)
                {
                    from = i;
                }

                if (c == '"')
                {
                    quoted = !quoted;
                }
                else
                {
                    text.Append(c);
                }
            }

            if (from >= 0)
            {
                words.Add(new CommandWord(from, line.Length, text.ToString()));
            }

            return words;
        }
    }
}
