using System.Collections.Generic;
using System.IO;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Comms
{
    /// <summary>What one device has kept of the messages between its owner and one other person.</summary>
    public sealed class Conversation
    {
        /// <summary>The most lines kept; the oldest go first.</summary>
        public const int MaxLines = 50;

        private readonly List<(bool Mine, string Time, string Words)> _lines = new();

        public Conversation(CrewRecordId with, string name, string job)
        {
            With = with;
            Name = name;
            Job = job;
        }

        public CrewRecordId With { get; }

        public string Name { get; private set; }

        public string Job { get; private set; }

        public bool Unread { get; set; }

        /// <summary>Server: whose card was in the device when it began.</summary>
        public CrewRecordId Of { get; set; }

        /// <summary>The oldest first.</summary>
        public IReadOnlyList<(bool Mine, string Time, string Words)> Lines => _lines;

        public static Conversation Read(BinaryReader data)
        {
            Conversation conversation = new(new CrewRecordId(data.ReadUInt32()), data.ReadString(), data.ReadString()) { Unread = data.ReadBoolean() };
            for (int left = data.ReadByte(); left > 0; left--)
            {
                conversation._lines.Add((data.ReadBoolean(), data.ReadString(), data.ReadString()));
            }

            return conversation;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(With.Value);
            data.Write(Name);
            data.Write(Job);
            data.Write(Unread);
            data.Write((byte)_lines.Count);
            foreach ((bool mine, string time, string words) in _lines)
            {
                data.Write(mine);
                data.Write(time);
                data.Write(words);
            }
        }

        /// <summary>Adds a line, under the name and job the other's card has now.</summary>
        public void Add(bool mine, string time, string words, string name, string job)
        {
            Name = name;
            Job = job;
            if (_lines.Count == MaxLines)
            {
                _lines.RemoveAt(0);
            }

            _lines.Add((mine, time, words));
        }
    }
}
