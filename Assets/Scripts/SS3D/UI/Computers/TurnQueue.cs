using System.Collections.Generic;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// Whose turn it is at something one person works at a time: the first to come has it, and when they leave it goes to the
    /// next in line.
    /// </summary>
    public sealed class TurnQueue<T>
    {
        private readonly List<T> _line = new();

        public bool IsEmpty => _line.Count == 0;

        /// <summary>Joins the end of the line, or keeps the place they had. True when it is their turn.</summary>
        public bool Join(T who)
        {
            if (!_line.Contains(who))
            {
                _line.Add(who);
            }

            return HasTurn(who);
        }

        /// <summary>Leaves the line. True when that makes it <paramref name="next"/>'s turn.</summary>
        public bool Leave(T who, out T next)
        {
            bool hadTurn = HasTurn(who);
            _line.Remove(who);
            bool passes = hadTurn && _line.Count > 0;
            next = passes ? _line[0] : default;
            return passes;
        }

        public void Clear() => _line.Clear();

        private bool HasTurn(T who) => _line.Count > 0 && EqualityComparer<T>.Default.Equals(_line[0], who);
    }
}
