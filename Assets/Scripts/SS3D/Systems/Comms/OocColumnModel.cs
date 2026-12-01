using System.Collections.Generic;
using SS3D.Systems.Settings;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// What the HUD's out-of-character column shows (comms.md §7), with no Unity in it (EditMode-tested). The column
    /// is quiet when idle: a new line shows for <see cref="ShowSeconds"/>, fades over <see cref="FadeSeconds"/> and
    /// goes. Recalling it (a held key, hovering it, or the always-visible setting) shows the last
    /// <see cref="RecallLines"/> lines of the log instead. A persistent line (an admin's message to this player)
    /// stays at the top until dismissed. Channels the player filtered out (<see cref="Hidden"/>) never show; server
    /// notices and persistent lines can't be filtered.
    /// </summary>
    public sealed class OocColumnModel
    {
        public const float ShowSeconds = 8f;
        public const float FadeSeconds = 1.5f;
        public const int RecallLines = 12;
        /// <summary>Fresh lines shown at once; older ones drop off the top early.</summary>
        public const int MaxFresh = 6;
        /// <summary>
        /// A line stamped further in the past than this arrived as a history replay (joining mid-round), not live:
        /// it goes to the log, never flashes up in the column.
        /// </summary>
        public const long LiveWindowSeconds = 30;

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
        /// is the column's clock in seconds; <paramref name="nowUnixSeconds"/> the wall clock, to tell a replay.
        /// </summary>
        public bool Receive(OocChatMessage message, float now, long nowUnixSeconds)
        {
            if (message.Persistent)
            {
                if (!_persistentIds.Add(message.Id)) return false;
                _persistent.Add(message);
                return true;
            }

            if (Hides(message) || message.UnixSeconds < nowUnixSeconds - LiveWindowSeconds) return false;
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
        /// <paramref name="log"/> (oldest first) or the fresh lines still fading.
        /// </summary>
        public void Collect(float now, bool recalled, IEnumerable<OocChatMessage> log, List<Shown> into)
        {
            into.Clear();
            foreach (OocChatMessage message in _persistent) into.Add(new Shown(message, 1f, pinned: true));

            _fresh.RemoveAll(entry => Opacity(now - entry.ArrivedAt) <= 0f);
            if (recalled)
            {
                List<OocChatMessage> recent = new();
                if (log != null)
                {
                    foreach (OocChatMessage message in log)
                    {
                        // An admin's message to you is pinned above until dismissed; after that it's history like any
                        // other line.
                        if (IsPinned(message.Id) || Hides(message)) continue;
                        recent.Add(message);
                    }
                }

                for (int i = System.Math.Max(0, recent.Count - RecallLines); i < recent.Count; i++)
                    into.Add(new Shown(recent[i], 1f));
                return;
            }

            foreach ((OocChatMessage message, float arrivedAt) in _fresh)
                if (!Hides(message)) into.Add(new Shown(message, Opacity(now - arrivedAt)));
        }
    }
}
