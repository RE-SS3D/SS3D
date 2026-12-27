using System.Collections.Generic;
using SS3D.Systems.ActionMessages;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>What a line in the action feed is to the reader; the higher ones stay when the feed is full.</summary>
    public enum ActionFeedKind : byte
    {
        /// <summary>Someone near you did something, or a line with nobody in it: what came of something you did, what you feel.</summary>
        Routine = 0,

        /// <summary>Someone did something to you.</summary>
        AimedAtYou = 1,

        /// <summary>Someone did something hostile to you, or something hurt you: a shock, a closing door.</summary>
        Hostile = 2,

        /// <summary>Why something you tried didn't work.</summary>
        Refusal = 3,
    }

    /// <summary>
    /// What the action feed at the top of the screen shows (action-messages.md §5), with no UI in it (EditMode-tested).
    /// Newest first, each line for <see cref="ShowSeconds"/>. A line that is still up when the same one does it again is
    /// counted ("×3") and moved to the top instead of stacking. Past <see cref="MaxShown"/> the oldest of the least important
    /// goes, so a busy room can't push out what was done to you.
    /// </summary>
    public sealed class ActionFeedModel
    {
        public const int MaxShown = 5;
        public const float ShowSeconds = 5f;
        public const float FadeSeconds = 0.4f;

        private readonly List<Line> _lines = new();

        /// <summary>The lines to draw, newest first.</summary>
        public IReadOnlyList<Line> Lines => _lines;

        /// <summary>What an action line is to the reader. A refusal comes as a warning, not as one of these.</summary>
        public static ActionFeedKind KindOf(ActionLine line) =>
            line.Hostile && (line.AimedAtViewer || line.ActorId == ActionLine.NoActor) ? ActionFeedKind.Hostile
            : line.AimedAtViewer ? ActionFeedKind.AimedAtYou
            : ActionFeedKind.Routine;

        /// <summary>
        /// A line arrived. <paramref name="text"/> is rich text whose names are already safe, or plain text for a refusal;
        /// <paramref name="gesture"/> marks body language (the point), which has an icon of its own.
        /// <paramref name="actorId"/> keeps two people who read the same ("someone in a red hardsuit") apart.
        /// </summary>
        public void Add(string text, ActionFeedKind kind, bool gesture, float now, int actorId = ActionLine.NoActor)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            int shown = _lines.FindIndex(line => line.Kind == kind && line.ActorId == actorId && line.Text == text);
            Line added;
            if (shown >= 0)
            {
                added = _lines[shown];
                added.Count++;
                _lines.RemoveAt(shown);
            }
            else
            {
                added = new Line(text, kind, gesture, actorId);
            }

            added.ExpiresAt = now + ShowSeconds;
            _lines.Insert(0, added);
            if (_lines.Count > MaxShown)
            {
                _lines.RemoveAt(LeastImportant());
            }
        }

        public void Expire(float now) => _lines.RemoveAll(line => now >= line.ExpiresAt);

        public void Clear() => _lines.Clear();

        private int LeastImportant()
        {
            int least = _lines.Count - 1;
            for (int i = least - 1; i >= 0; i--)
            {
                if (_lines[i].Kind < _lines[least].Kind)
                {
                    least = i;
                }
            }

            return least;
        }

        public sealed class Line
        {
            internal Line(string text, ActionFeedKind kind, bool gesture, int actorId)
            {
                Text = text;
                Kind = kind;
                Gesture = gesture;
                ActorId = actorId;
            }

            public string Text { get; }

            public ActionFeedKind Kind { get; }

            public bool Gesture { get; }

            internal int ActorId { get; }

            /// <summary>How many times it has come while it was up.</summary>
            public int Count { get; internal set; } = 1;

            public float ExpiresAt { get; internal set; }

            /// <summary>1 while it shows, then down to 0 over its last <see cref="FadeSeconds"/>.</summary>
            public float Opacity(float now) => Mathf.Clamp01((ExpiresAt - now) / FadeSeconds);
        }
    }
}
