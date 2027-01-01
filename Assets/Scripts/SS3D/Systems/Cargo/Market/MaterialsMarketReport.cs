using System.Collections.Generic;
using System.IO;

namespace SS3D.Systems.Cargo.Market
{
    /// <summary>What the Materials market app's screen is sent.</summary>
    public sealed class MaterialsMarketReport
    {
        /// <summary>Whose card the terminal goes by; empty without one.</summary>
        public string Card { get; set; } = string.Empty;

        /// <summary>The card may have Cargo pay.</summary>
        public bool MayUseBudget { get; set; }

        /// <summary>Cargo pays, and it is Cargo's order that is shown.</summary>
        public bool ForCargo { get; set; }

        /// <summary>What whoever pays has; below zero for no account.</summary>
        public int Funds { get; set; } = -1;

        /// <summary>What the order costs so far; 0 without one.</summary>
        public int OrderPrice { get; set; }

        public int OrderId { get; set; }

        /// <summary>What came of the last thing asked that wasn't done; empty for nothing.</summary>
        public string Refusal { get; set; } = string.Empty;

        public int SecondsToUpdate { get; set; }

        public List<Good> Goods { get; } = new();

        /// <summary>The newest first.</summary>
        public List<(int RoundSeconds, string Text)> News { get; } = new();

        public static MaterialsMarketReport Read(BinaryReader data)
        {
            MaterialsMarketReport report = new()
            {
                Card = data.ReadString(),
                MayUseBudget = data.ReadBoolean(),
                ForCargo = data.ReadBoolean(),
                Funds = data.ReadInt32(),
                OrderPrice = data.ReadInt32(),
                OrderId = data.ReadInt32(),
                Refusal = data.ReadString(),
                SecondsToUpdate = data.ReadInt32(),
            };
            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.Goods.Add(new Good(data.ReadString(), data.ReadString(), data.ReadInt32(), data.ReadInt32(), data.ReadInt32(),
                    data.ReadInt32(), (MarketTrend)data.ReadByte(), data.ReadByte(), data.ReadInt32()));
            }

            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.News.Add((data.ReadInt32(), data.ReadString()));
            }

            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(Card);
            data.Write(MayUseBudget);
            data.Write(ForCargo);
            data.Write(Funds);
            data.Write(OrderPrice);
            data.Write(OrderId);
            data.Write(Refusal);
            data.Write(SecondsToUpdate);
            data.Write((byte)Goods.Count);
            foreach (Good good in Goods)
            {
                data.Write(good.Id);
                data.Write(good.Name);
                data.Write(good.Price);
                data.Write(good.Lowest);
                data.Write(good.Highest);
                data.Write(good.Stock);
                data.Write((byte)good.Trend);
                data.Write(good.SellsFor);
                data.Write(good.Ordered);
            }

            data.Write((byte)News.Count);
            foreach ((int roundSeconds, string text) in News)
            {
                data.Write(roundSeconds);
                data.Write(text);
            }
        }

        /// <summary>A material on the list. <see cref="SellsFor"/> is the part of its price the station gets for it now, in percent.</summary>
        public sealed record Good(string Id, string Name, int Price, int Lowest, int Highest, int Stock, MarketTrend Trend, byte SellsFor, int Ordered);
    }
}
