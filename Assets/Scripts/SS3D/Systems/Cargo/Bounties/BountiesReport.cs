using System.Collections.Generic;
using System.IO;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>What the Bounties app's screen is sent.</summary>
    public sealed class BountiesReport
    {
        /// <summary>There is a bounty pad near enough.</summary>
        public bool HasPad { get; set; }

        /// <summary>The pad is charging up to send.</summary>
        public bool Sending { get; set; }

        /// <summary>What the terminal last had to say.</summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>The name on the card the computer goes by; empty without one.</summary>
        public string Card { get; set; } = string.Empty;

        /// <summary>Seconds until that card may ask for other bounties.</summary>
        public int Wait { get; set; }

        /// <summary>That card's bounty; no name when it has none.</summary>
        public Offer Current { get; set; } = new();

        /// <summary>The bounties it has to pick from.</summary>
        public List<Offer> Choices { get; } = new();

        /// <summary>The station's list, and how many of its bounties were done this round.</summary>
        public List<Offer> Station { get; } = new();

        public int Served { get; set; }

        /// <summary>The station's list was started.</summary>
        public bool HasList { get; set; }

        public static BountiesReport Read(BinaryReader data)
        {
            BountiesReport report = new()
            {
                HasPad = data.ReadBoolean(),
                Sending = data.ReadBoolean(),
                Status = data.ReadString(),
                Card = data.ReadString(),
                Wait = data.ReadInt32(),
                Current = Offer.Read(data),
                Served = data.ReadInt32(),
                HasList = data.ReadBoolean(),
            };
            Read(data, report.Choices);
            Read(data, report.Station);
            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(HasPad);
            data.Write(Sending);
            data.Write(Status);
            data.Write(Card);
            data.Write(Wait);
            Current.Write(data);
            data.Write(Served);
            data.Write(HasList);
            Write(data, Choices);
            Write(data, Station);
        }

        private static void Read(BinaryReader data, List<Offer> offers)
        {
            for (int left = data.ReadByte(); left > 0; left--)
            {
                offers.Add(Offer.Read(data));
            }
        }

        private static void Write(BinaryWriter data, List<Offer> offers)
        {
            data.Write((byte)offers.Count);
            foreach (Offer offer in offers)
            {
                offer.Write(data);
            }
        }

        /// <summary>One bounty, as the screen shows it.</summary>
        public sealed class Offer
        {
            public string Name { get; set; } = string.Empty;

            public string Description { get; set; } = string.Empty;

            public string Quantity { get; set; } = string.Empty;

            /// <summary>All of it, and the part of whoever does it.</summary>
            public int Reward { get; set; }

            public int Payout { get; set; }

            public bool HighPriority { get; set; }

            public static Offer Of(Bounty bounty) => bounty == null ? new Offer() : new Offer
            {
                Name = bounty.Name,
                Description = bounty.Description,
                Quantity = bounty.Quantity,
                Reward = bounty.Reward,
                Payout = bounty.Payout,
                HighPriority = bounty.HighPriority,
            };

            public static Offer Read(BinaryReader data) => new()
            {
                Name = data.ReadString(),
                Description = data.ReadString(),
                Quantity = data.ReadString(),
                Reward = data.ReadInt32(),
                Payout = data.ReadInt32(),
                HighPriority = data.ReadBoolean(),
            };

            public void Write(BinaryWriter data)
            {
                data.Write(Name);
                data.Write(Description);
                data.Write(Quantity);
                data.Write(Reward);
                data.Write(Payout);
                data.Write(HighPriority);
            }
        }
    }
}
