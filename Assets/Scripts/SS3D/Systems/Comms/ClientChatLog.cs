using System;
using System.Collections.Generic;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Client: every line the chat window lists. The server's chat lines in id order (<see cref="OocChatHistory"/>), with
    /// what this player heard (comms.md §9, <see cref="HeardLines"/>) and saw done (action-messages.md §6) among them where it
    /// arrived. Those are this client's own: the server never sends, keeps or replays them. Each channel of them drops its
    /// own oldest lines, as the chat does, so a busy room can't push the rest out of the log.
    /// </summary>
    public sealed class ClientChatLog
    {
        /// <summary>The client's own lines number from here, clear of the server's ids.</summary>
        private const long FirstOwnId = 1L << 40;

        private readonly int _capacity;
        private readonly OocChatHistory _chat;

        // AfterId is the newest chat line when this one came: no clocks are compared, and a history replay that comes
        // later still lands before it.
        private readonly List<(long AfterId, OocChatMessage Line)> _own = new();
        private readonly List<OocChatMessage> _merged = new();
        private int _mergedVersion = -1;
        private long _nextOwnId = FirstOwnId;

        public ClientChatLog(int capacity)
        {
            _capacity = Math.Max(1, capacity);
            _chat = new OocChatHistory(_capacity);
        }

        /// <summary>Goes up whenever <see cref="Messages"/> changes.</summary>
        public int Version { get; private set; }

        /// <summary>The newest id the server gave; the client's own lines don't count.</summary>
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
        public void AddAction(string text) => AddOwn(new OocChatMessage { Channel = OocChannel.Action, Text = text });

        /// <summary>A line of the client's own (<see cref="OocChatRules.IsInWorld"/>); the log numbers and dates it.</summary>
        public void AddOwn(OocChatMessage line)
        {
            if (string.IsNullOrEmpty(line.Text))
            {
                return;
            }

            line.Id = _nextOwnId++;
            line.UnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            line.SpeakerObjectId = -1;
            _own.Add((_chat.LastId, line));

            bool IsSameChannel((long AfterId, OocChatMessage Line) own) => own.Line.Channel == line.Channel;
            if (_own.FindAll(IsSameChannel).Count > _capacity)
            {
                _own.RemoveAt(_own.FindIndex(IsSameChannel));
            }

            Version++;
        }

        public void Clear()
        {
            _chat.Clear();
            _own.Clear();
            Version++;
        }

        private void Merge()
        {
            _mergedVersion = Version;
            _merged.Clear();
            int next = 0;
            foreach (OocChatMessage message in _chat.Messages)
            {
                while (next < _own.Count && _own[next].AfterId < message.Id)
                {
                    _merged.Add(_own[next++].Line);
                }

                _merged.Add(message);
            }

            while (next < _own.Count)
            {
                _merged.Add(_own[next++].Line);
            }
        }
    }
}
