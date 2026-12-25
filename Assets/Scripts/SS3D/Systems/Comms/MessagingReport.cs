using System.Collections.Generic;
using System.IO;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Comms
{
    /// <summary>What the Messaging app's screen is sent.</summary>
    public sealed class MessagingReport
    {
        public MessageRefusal Refusal { get; set; }

        /// <summary>The last written in first.</summary>
        public List<Conversation> Conversations { get; } = new();

        /// <summary>Everyone else whose card is in a device, by name.</summary>
        public List<(CrewRecordId Id, string Name, string Job)> People { get; } = new();

        public static MessagingReport Read(BinaryReader data)
        {
            MessagingReport report = new() { Refusal = (MessageRefusal)data.ReadByte() };
            for (int left = data.ReadUInt16(); left > 0; left--)
            {
                report.Conversations.Add(Conversation.Read(data));
            }

            for (int left = data.ReadUInt16(); left > 0; left--)
            {
                report.People.Add((new CrewRecordId(data.ReadUInt32()), data.ReadString(), data.ReadString()));
            }

            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write((byte)Refusal);
            data.Write((ushort)Conversations.Count);
            foreach (Conversation conversation in Conversations)
            {
                conversation.Write(data);
            }

            data.Write((ushort)People.Count);
            foreach ((CrewRecordId id, string name, string job) in People)
            {
                data.Write(id.Value);
                data.Write(name);
                data.Write(job);
            }
        }
    }
}
