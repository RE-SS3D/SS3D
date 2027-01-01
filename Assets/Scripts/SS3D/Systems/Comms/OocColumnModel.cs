using System;
using System.Collections.Generic;
using SS3D.Systems.Settings;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// What the HUD's out-of-character column shows (comms.md §7), with no Unity in it (EditMode-tested). The column
    /// is quiet when idle: a new line shows for <see cref="ShowSeconds"/>, fades over <see cref="FadeSeconds"/> and
    /// goes. Recalling it (a held key, hovering it, or the always-visible setting) shows the last
    /// <see cref="RecallLines"/> lines of the log instead, what the player heard included, with the last
    /// <see cref="RecallActionLines"/> action lines among them. A persistent line (an admin's message to this player)
    /// stays at the top until dismissed. Channels the player filtered out (<see cref="Hidden"/>) never show; server
    /// notices and persistent lines can't be filtered.
    /// </summary>
    public sealed class OocColumnModel
    {
        public const float ShowSeconds = 8f;
        public const float FadeSeconds = 1.5f;
        public const int RecallLines = 30;
        /// <summary>
        /// Action lines recalled beside the talk, at most. The panel doesn't scroll and holds about seven lines of talk at
        /// its default place, so more of these would push the talk off its far edge. A shorter one keeps fewer
        /// (<see cref="ActionLinesBeside"/>).
        /// </summary>
        public const int RecallActionLines = 6;

        // What a line takes in the column with its gap, in its own pixels (OocColumn.uss): a row of words, and around it an
        // action line's padding, or a talk line's with who said it above. An admin help line can add "Click to reply", and
        // an admin's message to you has a frame.
        private const float RowHeight = 16f;
        private const int RowLetters = 48;
        private const float ActionFrame = 8f;
        private const float TalkFrame = 30f;
        private const float ReplyRow = 18f;
        private const float DirectFrame = 4f;

        /// <summary>Fresh lines shown at once; older ones drop off the top early.</summary>
        public const int MaxFresh = 6;

        public readonly struct Shown
        {
            public readonly OocChatMessage Message;
            public readonly float Opacity;

            /// <summary>Pinned on top with a dismiss button: an admin's message to you that you haven't dismissed.</summary>
            public readonly bool Pinned;

            public Shown(OocChatMessage message, float opacity, bool pinned = false)
            {
                Message = message;
                Opacity = opacity;
                Pinned = pinned;
            }
        }

        private readonly List<(OocChatMessage Message, float ArrivedAt)> _fresh = new();
        private readonly List<OocChatMessage> _persistent = new();
        private readonly HashSet<long> _persistentIds = new();

        public int PersistentCount => _persistent.Count;

        /// <summary>The channels this player filtered out of the column (comms.md §7).</summary>
        public OocColumnFilter Hidden { get; set; }

        /// <summary>The line's channel is filtered out. Server notices and an admin's message to you always show.</summary>
        public bool Hides(OocChatMessage message) =>
            !message.Persistent && !message.IsSystem && (Hidden & (OocColumnFilter)(1 << (int)message.Channel)) != 0;

        /// <summary>
        /// A line arrived. Returns true when it's live and shows (persistent lines always are). <paramref name="now"/>
        /// is the column's clock in seconds. History the server replays (joining mid-round) comes marked
        /// <see cref="OocChatMessage.Replay"/>: it goes to the log and never flashes up. No clocks are compared, so a
        /// player whose clock runs ahead of the server's still sees live lines.
        /// </summary>
        public bool Receive(OocChatMessage message, float now)
        {
            if (message.Persistent)
            {
                if (!_persistentIds.Add(message.Id)) return false;
                _persistent.Add(message);
                return true;
            }

            if (Hides(message) || message.Replay) return false;
            _fresh.Add((message, now));
            while (_fresh.Count > MaxFresh) _fresh.RemoveAt(0);
            return true;
        }

        /// <summary>
        /// Unpins an admin's message for good: its id stays known, so a repeat doesn't pin it again. Recall still
        /// shows it, as an ordinary line of history.
        /// </summary>
        public void Dismiss(long id) => _persistent.RemoveAll(message => message.Id == id);

        public void Clear()
        {
            _fresh.Clear();
            _persistent.Clear();
            _persistentIds.Clear();
        }

        private bool IsPinned(long id) => _persistent.Exists(message => message.Id == id);

        /// <summary>1 while new, then down to 0 over the fade.</summary>
        public static float Opacity(float age)
        {
            if (age < ShowSeconds) return 1f;
            float fade = (age - ShowSeconds) / FadeSeconds;
            return fade >= 1f ? 0f : 1f - fade;
        }

        /// <summary>
        /// The lines to draw, top to bottom: persistent lines first, then either the recalled history from
        /// <paramref name="log"/> (oldest first) or the fresh lines still fading. Without <paramref name="withInWorld"/> the
        /// history is the out-of-character talk alone: a column that is only kept in view must not repeat the speech bubbles,
        /// the radio and the action feed as they happen.
        /// <paramref name="room"/> is the height the lines have, in the column's pixels: the pinned lines take theirs first,
        /// and history that doesn't fit under them is left out.
        /// </summary>
        public void Collect(float now, bool recalled, IEnumerable<OocChatMessage> log, List<Shown> into, bool withInWorld = true,
            float room = float.PositiveInfinity)
        {
            into.Clear();
            float left = room;
            foreach (OocChatMessage message in _persistent)
            {
                into.Add(new Shown(message, 1f, pinned: true));
                left -= HeightOf(message);
            }

            _fresh.RemoveAll(entry => Opacity(now - entry.ArrivedAt) <= 0f);
            if (recalled)
            {
                List<OocChatMessage> recent = new();
                int talk = 0;
                int actions = 0;
                if (log != null)
                {
                    foreach (OocChatMessage message in log)
                    {
                        // An admin's message to you is pinned above until dismissed; after that it's history like any
                        // other line.
                        if (IsPinned(message.Id) || Hides(message)) continue;
                        if (!withInWorld && OocChatRules.IsInWorld(message.Channel)) continue;
                        if (message.Channel == OocChannel.Action) actions++;
                        else talk++;
                        recent.Add(message);
                    }
                }

                // Each kind drops its own oldest lines. With no talk to show, the action lines get all the room.
                int oldTalk = talk - RecallLines;
                int oldActions = actions - (talk > 0 ? ActionLinesBeside(recent, left) : RecallLines);
                foreach (OocChatMessage message in recent)
                {
                    bool old = message.Channel == OocChannel.Action ? oldActions-- > 0 : oldTalk-- > 0;
                    if (!old) into.Add(new Shown(message, 1f));
                }

                if (_persistent.Count > 0) FitUnderPinned(into, left);
                return;
            }

            foreach ((OocChatMessage message, float arrivedAt) in _fresh)
                if (!Hides(message)) into.Add(new Shown(message, Opacity(now - arrivedAt)));
        }

        /// <summary>
        /// Leaves out the oldest history past <paramref name="room"/>. The panel cuts off its far end, where the pinned lines
        /// are, so without this a busy chat would hide an admin's message nobody has read yet.
        /// </summary>
        private void FitUnderPinned(List<Shown> into, float room)
        {
            int first = into.Count;
            while (first > _persistent.Count)
            {
                room -= HeightOf(into[first - 1].Message);
                if (room < 0f) break;
                first--;
            }

            into.RemoveRange(_persistent.Count, first - _persistent.Count);
        }

        /// <summary>
        /// How many of the newest action lines go beside the talk: they take half of <paramref name="room"/> at most, and never
        /// so much that the newest line of talk is cut off. In the smallest panel that is none.
        /// </summary>
        private static int ActionLinesBeside(List<OocChatMessage> recent, float room)
        {
            float left = Math.Min(room / 2f, room - HeightOf(recent.FindLast(message => message.Channel != OocChannel.Action)));
            int kept = 0;
            for (int i = recent.Count - 1; i >= 0 && kept < RecallActionLines; i--)
            {
                if (recent[i].Channel != OocChannel.Action) continue;
                left -= HeightOf(recent[i]);
                if (left < 0f) break;
                kept++;
            }

            return kept;
        }

        private static float HeightOf(OocChatMessage message)
        {
            int rows = Math.Max(1, ((message.Text?.Length ?? 0) + RowLetters - 1) / RowLetters);
            return (rows * RowHeight)
                + (message.Channel == OocChannel.Action ? ActionFrame : TalkFrame)
                + (message.Channel == OocChannel.Help ? ReplyRow : 0f)
                + (message.Persistent ? DirectFrame : 0f);
        }
    }
}
