using System.Collections.Generic;
using System.IO;

namespace SS3D.Systems.Economy
{
    /// <summary>What the Pay app's screen is sent.</summary>
    public sealed class PayReport
    {
        /// <summary>The account of the card in the device; false without a card, or for a card without one.</summary>
        public bool HasAccount { get; set; }

        public string Holder { get; set; } = string.Empty;

        public int Number { get; set; }

        public int Balance { get; set; }

        /// <summary>What came of the last transfer.</summary>
        public TransferResult Result { get; set; }

        /// <summary>The newest first.</summary>
        public List<(int Delta, string Reason)> History { get; } = new();

        public static PayReport Read(BinaryReader data)
        {
            PayReport report = new()
            {
                HasAccount = data.ReadBoolean(),
                Holder = data.ReadString(),
                Number = data.ReadInt32(),
                Balance = data.ReadInt32(),
                Result = (TransferResult)data.ReadByte(),
            };
            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.History.Add((data.ReadInt32(), data.ReadString()));
            }

            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(HasAccount);
            data.Write(Holder);
            data.Write(Number);
            data.Write(Balance);
            data.Write((byte)Result);
            data.Write((byte)History.Count);
            foreach ((int delta, string reason) in History)
            {
                data.Write(delta);
                data.Write(reason);
            }
        }
    }
}
