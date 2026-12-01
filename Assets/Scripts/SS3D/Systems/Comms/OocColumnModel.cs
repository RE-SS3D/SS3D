using System.Collections.Generic;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// What the HUD's out-of-character column shows (comms.md §7), with no Unity in it (EditMode-tested). The column
    /// is quiet when idle: a new line shows for <see cref="ShowSeconds"/>, fades over <see cref="FadeSeconds"/> and
    /// goes. Recalling it (a held key, hovering it, or the always-visible setting) shows the last
    /// <see cref="RecallLines"/> lines of the log instead. A persistent line (an admin's message to this player)
    /// stays at the top until dismissed.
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

            public Shown(OocChatMessage message, float opacity)
            {
                Message = message;
                Opacity = opacity;
            }

            public bool Persistent => Message.Persistent;
        }

        private readonly List<(OocChatMessage Message, float ArrivedAt)> _fresh = new();
        private readonly List<OocChatMessage> _persistent = new();
        private readonly HashSet<long> _persistentIds = new();

        public int PersistentCount => _persistent.Count;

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

            if (message.UnixSeconds < nowUnixSeconds - LiveWindowSeconds) return false;
            _fresh.Add((message, now));
            while (_fresh.Count > MaxFresh) _fresh.RemoveAt(0);
            return true;
        }

        public void Dismiss(long id)
        {
            if (!_persistentIds.Remove(id)) return;
            _persistent.RemoveAll(message => message.Id == id);
        }

        public void Clear()
        {
            _fresh.Clear();
            _persistent.Clear();
            _persistentIds.Clear();
        }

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
            foreach (OocChatMessage message in _persistent) into.Add(new Shown(message, 1f));

            _fresh.RemoveAll(entry => Opacity(now - entry.ArrivedAt) <= 0f);
            if (recalled)
            {
                List<OocChatMessage> recent = new();
                if (log != null)
                {
                    foreach (OocChatMessage message in log)
                    {
                        if (_persistentIds.Contains(message.Id)) continue;
                        recent.Add(message);
                    }
                }

                for (int i = System.Math.Max(0, recent.Count - RecallLines); i < recent.Count; i++)
                    into.Add(new Shown(recent[i], 1f));
                return;
            }

            foreach ((OocChatMessage message, float arrivedAt) in _fresh)
                into.Add(new Shown(message, Opacity(now - arrivedAt)));
        }
    }
}
