using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.IngameConsoleSystem
{
    /// <summary>
    /// The lines typed in the console this session, and where Up and Down stand in them. What is in the line when Up is first
    /// pressed is the draft: only lines that start with it are offered, and Down past the newest brings it back.
    /// </summary>
    public sealed class ConsoleHistory
    {
        private const int MaxLines = 200;

        private readonly List<string> _lines = new();
        private string _draft = string.Empty;
        private int _back = -1;

        /// <summary>An earlier line is showing, not the draft.</summary>
        public bool IsBack => _back >= 0;

        /// <summary>The commands used, newest first, each once.</summary>
        public IReadOnlyList<string> RecentCommands { get; private set; } = Array.Empty<string>();

        public void Add(string line)
        {
            Leave();
            if (_lines.Count > 0 && _lines[^1] == line)
            {
                return;
            }

            _lines.Add(line);
            if (_lines.Count > MaxLines)
            {
                _lines.RemoveAt(0);
            }

            RecentCommands = Enumerable.Reverse(_lines)
                .Select(each => CommandRegistry.TrySplitLine(each, out string name, out _) ? name : null)
                .Where(name => name != null)
                .Distinct()
                .ToList();
        }

        /// <summary>The line was edited: it is the draft again.</summary>
        public void Leave() => _back = -1;

        /// <summary>One line <paramref name="older"/> or newer than <paramref name="current"/>. False when there is none.</summary>
        public bool TryStep(bool older, string current, out string line)
        {
            line = null;
            if (_back < 0)
            {
                if (!older)
                {
                    return false;
                }

                _draft = current ?? string.Empty;
            }

            List<string> past = Enumerable.Reverse(_lines)
                .Distinct()
                .Where(each => each != _draft && each.StartsWith(_draft, StringComparison.OrdinalIgnoreCase))
                .ToList();
            int back = Math.Min(past.Count - 1, _back + (older ? 1 : -1));
            if (back == _back)
            {
                return false;
            }

            _back = back;
            line = back < 0 ? _draft : past[back];
            return true;
        }
    }
}
