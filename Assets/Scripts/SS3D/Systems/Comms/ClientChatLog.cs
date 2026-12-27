using System;
using System.Collections.Generic;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Client: every line the chat window lists. The server's chat lines in id order (<see cref="OocChatHistory"/>), with
    /// the action lines this player saw (action-messages.md §6) among them where they arrived. Action lines are this
    /// client's own: the server never sends, keeps or replays them. Each kind drops its own oldest lines, so a busy room
    /// can't push the talk out of the log.
    /// </summary>
    public sealed class ClientChatLog
    {
        /// <summary>Action lines number from here, clear of the server's ids.</summary>
        private const long FirstActionId = 1L << 40;

        private readonly int _capacity;
        private readonly OocChatHistory _chat;

        // AfterId is the newest chat line when the action came: no clocks are compared, and a history replay that comes
        // later still lands before it.
        private readonly Queue<(long AfterId, OocChatMessage Line)> _actions = new();
        private readonly List<OocChatMessage> _merged = new();
        private int _mergedVersion = -1;
        private long _nextActionId = FirstActionId;

        public ClientChatLog(int capacity)
        {
            _capacity = Math.Max(1, capacity);
            _chat = new OocChatHistory(_capacity);
        }

        /// <summary>Goes up whenever <see cref="Messages"/> changes.</summary>
        public int Version { get; private set; }

        /// <summary>The newest id the server gave; action lines don't count.</summary>
        public long LastChatId => _chat.LastId;

        public IReadOnlyList<OocChatMessage> Messages
        {
            get
            {
                if (_mergedVersion != Version)
                {
                    Merge();
                }

                return _merged;
            }
        }

        /// <summary>A chat line from the server; false for one the log already has or is too full for.</summary>
        public bool Add(OocChatMessage message)
        {
            if (!_chat.Add(message))
            {
                return false;
            }

            Version++;
            return true;
        }

        /// <summary>An action line this player saw, as plain text.</summary>
        public void AddAction(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            _actions.Enqueue((_chat.LastId, new OocChatMessage
            {
                Id = _nextActionId++,
                Channel = OocChannel.Action,
                Text = text,
                UnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                SpeakerObjectId = -1,
            }));
            while (_actions.Count > _capacity)
            {
                _actions.Dequeue();
            }

            Version++;
        }

        public void Clear()
        {
            _chat.Clear();
            _actions.Clear();
            Version++;
        }

        private void Merge()
        {
            _mergedVersion = Version;
            _merged.Clear();
            using Queue<(long AfterId, OocChatMessage Line)>.Enumerator actions = _actions.GetEnumerator();
            bool more = actions.MoveNext();
            foreach (OocChatMessage message in _chat.Messages)
            {
                while (more && actions.Current.AfterId < message.Id)
                {
                    _merged.Add(actions.Current.Line);
                    more = actions.MoveNext();
                }

                _merged.Add(message);
            }

            while (more)
            {
                _merged.Add(actions.Current.Line);
                more = actions.MoveNext();
            }
        }
    }
}
