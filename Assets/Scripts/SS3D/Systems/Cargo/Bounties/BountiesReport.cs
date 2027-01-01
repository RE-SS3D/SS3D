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

        /// <summary>The one it just did, until it asks for another; no name otherwise.</summary>
        public Offer Finished { get; set; } = new();

        /// <summary>What stands on the pad, things of one name together.</summary>
        public List<Good> Pad { get; } = new();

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
                Finished = Offer.Read(data),
                Served = data.ReadInt32(),
                HasList = data.ReadBoolean(),
            };
            Read(data, report.Choices);
            Read(data, report.Station);
            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.Pad.Add(new Good(data.ReadString(), data.ReadInt32(), data.ReadBoolean(), data.ReadBoolean()));
            }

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
            Finished.Write(data);
            data.Write(Served);
            data.Write(HasList);
            Write(data, Choices);
            Write(data, Station);
            int goods = System.Math.Min(byte.MaxValue, Pad.Count);
            data.Write((byte)goods);
            for (int i = 0; i < goods; i++)
            {
                data.Write(Pad[i].Name);
                data.Write(Pad[i].Amount);
                data.Write(Pad[i].IsForCard);
                data.Write(Pad[i].IsForStation);
            }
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

        /// <summary>Some of what is on the pad, and whether the card's bounty or one of the station's wants it.</summary>
        public readonly struct Good
        {
            public Good(string name, int amount, bool isForCard, bool isForStation)
            {
                Name = name;
                Amount = amount;
                IsForCard = isForCard;
                IsForStation = isForStation;
            }

            public string Name { get; }

            public int Amount { get; }

            public bool IsForCard { get; }

            public bool IsForStation { get; }
        }

        /// <summary>One bounty, as the screen shows it.</summary>
        public sealed class Offer
        {
            public string Name { get; set; } = string.Empty;

            public string Description { get; set; } = string.Empty;

            /// <summary>"2/5", with its unit.</summary>
            public string Quantity { get; set; } = string.Empty;

            public int Progress { get; set; }

            public int Required { get; set; }

            /// <summary>How much of it is on the pad now.</summary>
            public int Ready { get; set; }

            /// <summary>All of it, and the part of whoever does it.</summary>
            public int Reward { get; set; }

            public int Payout { get; set; }

            public bool HighPriority { get; set; }

            public static Offer Of(Bounty bounty, int ready = 0) => bounty == null ? new Offer() : new Offer
            {
                Name = bounty.Name,
                Description = bounty.Description,
                Quantity = bounty.Quantity,
                Progress = bounty.Progress,
                Required = bounty.Required,
                Ready = ready,
                Reward = bounty.Reward,
                Payout = bounty.Payout,
                HighPriority = bounty.HighPriority,
            };

            public static Offer Read(BinaryReader data) => new()
            {
                Name = data.ReadString(),
                Description = data.ReadString(),
                Quantity = data.ReadString(),
                Progress = data.ReadInt32(),
                Required = data.ReadInt32(),
                Ready = data.ReadInt32(),
                Reward = data.ReadInt32(),
                Payout = data.ReadInt32(),
                HighPriority = data.ReadBoolean(),
            };

            public void Write(BinaryWriter data)
            {
                data.Write(Name);
                data.Write(Description);
                data.Write(Quantity);
                data.Write(Progress);
                data.Write(Required);
                data.Write(Ready);
                data.Write(Reward);
                data.Write(Payout);
                data.Write(HighPriority);
            }
        }
    }
}
