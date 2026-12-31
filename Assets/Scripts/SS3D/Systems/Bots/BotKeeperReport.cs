using System.Collections.Generic;
using System.IO;

namespace SS3D.Systems.Bots
{
    /// <summary>One bot as the BotKeeper app shows it. What only a MULEbot has is empty for any other.</summary>
    public sealed class BotKeeperBot
    {
        /// <summary>The bot's network id, which an order names it by.</summary>
        public int Id;

        public string Name = string.Empty;
        public string Mode = string.Empty;
        public string Place = string.Empty;
        public bool IsMule;

        /// <summary>Another bot's patrol.</summary>
        public bool Patrols;

        public bool IsOn;

        /// <summary>Percent, or -1 with no cell in it.</summary>
        public int Charge = -1;

        public string Number = string.Empty;
        public string Load = string.Empty;
        public string Destination = string.Empty;
        public string Home = string.Empty;
        public bool AutoReturn;
        public bool AutoPickup;
        public bool Reports;
    }

    /// <summary>What the BotKeeper app's screen is sent.</summary>
    public sealed class BotKeeperReport
    {
        /// <summary>The device has a card to go by.</summary>
        public bool HasCard { get; set; }

        public List<BotKeeperBot> Bots { get; } = new();

        /// <summary>The names of the station's delivery beacons.</summary>
        public List<string> Beacons { get; } = new();

        public static BotKeeperReport Read(BinaryReader data)
        {
            BotKeeperReport report = new() { HasCard = data.ReadBoolean() };
            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.Bots.Add(new BotKeeperBot
                {
                    Id = data.ReadInt32(), Name = data.ReadString(), Mode = data.ReadString(), Place = data.ReadString(),
                    IsMule = data.ReadBoolean(), Patrols = data.ReadBoolean(), IsOn = data.ReadBoolean(), Charge = data.ReadInt16(),
                    Number = data.ReadString(), Load = data.ReadString(), Destination = data.ReadString(), Home = data.ReadString(),
                    AutoReturn = data.ReadBoolean(), AutoPickup = data.ReadBoolean(), Reports = data.ReadBoolean(),
                });
            }

            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.Beacons.Add(data.ReadString());
            }

            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(HasCard);
            data.Write((byte)Bots.Count);
            foreach (BotKeeperBot bot in Bots)
            {
                data.Write(bot.Id);
                data.Write(bot.Name);
                data.Write(bot.Mode);
                data.Write(bot.Place);
                data.Write(bot.IsMule);
                data.Write(bot.Patrols);
                data.Write(bot.IsOn);
                data.Write((short)bot.Charge);
                data.Write(bot.Number);
                data.Write(bot.Load);
                data.Write(bot.Destination);
                data.Write(bot.Home);
                data.Write(bot.AutoReturn);
                data.Write(bot.AutoPickup);
                data.Write(bot.Reports);
            }

            data.Write((byte)Beacons.Count);
            foreach (string beacon in Beacons)
            {
                data.Write(beacon);
            }
        }
    }
}
